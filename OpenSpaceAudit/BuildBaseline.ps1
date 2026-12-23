param(
    [Parameter(Mandatory)][string]$ContentRoot,
    [Parameter(Mandatory)][string]$LogDirectory
)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $ContentRoot
if ((git rev-parse HEAD) -ne '0c8e076ee0dcea171332b815fde6cc9a48d472e5') { throw 'Expected original content baseline' }
New-Item -ItemType Directory -Force $LogDirectory | Out-Null
$LogDirectory = (Resolve-Path $LogDirectory).Path
function Invoke-Step([string]$Name, [string]$Program, [string[]]$Arguments) {
    $log = Join-Path $LogDirectory "$Name.log"
    & $Program @Arguments *> $log
    $code = $LASTEXITCODE
    "$Name $code $Program $Arguments" | Add-Content (Join-Path $LogDirectory 'content-results.txt')
    if ($code -ne 0) { throw "$Name failed ($code), see $log" }
}
Invoke-Step 'modules' 'git' @('submodule','update','--init','--recursive','--jobs','4')
if ((git -C RobustToolbox rev-parse HEAD) -ne '62d7c07fa68b0cd9a1e20bae2e0b05381fa57b04') { throw 'Unexpected engine baseline' }
Invoke-Step 'restore' 'dotnet' @('restore','SpaceStation14.slnx')
Invoke-Step 'tools-build' 'dotnet' @('build','SpaceStation14.slnx','-c','Tools','--no-restore','-m:4')
