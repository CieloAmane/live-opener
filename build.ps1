# 使い方: pwsh build.ps1   → dist\live-opener\live-opener.exe
$ErrorActionPreference = 'Stop'
$r = $PSScriptRoot; $csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out = Join-Path $r 'dist\live-opener'; New-Item -ItemType Directory -Force $out, "$r\build" | Out-Null
if (-not (Test-Path "$r\src\app.ico")) { & "$r\tools\make-icon.ps1" -Out "$r\src\app.ico" }
$refs = '/r:System.dll','/r:System.Core.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Web.Extensions.dll','/r:System.Security.dll'
$res = "/resource:$r\docs\PRIVACY.txt,PRIVACY.txt","/resource:$r\src\developed-with-youtube.png,logo.png"
$src = Get-ChildItem "$r\src\*.cs" | ForEach-Object FullName
& $csc /nologo /utf8output /codepage:65001 /optimize+ /warnaserror+ /target:winexe "/win32icon:$r\src\app.ico" "/win32manifest:$r\src\app.manifest" "/out:$out\live-opener.exe" $refs $res $src
if ($LASTEXITCODE) { exit 1 }
& $csc /nologo /utf8output /codepage:65001 /target:exe /main:LiveOpener.ApiTests "/out:$r\build\tests.exe" $refs $res $src "$r\tests\ApiTests.cs"
if ($LASTEXITCODE) { exit 1 }
[Console]::OutputEncoding = [Text.Encoding]::UTF8
& "$r\build\tests.exe"
exit $LASTEXITCODE
