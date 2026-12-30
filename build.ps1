param([switch]$Check, [switch]$Snapshot, [switch]$Run, [switch]$Publish)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
function Invoke-Checked {
    param([string]$Tool, [string[]]$Parameters)
    & $Tool @Parameters
    if ($LASTEXITCODE -ne 0) { throw "$Tool exited with $LASTEXITCODE" }
}

$out = Join-Path $PSScriptRoot 'out'
$project = 'src/LiveCaption.csproj'
if ($Publish) {
    Invoke-Checked dotnet @('publish',$project,'-r','win-x64','--self-contained','false','-c','Release','-o',$out)
} else {
    Invoke-Checked dotnet @('build',$project,'-c','Release','-o',$out)
}

$entry = Join-Path $out 'LiveCaption.dll'
if ($Check) { Invoke-Checked dotnet @($entry,'--check') }
if ($Snapshot) { Invoke-Checked dotnet @($entry,'--snapshot','docs/preview.png') }
if ($Run) { Invoke-Checked dotnet @($entry) }
