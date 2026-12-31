param([switch]$VerifyOnly)
$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
$app = Join-Path (Split-Path -Parent $PSScriptRoot) app
if ($VerifyOnly) { $app = Join-Path $PSScriptRoot '.build/verify' }
New-Item -ItemType Directory -Force $app | Out-Null
if(!(Test-Path vendor/lib/net462)){
    Invoke-WebRequest -UseBasicParsing https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.2903.40/microsoft.web.webview2.1.0.2903.40.nupkg -OutFile webview.zip
    Expand-Archive webview.zip -DestinationPath vendor
}
if(!(Test-Path node_modules/.bin/esbuild.cmd)){npm.cmd ci}
& .\node_modules\.bin\esbuild.cmd editor.js --bundle --minify --outfile=editor.bundle.js
if($LASTEXITCODE){throw 'editor build failed'}
New-Item -ItemType Directory -Force .build | Out-Null
Copy-Item vendor/lib/net462/Microsoft.Web.WebView2.Core.dll,vendor/lib/net462/Microsoft.Web.WebView2.WinForms.dll,vendor/runtimes/win-x64/native/WebView2Loader.dll,vendor/LICENSE.txt,vendor/NOTICE.txt .build
Get-ChildItem node_modules -Recurse -Filter LICENSE | ForEach-Object { $_.Directory.Name; Get-Content -Raw $_.FullName } | Set-Content -Encoding UTF8 .build/editor-licenses.txt
Add-Type -AssemblyName System.Drawing
$bmp=New-Object Drawing.Bitmap 64,64
$g=[Drawing.Graphics]::FromImage($bmp)
$g.Clear([Drawing.Color]::Transparent)
$brush=[Drawing.SolidBrush]::new([Drawing.Color]::FromArgb(112,81,211))
$g.FillPolygon($brush,[Drawing.Point[]]@([Drawing.Point]::new(3,3),[Drawing.Point]::new(61,3),[Drawing.Point]::new(61,44),[Drawing.Point]::new(44,61),[Drawing.Point]::new(3,61)))
$g.FillRectangle([Drawing.Brushes]::White,15,20,34,5)
$g.FillRectangle([Drawing.Brushes]::White,15,34,27,5)
$stream=[IO.File]::Create("$pwd\note.ico")
[Drawing.Icon]::FromHandle($bmp.GetHicon()).Save($stream)
$stream.Dispose();$g.Dispose();$bmp.Dispose()
& "$env:windir\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /platform:x64 /target:winexe /win32icon:note.ico /out:.build/狂人日记.exe /r:.build/Microsoft.Web.WebView2.Core.dll /r:.build/Microsoft.Web.WebView2.WinForms.dll /resource:prototype.html,page /resource:editor.bundle.js,editor /resource:test.js,test Notes.cs
if($LASTEXITCODE){throw 'build failed'}
$files = @('狂人日记.exe','Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll','LICENSE.txt','NOTICE.txt','editor-licenses.txt')
foreach ($name in $files) {
    $from = Join-Path .build $name
    $to = Join-Path $app $name
    if ((Test-Path -LiteralPath $to) -and ((Get-FileHash $from).Hash -eq (Get-FileHash $to).Hash)) { continue }
    Copy-Item -LiteralPath $from -Destination $to -Force
}
$paths = $files | ForEach-Object { Join-Path $app $_ }
Compress-Archive -LiteralPath $paths -DestinationPath (Join-Path $app 狂人日记-win-x64.zip) -Force
} finally {
    Pop-Location
}
