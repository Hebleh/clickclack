@echo off
rem Builds ClickClack.exe with the C# compiler that ships with Windows. Nothing to install.
cd /d "%~dp0"
"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:winexe /platform:anycpu /optimize+ /warn:4 /win32icon:app.ico /win32manifest:app.manifest /out:ClickClack.exe src\*.cs
