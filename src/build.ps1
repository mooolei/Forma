#Requires -Version 7.2
# Forma · 随形 — compile with Roslyn bundled with PowerShell 7 on x64 Windows.
param([switch]$Tests,[switch]$WebTests)
if($WebTests){$Tests=$true}
$ErrorActionPreference='Stop'
if(!$IsWindows -or ![Environment]::Is64BitProcess){throw 'Use x64 PowerShell 7 on Windows.'}
Add-Type -AssemblyName System.Drawing
$fx=Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319'
$names='mscorlib','System','System.Core','System.Drawing','System.Windows.Forms','System.Xaml','System.Xml','System.Web.Extensions','System.Runtime.Serialization','WPF\WindowsBase','WPF\PresentationCore','WPF\PresentationFramework','WPF\System.Xaml'
$refs=[Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
foreach($n in $names){
  $p=Join-Path $fx "$n.dll"
  if(Test-Path $p){$refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($p))}
}
if($WebTests){
  foreach($n in 'Core','WinForms'){
    $p=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot "../测试环境/Microsoft.Web.WebView2.$n.dll"))
    if(!(Test-Path -LiteralPath $p)){throw "Optional WebView2 test dependency is missing: $p"}
    $refs.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($p))
  }
}
$trees=[Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
foreach($file in (Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' | Sort-Object Name)){
  if(!$Tests -and $file.Name -like 'Test*'){continue}
  $source=[IO.File]::ReadAllText($file.FullName)
  if($WebTests -and $file.Name -like 'Test*'){$source="#define WEB_TEST`n"+$source}
  $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source,$null,$file.Name))
}
$ui=Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.xaml' | Sort-Object Name | ForEach-Object { 'public const string '+$_.BaseName+'=@"'+([IO.File]::ReadAllText($_.FullName).Replace('"','""'))+'";' }
$trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(('namespace Forma { internal static class Markup {'+($ui -join [Environment]::NewLine)+'} }')))
$entry=if($Tests){'Forma.Tests'}else{'Forma.Program'}
$options=[Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::WindowsApplication).WithMainTypeName($entry).WithOptimizationLevel([Microsoft.CodeAnalysis.OptimizationLevel]::Release).WithPlatform([Microsoft.CodeAnalysis.Platform]::X64).WithDeterministic($true)
$comp=[Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('Forma',$trees,$refs,$options)
$ico=[IO.MemoryStream]::new()
$writer=[IO.BinaryWriter]::new($ico)
$writer.Write([uint16]0);$writer.Write([uint16]1)
$sizes=@(16,20,24,32,40,48,64,128,256)
$writer.Write([uint16]$sizes.Count)
$chunks=@()
$offset=6+16*$sizes.Count
foreach($size in $sizes){
 $bmp=[Drawing.Bitmap]::new($size,$size)
 $g=[Drawing.Graphics]::FromImage($bmp)
 $g.SmoothingMode='AntiAlias'
 $g.ScaleTransform($size/64.0,$size/64.0)
 function Draw-PaneTile($color,$x,$y,$w,$h,$r){
  $path=[Drawing.Drawing2D.GraphicsPath]::new()
  $path.AddArc($x,$y,$r,$r,180,90);$path.AddArc($x+$w-$r,$y,$r,$r,270,90)
  $path.AddArc($x+$w-$r,$y+$h-$r,$r,$r,0,90);$path.AddArc($x,$y+$h-$r,$r,$r,90,90)
  $path.CloseFigure()
  $brush=[Drawing.SolidBrush]::new([Drawing.ColorTranslator]::FromHtml($color))
  $g.FillPath($brush,$path);$brush.Dispose();$path.Dispose()
 }
 Draw-PaneTile '#1755BC' 1 1 62 62 26
 Draw-PaneTile '#FFFFFF' 10 11 26 26 6
 Draw-PaneTile '#A7CFFD' 10 41 22 12 5
 Draw-PaneTile '#78E8D1' 40 11 14 16 5
 Draw-PaneTile '#FFFFFF' 40 31 14 22 5
 $ms=[IO.MemoryStream]::new();$bmp.Save($ms,[Drawing.Imaging.ImageFormat]::Png)
 $chunks+=,$ms.ToArray()
 $writer.Write([byte]($size%256));$writer.Write([byte]($size%256));$writer.Write([uint16]0);$writer.Write([uint16]1);$writer.Write([uint16]32)
 $writer.Write([int]$ms.Length);$writer.Write([int]$offset);$offset+=$ms.Length
 $g.Dispose();$bmp.Dispose();$ms.Dispose()
}
foreach($chunk in $chunks){$writer.Write([byte[]]$chunk)}
$writer.Flush();$ico.Position=0
$man=[IO.File]::OpenRead((Join-Path $PSScriptRoot 'app.manifest'))
$win32=$comp.CreateDefaultWin32Resources($true,$false,$man,$ico)
$out=[IO.MemoryStream]::new()
$result=$comp.Emit($out,$null,$null,$win32,$null,$null,[Threading.CancellationToken]::None)
$man.Dispose();$win32.Dispose();$ico.Dispose()
$result.Diagnostics | Where-Object {$_.Severity -in 'Error','Warning'} | ForEach-Object {$_.ToString()}
if(!$result.Success){throw 'Compilation failed'}
$path=if($WebTests){'..\测试环境\Forma.Tests.exe'}elseif($Tests){'..\验证\Forma.Tests.exe'}else{'..\Forma · 随形.exe'}
$path=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot $path))
[IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($path))|Out-Null
[IO.File]::WriteAllBytes($path,$out.ToArray());$out.Dispose()
Get-Item -LiteralPath $path | Select-Object FullName,Length
