using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("HOI4 Mod Grabber")]

class ModGrabber : Form
{
    const string AppId = "394360"; // Hearts of Iron IV

    static readonly Color Bg = Color.White;
    static readonly Color Ink = Color.FromArgb(30, 30, 30);
    static readonly Color Muted = Color.FromArgb(130, 130, 130);
    static readonly Color Accent = Color.FromArgb(40, 40, 40);
    static readonly Color Good = Color.FromArgb(30, 140, 70);
    static readonly Color Bad = Color.FromArgb(200, 50, 50);

    TextBox txtId, txtUser, txtPass, txtCode;
    volatile bool needCode; // set when Steam says the account needs a Guard code
    Button btn;
    Label status;
    ProgressBar bar;
    LinkLabel openLink, pickLink;

    string toolDir = AppDomain.CurrentDomain.BaseDirectory;
    string modRoot; // null until found or picked

    string ModFolderFile { get { return Path.Combine(toolDir, "modfolder.txt"); } }

    // Saved choice first, then the usual Documents location (only if the game made it)
    string FindModRoot()
    {
        try
        {
            if (File.Exists(ModFolderFile))
            {
                string saved = File.ReadAllText(ModFolderFile).Trim();
                if (Directory.Exists(saved)) return saved;
            }
        }
        catch { }
        string game = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                                   @"Paradox Interactive\Hearts of Iron IV");
        return Directory.Exists(game) ? Path.Combine(game, "mod") : null;
    }

    bool PickModRoot()
    {
        using (var dlg = new FolderBrowserDialog())
        {
            dlg.Description = "Select your HOI4 \"mod\" folder\n(usually Documents\\Paradox Interactive\\Hearts of Iron IV\\mod)";
            dlg.ShowNewFolderButton = false;
            if (modRoot != null && Directory.Exists(modRoot)) dlg.SelectedPath = modRoot;
            if (dlg.ShowDialog(this) != DialogResult.OK) return false;

            string p = dlg.SelectedPath;
            // Picked the "Hearts of Iron IV" folder instead of "mod"? Use its mod folder.
            if (!string.Equals(Path.GetFileName(p), "mod", StringComparison.OrdinalIgnoreCase)
                && Directory.Exists(Path.Combine(p, "mod")))
                p = Path.Combine(p, "mod");

            modRoot = p;
            try { File.WriteAllText(ModFolderFile, p); } catch { }
            Status("Mod folder: " + p);
            return true;
        }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessage(IntPtr h, int msg, int w, string l);

    [STAThread]
    static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.Run(new ModGrabber());
    }

    ModGrabber()
    {
        Text = "HOI4 Mod Grabber";
        ClientSize = new Size(440, 290);
        FormBorderStyle = FormBorderStyle.FixedSingle;
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Bg;
        Font = new Font("Segoe UI", 9.5f);
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        var title = new Label { Text = "HOI4 Mod Grabber", Font = new Font("Segoe UI Semibold", 16f),
                                ForeColor = Ink, AutoSize = true, Location = new Point(24, 20) };
        var sub = new Label { Text = "Workshop mod  \u2192  local mod", ForeColor = Muted,
                              AutoSize = true, Location = new Point(26, 52) };

        txtId = new TextBox { Location = new Point(28, 90), Width = 384, Font = new Font("Segoe UI", 11f),
                              BorderStyle = BorderStyle.FixedSingle };
        txtUser = new TextBox { Location = new Point(28, 130), Width = 150,
                                BorderStyle = BorderStyle.FixedSingle };
        txtPass = new TextBox { Location = new Point(186, 130), Width = 130, UseSystemPasswordChar = true,
                                BorderStyle = BorderStyle.FixedSingle };
        txtCode = new TextBox { Location = new Point(324, 130), Width = 88, MaxLength = 5,
                                CharacterCasing = CharacterCasing.Upper, BorderStyle = BorderStyle.FixedSingle,
                                Enabled = false }; // unlocks only when Steam asks for a code

        btn = new Button { Text = "Get Mod", Location = new Point(28, 170), Size = new Size(384, 40),
                           FlatStyle = FlatStyle.Flat, BackColor = Accent, ForeColor = Color.White,
                           Font = new Font("Segoe UI Semibold", 10.5f), Cursor = Cursors.Hand };
        btn.FlatAppearance.BorderSize = 0;
        btn.Click += delegate { Start(); };
        AcceptButton = btn;

        bar = new ProgressBar { Location = new Point(28, 222), Size = new Size(384, 4),
                                Style = ProgressBarStyle.Marquee, Visible = false };

        status = new Label { Location = new Point(26, 234), Size = new Size(390, 22), ForeColor = Muted,
                             Text = "Paste a link and hit Get Mod." };

        openLink = new LinkLabel { Text = "Open mod folder", AutoSize = true, Location = new Point(26, 258),
                                   LinkColor = Muted, ActiveLinkColor = Ink };
        openLink.LinkBehavior = LinkBehavior.HoverUnderline;
        openLink.LinkClicked += delegate {
            if (modRoot == null && !PickModRoot()) return;
            Directory.CreateDirectory(modRoot);
            Process.Start("explorer.exe", "\"" + modRoot + "\"");
        };

        pickLink = new LinkLabel { Text = "Change mod folder", AutoSize = true, Location = new Point(300, 258),
                                   LinkColor = Muted, ActiveLinkColor = Ink };
        pickLink.LinkBehavior = LinkBehavior.HoverUnderline;
        pickLink.LinkClicked += delegate { PickModRoot(); };

        Controls.AddRange(new Control[] { title, sub, txtId, txtUser, txtPass, txtCode, btn, bar, status, openLink, pickLink });

        modRoot = FindModRoot();
        if (modRoot == null)
        {
            status.ForeColor = Bad;
            status.Text = "Couldn't find your HOI4 mod folder. Click \"Change mod folder\".";
        }

        // Remember the username (never the password: SteamCMD keeps its own login token)
        try
        {
            if (File.Exists(UserFile))
            {
                txtUser.Text = File.ReadAllText(UserFile).Trim();
                if (txtUser.Text.Length > 0 && modRoot != null)
                    status.Text = "Signed in as " + txtUser.Text + ". Just paste a link.";
            }
        }
        catch { }

        HandleCreated += delegate {
            SendMessage(txtId.Handle, 0x1501, 1, "Workshop link or ID");
            SendMessage(txtUser.Handle, 0x1501, 1, "Steam username");
            SendMessage(txtPass.Handle, 0x1501, 1, "Password (first time)");
            SendMessage(txtCode.Handle, 0x1501, 1, "Guard code");
        };
    }

    // ---------- UI helpers ----------
    void Status(string msg, Color c)
    {
        if (InvokeRequired) { BeginInvoke((Action)(() => Status(msg, c))); return; }
        status.ForeColor = c;
        status.Text = msg;
    }
    void Status(string msg) { Status(msg, Muted); }

    void Busy(bool on)
    {
        if (InvokeRequired) { BeginInvoke((Action)(() => Busy(on))); return; }
        btn.Enabled = !on;
        btn.BackColor = on ? Color.FromArgb(160, 160, 160) : Accent;
        btn.Text = on ? "Working..." : "Get Mod";
        txtId.Enabled = txtUser.Enabled = txtPass.Enabled = !on;
        txtCode.Enabled = !on && needCode;
        if (!on)
        {
            txtCode.Text = ""; // codes only work once
            if (needCode) txtCode.Focus();
        }
        bar.Visible = on;
    }

    void Start()
    {
        string id = ParseId(txtId.Text);
        if (id == null) { Status("That isn't a workshop link or ID.", Bad); return; }
        if (modRoot == null && !PickModRoot()) { Status("Pick your HOI4 mod folder first.", Bad); return; }
        string user = txtUser.Text.Trim();
        string pass = txtPass.Text;
        string code = txtCode.Text.Trim();
        needCode = false; // re-locks the code box unless Steam asks again
        Busy(true);
        var t = new Thread(() => {
            try { Run(id, user, pass, code); }
            catch (Exception ex) { Status("Error: " + ex.Message, Bad); }
            finally { Busy(false); }
        });
        t.IsBackground = true;
        t.Start();
    }

    // ---------- work ----------
    static string ParseId(string s)
    {
        var m = Regex.Match(s ?? "", @"id=(\d+)");
        if (m.Success) return m.Groups[1].Value;
        m = Regex.Match(s ?? "", @"^\s*(\d+)\s*$");
        return m.Success ? m.Groups[1].Value : null;
    }

    void Run(string id, string user, string pass, string code)
    {
        Status("Looking for mod " + id + "...");
        string src = FindInSteam(id);

        if (src == null)
        {
            EnsureSteamCmd();
            Status(user.Length > 0 ? "Logging in to Steam..." : "Downloading from the Workshop...");
            string err;
            src = DownloadWithSteamCmd(id, user, pass, code, out err);
            if (src == null)
            {
                Status(err ?? (user.Length > 0 ? "Download failed. Check the link and your login."
                                               : "Download failed. Fill in your Steam login and try again."), Bad);
                return;
            }
        }

        if (user.Length > 0) { try { File.WriteAllText(UserFile, user); } catch { } }

        Status("Copying files...");
        string descFile = Path.Combine(src, "descriptor.mod");
        string desc = File.Exists(descFile) ? File.ReadAllText(descFile, Encoding.UTF8) : "";
        var nm = Regex.Match(desc, "name\\s*=\\s*\"([^\"]+)\"");
        string name = nm.Success ? nm.Groups[1].Value : "Workshop " + id;

        // Folder/file always carry the workshop ID, so two mods can never overwrite each other
        string safe = "local_" + id;

        string dest = Path.Combine(modRoot, safe);
        Directory.CreateDirectory(modRoot);
        if (Directory.Exists(dest)) Directory.Delete(dest, true);
        CopyDir(src, dest);

        // Strip workshop/path lines so it's a pure local mod
        var lines = desc.Replace("\r\n", "\n").Split('\n')
            .Where(l => !Regex.IsMatch(l, @"^\s*(remote_file_id|path|archive)\s*="));
        string clean = string.Join("\r\n", lines).TrimEnd();
        if (clean.Length == 0)
            clean = "version=\"1\"\r\nname=\"" + name + "\"\r\nsupported_version=\"1.*\"";
        // Prefix the launcher name with [LOCAL] so it's easy to search for, whatever language it's in
        string shown = "[LOCAL] " + name;
        clean = Regex.Replace(clean, "(?m)^(\\s*name\\s*=\\s*)\"[^\"]*\"", m => m.Groups[1].Value + "\"" + shown + "\"");

        var utf8 = new UTF8Encoding(false);
        File.WriteAllText(Path.Combine(dest, "descriptor.mod"), clean + "\r\n", utf8);
        File.WriteAllText(Path.Combine(modRoot, safe + ".mod"),
                          clean + "\r\npath=\"" + dest.Replace('\\', '/') + "\"\r\n", utf8);

        Status("Done! \u201C" + name + "\u201D is in your HOI4 launcher.", Good);
    }

    string FindInSteam(string id)
    {
        string steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
        if (steam == null) return null;
        var libs = new System.Collections.Generic.List<string> { steam };
        string vdf = Path.Combine(steam, @"steamapps\libraryfolders.vdf");
        if (File.Exists(vdf))
            foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                libs.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        foreach (var lib in libs)
        {
            string p = Path.Combine(lib, @"steamapps\workshop\content\" + AppId + "\\" + id);
            if (Directory.Exists(p) && Directory.EnumerateFileSystemEntries(p).Any()) return p;
        }
        return null;
    }

    string UserFile { get { return Path.Combine(toolDir, "username.txt"); } }

    string CmdDir { get { return Path.Combine(toolDir, "steamcmd"); } }
    string CmdExe { get { return Path.Combine(CmdDir, "steamcmd.exe"); } }

    void EnsureSteamCmd()
    {
        if (File.Exists(CmdExe)) return;
        Status("Getting SteamCMD (first time only)...");
        Directory.CreateDirectory(CmdDir);
        string zip = Path.Combine(CmdDir, "steamcmd.zip");
        ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
        using (var wc = new WebClient())
            wc.DownloadFile("https://steamcdn-a.akamaihd.net/client/installer/steamcmd.zip", zip);
        ZipFile.ExtractToDirectory(zip, CmdDir);
        File.Delete(zip);
    }

    static string Q(string s) { return "\"" + s.Replace("\"", "\\\"") + "\""; }

    // Downloads with SteamCMD. With a username it first tries Steam's saved login
    // (no password / phone prompt), and only falls back to password (+ code) if needed.
    string DownloadWithSteamCmd(string id, string user, string pass, string code, out string err)
    {
        err = null;
        string result;

        if (user.Length == 0)
            result = RunSteamCmd("+login anonymous", id, false, false, out err);
        else
        {
            result = code.Length > 0 ? "nocache" : RunSteamCmd("+login " + Q(user), id, true, false, out err);
            if (result == "nocache")
            {
                if (pass.Length == 0) { err = "Enter your password (only needed the first time)."; return null; }
                string login = "+login " + Q(user) + " " + Q(pass);
                if (code.Length > 0) login += " " + code;
                err = null;
                result = RunSteamCmd(login, id, false, code.Length > 0, out err);
            }
        }

        string outDir = Path.Combine(CmdDir, @"steamapps\workshop\content\" + AppId + "\\" + id);
        if (result == "ok" && Directory.Exists(outDir) && Directory.EnumerateFileSystemEntries(outDir).Any()) return outDir;
        if (err == null) err = "Download failed. Try again.";
        return null;
    }

    // Runs SteamCMD hidden and follows its live log file (its piped output is
    // buffered until exit, so the log is the only way to see progress in time).
    // Returns "ok", "fail" or (cachedTry only) "nocache".
    string RunSteamCmd(string login, string id, bool cachedTry, bool codeGiven, out string failure)
    {
        failure = null;
        string logPath = Path.Combine(CmdDir, @"logs\console_log.txt");
        long offset = File.Exists(logPath) ? new FileInfo(logPath).Length : 0;
        string partial = "";

        var psi = new ProcessStartInfo(CmdExe, login + " +workshop_download_item " + AppId + " " + id + " +quit");
        psi.WorkingDirectory = CmdDir;
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.RedirectStandardInput = true;  // closed: SteamCMD can never sit waiting on a typed prompt
        psi.RedirectStandardOutput = true; // drained and ignored
        psi.RedirectStandardError = true;

        bool loggingIn = false, downloading = false, success = false;
        DateTime loginStart = DateTime.Now, lastLog = DateTime.Now;

        using (var p = Process.Start(psi))
        {
            p.StandardInput.Close();
            p.OutputDataReceived += delegate { };
            p.ErrorDataReceived += delegate { };
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();

            while (true)
            {
                bool exited = p.WaitForExit(400);

                // Read whatever got appended to the log
                if (File.Exists(logPath))
                {
                    using (var fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        if (fs.Length < offset) offset = 0; // log was rotated
                        fs.Seek(offset, SeekOrigin.Begin);
                        var buf = new byte[fs.Length - offset];
                        int n = fs.Read(buf, 0, buf.Length);
                        offset += n;
                        if (n > 0) { partial += Encoding.UTF8.GetString(buf, 0, n); lastLog = DateTime.Now; }
                    }
                    int nl;
                    while ((nl = partial.IndexOf('\n')) >= 0)
                    {
                        string line = Regex.Replace(partial.Substring(0, nl), @"^\[[^\]]*\]\s*", "").Trim();
                        partial = partial.Substring(nl + 1);
                        string low = line.ToLowerInvariant();

                        if (low.StartsWith("success. downloaded item")) success = true;
                        else if (low.StartsWith("logging in user")) { loggingIn = true; loginStart = DateTime.Now; }
                        else if (low.StartsWith("waiting for client config")) loggingIn = false;
                        else if (low.StartsWith("downloading item")) { downloading = true; Status("Downloading mod... (big mods take a while)"); }
                        else if (cachedTry && !downloading &&
                                 (low.Contains("cached credentials not found") || low.StartsWith("error") || low.StartsWith("failed")))
                        {
                            try { p.Kill(); } catch { }
                            return "nocache"; // saved login didn't work -> caller retries with password
                        }
                        else if (failure == null && (low.StartsWith("error") || low.StartsWith("failed")))
                        {
                            failure = Explain(low, line, codeGiven, login.StartsWith("+login anonymous"));
                            try { p.Kill(); } catch { }
                        }
                    }
                }

                if (exited) break;

                if (loggingIn && !cachedTry && !codeGiven)
                {
                    int secs = (int)(DateTime.Now - loginStart).TotalSeconds;
                    Status(secs < 4 ? "Logging in to Steam..."
                                    : "Approve the login in your Steam mobile app... (" + secs + "s)");
                }
                // Safety net: nothing happening for 3 min outside of a download
                if (!downloading && (DateTime.Now - lastLog).TotalMinutes > 3)
                {
                    try { p.Kill(); } catch { }
                    if (failure == null) failure = "Steam stopped responding. Try again.";
                }
            }
        }

        if (failure != null) return "fail";
        return success ? "ok" : (cachedTry ? "nocache" : "fail");
    }

    string Explain(string low, string line, bool codeGiven, bool anonymous)
    {
        if (low.Contains("invalid password")) return "Wrong username or password.";
        if (low.Contains("two-factor") || low.Contains("two factor") || low.Contains("mismatch")
            || low.Contains("guard") || low.Contains("logon denied") || low.Contains("timeout"))
        {
            needCode = true;
            return codeGiven ? "Guard code didn't work. Wait for a fresh one and retry."
                             : "Not approved in time. Enter your Steam Guard code and retry.";
        }
        if (low.Contains("rate limit")) return "Steam says too many login tries. Wait a bit, then retry.";
        if (low.Contains("download item") || low.Contains("no subscription") || low.Contains("access denied"))
            return anonymous ? "Steam needs a login for this. Fill in your Steam login."
                             : "Download failed. Does this account own HOI4?";
        return "Steam: " + line;
    }

    static void CopyDir(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var d in Directory.GetDirectories(from, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(to + d.Substring(from.Length));
        foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            File.Copy(f, to + f.Substring(from.Length), true);
    }
}
