# 使い方: pwsh build.ps1   → dist\live-opener\live-opener.exe と、配布用の dist\live-opener-<版>.zip
$ErrorActionPreference = 'Stop'
$r = $PSScriptRoot; $csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$out = Join-Path $r 'dist\live-opener'; New-Item -ItemType Directory -Force $out, "$r\build" | Out-Null
if (-not (Test-Path "$r\src\app.ico")) { & "$r\tools\make-icon.ps1" -Out "$r\src\app.ico" }
$refs = '/r:System.dll','/r:System.Core.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Web.Extensions.dll','/r:System.Security.dll','/r:System.IO.Compression.dll','/r:Accessibility.dll'
$res = "/resource:$r\docs\PRIVACY.txt,PRIVACY.txt","/resource:$r\src\developed-with-youtube.png,logo.png"
$res += Get-ChildItem "$r\src\guide\*.png" | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
$res += Get-ChildItem "$r\src\sound\*.wav" | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
$src = Get-ChildItem "$r\src\*.cs" | ForEach-Object FullName
& $csc /nologo /utf8output /codepage:65001 /optimize+ /warnaserror+ /target:winexe "/win32icon:$r\src\app.ico" "/win32manifest:$r\src\app.manifest" "/out:$out\live-opener.exe" $refs $res $src
if ($LASTEXITCODE) { exit 1 }
& $csc /nologo /utf8output /codepage:65001 /target:exe /main:LiveOpener.ApiTests "/out:$r\build\tests.exe" $refs $res $src "$r\tests\ApiTests.cs" "$r\tests\SoakTests.cs"
if ($LASTEXITCODE) { exit 1 }
[Console]::OutputEncoding = [Text.Encoding]::UTF8
& "$r\build\tests.exe"
if ($LASTEXITCODE) { exit 1 }
# Releases に載せる zip。名前と中身の形は、アプリの更新の仕組みがそのまま頼りにしている
$ver = (Get-Item "$out\live-opener.exe").VersionInfo.ProductVersion; $zip = "$r\dist\live-opener-$ver.zip"
Compress-Archive -Force "$out\live-opener.exe", "$r\README.md", "$r\LICENSE", "$r\docs\PRIVACY.txt" $zip
"$zip  SHA-256 $((Get-FileHash $zip).Hash.ToLower())"
