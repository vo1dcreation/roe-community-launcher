@echo off
rem Baut den Launcher lokal genau wie die Pipeline (Release, win-x64, Programmordner) und zeigt die Prüfsummen.
rem Voraussetzung: .NET SDK 11 (dotnet --version)
setlocal
set OUT=%~dp0publish\ROECommunityLauncher
dotnet publish "%~dp0ROECommunityLauncher\ROECommunityLauncher.csproj" -c Release -r win-x64 --self-contained true -p:Deterministic=true -o "%OUT%" || exit /b 1
echo.
echo Fertig: %OUT%
powershell -NoProfile -Command "Get-FileHash '%OUT%\ROECommunityLauncher.exe','%OUT%\ROECommunityLauncher.dll','%OUT%\tools\voice\GCloudVoice.dll' -Algorithm SHA256 | ForEach-Object { $_.Hash.ToLower() + '  ' + (Split-Path $_.Path -Leaf) }"
