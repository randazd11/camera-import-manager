$ErrorActionPreference='Stop'
$folder=Join-Path $env:LOCALAPPDATA 'Programs\CameraImportManager\1.7.1'
[IO.Directory]::CreateDirectory($folder) | Out-Null
foreach($file in @('CameraImportManager.exe','PortableDeviceApiLib.dll','CheckNas.exe')){
 $source=Join-Path $PSScriptRoot $file
 $dest=Join-Path $folder $file
 if(!(Test-Path -LiteralPath $dest) -or (Get-FileHash $source).Hash -ne (Get-FileHash $dest).Hash){
 Copy-Item -LiteralPath $source -Destination $dest -Force
 }
}
$exe=Join-Path $folder 'CameraImportManager.exe'
$shell=New-Object -ComObject WScript.Shell
foreach($location in @('DesktopDirectory','Startup')){
 $parent=[Environment]::GetFolderPath($location)
 $link=$shell.CreateShortcut((Join-Path $parent 'Camera Import Manager.lnk'))
 $link.TargetPath=$exe
 $link.IconLocation="$exe,0"
 $link.WorkingDirectory=$folder
 if($location -eq 'Startup'){$link.Arguments='/tray'}else{$link.Arguments=''}
 $link.Save()
 $legacy=Join-Path $parent 'X-T6 Import Manager.lnk'
 if(Test-Path -LiteralPath $legacy){
  $target=$shell.CreateShortcut($legacy).TargetPath
  if($target.StartsWith((Join-Path $env:LOCALAPPDATA 'Programs\XT6Import\'),[StringComparison]::OrdinalIgnoreCase) -and [IO.Path]::GetFileName($target) -eq 'XT6Import.exe'){
   Remove-Item -LiteralPath $legacy
  }
 }
}
Write-Output $exe
