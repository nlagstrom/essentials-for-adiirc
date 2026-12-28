[CmdletBinding(SupportsShouldProcess=$true)]
param([Parameter(Mandatory=$true)][string]$ConfigFolder)
$ErrorActionPreference="Stop"
$root=(Resolve-Path -LiteralPath $ConfigFolder).ProviderPath
if(!(Test-Path -LiteralPath (Join-Path $root "config.ini") -PathType Leaf)){throw "Select the AdiIRC configuration folder containing config.ini."}
if(Get-Process -Name AdiIRC -ErrorAction SilentlyContinue){throw "Close AdiIRC before installing."}
$file=Join-Path $PSScriptRoot "Essentials.dll"
$expected=(Get-Content -LiteralPath (Join-Path $PSScriptRoot "Essentials.sha256") -Raw).Trim()
if((Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $expected){throw "Package integrity check failed."}
$plugins=Join-Path $root "Plugins"
$target=Join-Path $plugins "Essentials.dll"
if(!$PSCmdlet.ShouldProcess($target,"Install Essentials for AdiIRC 0.9.0 public beta")){return}
[IO.Directory]::CreateDirectory($plugins)|Out-Null
if((Get-Item -LiteralPath $plugins).Attributes -band [IO.FileAttributes]::ReparsePoint){throw "Use manual installation for linked folders."}
$temp=Join-Path $plugins ([Guid]::NewGuid().ToString("N")+".tmp")
[IO.File]::Copy($file,$temp)
if([IO.File]::Exists($target)){
 $backup=$target+"."+[Guid]::NewGuid().ToString("N")+".bak"
 [IO.File]::Replace($temp,$target,$backup)
 Write-Output "Previous version saved in $backup"
}else{[IO.File]::Move($temp,$target)}
if((Get-FileHash -LiteralPath $target).Hash -ne $expected){throw "Installed file does not match package."}
Write-Output "Installed. Start AdiIRC and load Essentials.dll in /plugins."

