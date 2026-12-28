param([Parameter(Mandatory=$true)][string]$Api)
$ErrorActionPreference="Stop"
. "$PSScriptRoot\references.ps1"
$dir=Join-Path $PSScriptRoot "build"
[IO.Directory]::CreateDirectory($dir)|Out-Null
Copy-Item -LiteralPath $Api -Destination "$dir\AdiIRCAPIv2.dll" -Force
$flags=@("/nologo","/codepage:65001","/platform:x64","/reference:$dir\AdiIRCAPIv2.dll")
& "$fx\csc.exe" @refs @flags /target:library "/out:$dir\Essentials.dll" "$PSScriptRoot\src\Essentials.cs"
if($LASTEXITCODE){throw "Compilation failed"}
& "$fx\csc.exe" @refs @flags "/out:$dir\Checks.exe" "$PSScriptRoot\src\Essentials.cs" "$PSScriptRoot\tests\Checks.cs"
if($LASTEXITCODE){throw "Test compilation failed"}
& "$dir\Checks.exe"
if($LASTEXITCODE){throw "Tests failed"}
