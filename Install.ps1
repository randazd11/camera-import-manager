$ErrorActionPreference='Stop'
$folder=Join-Path $env:LOCALAPPDATA 'Programs\XT6Import\1.2.0'
[IO.Directory]::CreateDirectory($folder) | Out-Null
foreach($file in @('XT6Import.exe','PortableDeviceApiLib.dll')){
 $source=Join-Path $PSScriptRoot $file
 $dest=Join-Path $folder $file
 if(!(Test-Path -LiteralPath $dest) -or (Get-FileHash $source).Hash -ne (Get-FileHash $dest).Hash){
 Copy-Item -LiteralPath $source -Destination $dest -Force
 }
}
$exe=Join-Path $folder 'XT6Import.exe'
$shell=New-Object -ComObject WScript.Shell
foreach($location in @('DesktopDirectory','Startup')){
 $link=$shell.CreateShortcut((Join-Path ([Environment]::GetFolderPath($location)) 'X-T6 Import Manager.lnk'))
 $link.TargetPath=$exe
 $link.WorkingDirectory=$folder
 if($location -eq 'Startup'){$link.Arguments='/tray'}else{$link.Arguments=''}
 $link.Save()
}
Write-Output $exe
