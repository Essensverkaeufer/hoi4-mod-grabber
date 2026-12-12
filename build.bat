@echo off
C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /optimize "/out:HOI4 Mod Grabber.exe" /r:System.IO.Compression.dll /r:System.IO.Compression.FileSystem.dll src\ModGrabber.cs
