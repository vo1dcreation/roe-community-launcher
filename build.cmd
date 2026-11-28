@echo off
rem Baut den Launcher lokal genau wie die Pipeline (Release, win-x64, .NET-Laufzeit in runtime\) und zeigt die Prüfsummen.
rem Voraussetzung: .NET SDK 11 (dotnet --version) und Internet (Laufzeit wird von dot.net geladen)
setlocal
set OUT=%~dp0publish\ROECommunityLauncher
dotnet publish "%~dp0ROECommunityLauncher\ROECommunityLauncher.csproj" -c Release -r win-x64 --self-contained false -p:Deterministic=true -o "%OUT%" || exit /b 1
powershell -NoProfile -ExecutionPolicy Bypass -Command "Invoke-WebRequest https://dot.net/v1/dotnet-install.ps1 -OutFile $env:TEMP\dotnet-install.ps1; & $env:TEMP\dotnet-install.ps1 -Runtime dotnet -Channel 11.0 -Architecture x64 -InstallDir '%OUT%\runtime' -NoPath; $v = (Get-ChildItem '%OUT%\runtime\shared\Microsoft.NETCore.App' -Directory | Sort-Object Name | Select-Object -Last 1).Name; & $env:TEMP\dotnet-install.ps1 -Runtime windowsdesktop -Version $v -Architecture x64 -InstallDir '%OUT%\runtime' -NoPath; Remove-Item '%OUT%\runtime\dotnet.exe' -ErrorAction SilentlyContinue" || exit /b 1
echo.
echo Fertig: %OUT%
powershell -NoProfile -Command "Get-FileHash '%OUT%\ROECommunityLauncher.exe','%OUT%\ROECommunityLauncher.dll','%OUT%\tools\voice\GCloudVoice.dll' -Algorithm SHA256 | ForEach-Object { $_.Hash.ToLower() + '  ' + (Split-Path $_.Path -Leaf) }"
