param([Parameter(Mandatory=$true)][string]$Api,[Parameter(Mandatory=$true)][string]$Sodium)
$ErrorActionPreference='Stop'
if((Get-FileHash -LiteralPath $Sodium -Algorithm SHA256).Hash -ne '96D67B19CE1D28857FEFF5B58F59B817FFDCA723D95D7338B39B765510E06DE6'){throw "Expected the pinned libsodium 1.0.23 Windows x64 DLL."}
$fx="$env:windir\Microsoft.NET\Framework64\v4.0.30319"
$win="$env:windir\System32\WinMetadata"
$dir=Join-Path $PSScriptRoot 'build'
New-Item "$dir\Essentials" -ItemType Directory -Force | Out-Null
Copy-Item -LiteralPath $Api -Destination "$dir\AdiIRCAPIv2.dll" -Force
Copy-Item -LiteralPath $Sodium -Destination "$dir\Essentials\libsodium.dll" -Force
$refs=@("/reference:$fx\System.Runtime.WindowsRuntime.dll","/reference:$win\Windows.Foundation.winmd","/reference:$win\Windows.Media.winmd","/reference:$fx\System.Runtime.dll","/reference:$fx\System.Threading.Tasks.dll","/reference:$fx\System.Runtime.InteropServices.WindowsRuntime.dll","/reference:$dir\AdiIRCAPIv2.dll")
& "$fx\csc.exe" @refs /nologo /codepage:65001 /platform:x64 /target:library "/out:$dir\Essentials.dll" "$PSScriptRoot\Essentials.cs"
if($LASTEXITCODE){throw "Plugin build failed"}
& "$fx\csc.exe" @refs /nologo /codepage:65001 /platform:x64 "/out:$dir\Checks.exe" "$PSScriptRoot\Essentials.cs" "$PSScriptRoot\Checks.cs"
if($LASTEXITCODE){throw "Check build failed"}
& "$dir\Checks.exe"
if($LASTEXITCODE){throw "Checks failed"}
