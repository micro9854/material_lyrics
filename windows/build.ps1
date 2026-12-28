# Builds MaterialLyrics.exe with the C# compiler that ships with Windows. Nothing to install.
$ErrorActionPreference = 'Stop'
$here = $PSScriptRoot
$fw = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$wm = "$env:windir\System32\WinMetadata"
$facade = (Get-ChildItem "$env:windir\Microsoft.NET\assembly\GAC_MSIL\System.Runtime\*\System.Runtime.dll" | Select-Object -First 1).FullName
$refs = @($facade, "$fw\System.Runtime.WindowsRuntime.dll", "$wm\Windows.Media.winmd", "$wm\Windows.Foundation.winmd", "$wm\Windows.Storage.winmd",
    "$fw\WPF\PresentationCore.dll", "$fw\WPF\PresentationFramework.dll", "$fw\WPF\WindowsBase.dll", "$fw\System.Xaml.dll",
    "$fw\System.Web.Extensions.dll", "$fw\System.Windows.Forms.dll", "$fw\System.Drawing.dll") | ForEach-Object { "/r:$_" }
& "$fw\csc.exe" /nologo /codepage:65001 /optimize+ /target:winexe /platform:x64 "/win32manifest:$here\src\app.manifest" "/out:$here\MaterialLyrics.exe" $refs "$here\src\Media.cs" "$here\src\Theme.cs" "$here\src\Scenes.cs" "$here\src\Material.cs" "$here\src\Motion.cs" "$here\src\Beat.cs" "$here\src\Program.cs"
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
"Built $here\MaterialLyrics.exe"
