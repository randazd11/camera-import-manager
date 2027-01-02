$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
 $compiler=Join-Path $env:windir 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
 function Compile-Importer {
  & $compiler /nologo /optimize+ @args
  if ($LASTEXITCODE -ne 0){throw 'Build failed'}
 }
 Compile-Importer InteropBuild.cs
 .\InteropBuild.exe
 if ($LASTEXITCODE -ne 0){throw 'Windows interop generation failed'}
 $common=@('/r:PortableDeviceApiLib.dll','Camera.cs','Stamp.cs','Import.cs','Selection.cs','Roll.cs','Profiles.cs','CardFormat.cs','NasVerifier.cs')
 Compile-Importer /target:winexe /win32icon:Camera.ico /resource:Camera.ico /out:CameraImportManager.exe @common Dashboard.cs Overview.cs Settings.cs Browser.cs Thumbnails.cs /r:System.Xaml.dll "/r:$(Split-Path $compiler)\WPF\PresentationCore.dll" "/r:$(Split-Path $compiler)\WPF\WindowsBase.dll"
 Compile-Importer /out:Inspect.exe @common Probe.cs
 Compile-Importer /out:Validate.exe @common Validate.cs
 Compile-Importer /out:CheckNas.exe NasVerifier.cs CheckNas.cs
} finally {Pop-Location}
