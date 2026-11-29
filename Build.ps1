param([string]$OutputPath = (Join-Path $PSScriptRoot 'DFU Guide.exe'))

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
& $compiler /nologo /target:winexe /optimize+ /warnaserror+ "/out:$OutputPath" `
    "/win32manifest:$PSScriptRoot\app.manifest" "/win32icon:$PSScriptRoot\App.ico" `
    "$PSScriptRoot\Program.cs" "$PSScriptRoot\Guides.cs" "$PSScriptRoot\DeviceDiscovery.cs" "$PSScriptRoot\Theme.cs" "$PSScriptRoot\RecoveryExit.cs"
if ($LASTEXITCODE -ne 0) { throw "Compiler exited with code $LASTEXITCODE." }


