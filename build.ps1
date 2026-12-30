param([string]$Name="Shade.exe")
Set-Location $PSScriptRoot
$fx="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
& "$fx\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 /resource:pinyin.txt /resource:Panel.xaml /lib:"$fx\WPF" /r:WindowsBase.dll,PresentationFramework.dll,PresentationCore.dll,System.Xaml.dll /out:$Name Shade.cs QueryInput.cs Wake.cs LiveGlass.cs CornerLens.cs Shadows.cs BackdropReader.cs Updates.cs Spelling.cs AppProxy.cs Editor.cs Palette.cs Theme.cs DragPreview.cs DragFiles.cs Catalog.cs TextLayer.cs WindowList.cs /r:Microsoft.CSharp.dll
if ($LASTEXITCODE) { throw "Build failed" }
