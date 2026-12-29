# Renders demo.mp4 and demo.gif (Windows only, nothing to install).
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$src = "$here\..\windows\src"
$fw = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$wm = "$env:windir\System32\WinMetadata"
$gac = "$env:windir\Microsoft.NET\assembly\GAC_MSIL"
$facades = 'System.Runtime', 'System.Runtime.InteropServices.WindowsRuntime' | ForEach-Object { (Get-ChildItem "$gac\$_\*\$_.dll" | Select-Object -First 1).FullName }
$refs = $facades + @("$fw\System.Runtime.WindowsRuntime.dll", "$wm\Windows.Media.winmd", "$wm\Windows.Foundation.winmd", "$wm\Windows.Storage.winmd",
    "$fw\WPF\PresentationCore.dll", "$fw\WPF\PresentationFramework.dll", "$fw\WPF\WindowsBase.dll", "$fw\System.Xaml.dll",
    "$fw\System.Web.Extensions.dll", "$fw\System.Windows.Forms.dll", "$fw\System.Drawing.dll") | ForEach-Object { "/r:$_" }
$exe = "$here\make-video.exe"
& "$fw\csc.exe" /nologo /codepage:65001 /optimize+ /target:exe /platform:x64 /main:LyricWallpaper.MakeVideo "/resource:$(Split-Path $here)\words.txt,words.txt" "/out:$exe" $refs (Get-ChildItem "$src\*.cs").FullName "$here\MakeVideo.cs"
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
& $exe $here
$code = $LASTEXITCODE
Remove-Item $exe
if ($code -ne 0) { throw 'Rendering failed' }
Get-ChildItem $here -Include demo.* -Recurse | ForEach-Object { "$($_.Name) $([math]::Round($_.Length / 1MB, 1)) MB" }
