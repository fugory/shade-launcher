param([string]$Name="GlassProbe.exe")
$root=Split-Path $PSScriptRoot -Parent
Set-Location $root
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$fx\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 /resource:pinyin.txt /resource:Panel.xaml /main:Probe /lib:"$fx\WPF" /r:WindowsBase.dll,PresentationFramework.dll,PresentationCore.dll,System.Xaml.dll /out:"tests\$Name" Shade.cs QueryInput.cs Wake.cs LiveGlass.cs CornerLens.cs Shadows.cs BackdropReader.cs Updates.cs Spelling.cs AppProxy.cs Editor.cs Palette.cs Theme.cs DragPreview.cs DragFiles.cs Catalog.cs TextLayer.cs WindowList.cs tests\GlassProbe.cs /r:Microsoft.CSharp.dll
if ($LASTEXITCODE) { throw "Probe build failed" }
& "$fx\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 /out:"tests\HitFixture.exe" tests\HitFixture.cs /r:System.Windows.Forms.dll,System.Drawing.dll
if ($LASTEXITCODE) { throw "Fixture build failed" }
