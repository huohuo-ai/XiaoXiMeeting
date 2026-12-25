param([switch]$Test,[switch]$Package,[switch]$Formats,[string]$Sample)
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$cc="$fx\csc.exe"
New-Item -ItemType Directory -Force bin | Out-Null
& $cc /nologo /codepage:65001 /platform:x64 /out:bin\Icon.exe /r:System.Drawing.dll tests\Icon.cs
if($LASTEXITCODE){throw 'Icon compilation failed'}
& .\bin\Icon.exe
if($LASTEXITCODE){throw 'Icon creation failed'}
$src='using System.Windows.Controls;using System.Windows.Shapes;namespace XiaoXi {partial class App {'
$bind='void Bind(){'
[xml]$layout=Get-Content -Raw -Encoding UTF8 desktop\Main.xaml
foreach($item in $layout.SelectNodes('//*[@Name]')){
 $id=$item.GetAttribute('Name')
 $type=$item.LocalName
 if($type -eq 'UniformGrid'){$type='System.Windows.Controls.Primitives.UniformGrid'}
 $src+="$type $id;"+[Environment]::NewLine
 $bind+="$id=($type)win.FindName(""$id"");"+[Environment]::NewLine
}
Set-Content -Encoding UTF8 bin\Controls.cs ($src+$bind+'}}}')
$refs=@("/r:assets\NAudio.dll","/r:$fx\WPF\PresentationCore.dll","/r:$fx\WPF\WindowsBase.dll","/r:$fx\WPF\PresentationFramework.dll","/r:System.Xaml.dll","/r:System.Web.Extensions.dll","/r:System.Net.Http.dll","/r:System.Security.dll")
$argsList=@("/utf8output","/nologo","/codepage:65001","/platform:x64","/optimize+","/resource:desktop\Main.xaml,Main.xaml","Profile.cs","desktop\*.cs","bin\Controls.cs")+$refs
if(Test-Path desktop\App.ico){$argsList+='/win32icon:desktop\App.ico'}
& $cc /target:winexe /out:bin\XiaoXi.exe @argsList
if($LASTEXITCODE){throw 'Client compilation failed'}

Copy-Item -Path assets\* -Exclude *.exe -Destination bin -Force
& $cc /utf8output /nologo /codepage:65001 /platform:x64 /optimize+ /target:exe /out:bin\XiaoXi.Speech.exe /r:assets\sherpa-onnx.dll Speech.cs
if($LASTEXITCODE){throw 'Speech compilation failed'}
if($Test -or $Formats){
 & $cc /target:exe /main:XiaoXi.AppTest /out:bin\Test.exe @argsList tests\AppTest.cs
 if($LASTEXITCODE){throw 'Test compilation failed'}
 if($Sample){& .\bin\Test.exe $Sample}else{& .\bin\Test.exe}
 if($LASTEXITCODE){throw 'Test failed'}
 if($Formats){
  if(!$Sample){throw 'Supply the 0.wav ASR fixture using -Sample'}
  & $cc /nologo /utf8output /codepage:65001 /platform:x64 /out:bin\MakeFixtures.exe /r:bin\NAudio.dll tests\MakeFixtures.cs
  if($LASTEXITCODE){throw 'Fixture compiler failed'}
  & .\bin\MakeFixtures.exe $Sample
  if($LASTEXITCODE){throw 'Encoding samples failed'}
  & .\bin\Test.exe --formats
  if($LASTEXITCODE){throw 'Format tests failed'}
 }
}
if($Package){
 $setupArgs=@('/nologo','/utf8output','/codepage:65001','/platform:x64','/optimize+','/target:winexe','/win32icon:desktop\App.ico','/r:System.IO.Compression.dll','/r:System.IO.Compression.FileSystem.dll','/r:System.Drawing.dll','/r:System.Windows.Forms.dll','/r:System.Security.dll','/r:System.Web.Extensions.dll','/r:System.Net.Http.dll','Setup.cs','Profile.cs')
 & $cc /out:bin\Maintenance.exe @setupArgs
 if($LASTEXITCODE){throw 'Maintenance compilation failed'}
 $files=@('XiaoXi.exe','XiaoXi.Speech.exe','Maintenance.exe','sherpa-onnx-c-api.dll','sherpa-onnx.dll','onnxruntime.dll','encoder.onnx','decoder.onnx','joiner.onnx','tokens.txt','license.txt','licenseASR.txt','mit.txt','notices.txt','ThirdParty.txt','NAudio.dll','NAudio-LICENSE.txt')
 $paths=$files|ForEach-Object { (Resolve-Path "bin\$_").Path }
 Compress-Archive -LiteralPath $paths -DestinationPath bin\payload.zip -CompressionLevel Fastest -Force
 & $cc /out:bin\XiaoXi-Setup.exe /resource:bin\payload.zip,payload.zip @setupArgs
 if($LASTEXITCODE){throw 'Installer compilation failed'}
 if($Test){
  & $cc /nologo /codepage:65001 /platform:x64 /r:System.Windows.Forms.dll /r:System.Drawing.dll /out:bin\SetupTest.exe tests\SetupTest.cs
  if($LASTEXITCODE){throw 'Installer test compilation failed'}
  & .\bin\SetupTest.exe
  if($LASTEXITCODE){throw 'Installer test failed'}
 }
}


