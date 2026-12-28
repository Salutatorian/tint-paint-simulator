[CmdletBinding()]
param(
    [string]$Unity = $env:UNITY_EDITOR,
    [switch]$Check
)

$ErrorActionPreference = 'Stop'
$project = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
if (-not $Unity) {
    $Unity = Join-Path $env:ProgramFiles 'Unity\Hub\Editor\6000.5.5f1\Editor\Unity.exe'
}
if (-not (Test-Path -LiteralPath $Unity -PathType Leaf)) {
    throw 'Pass -Unity with the path to the Unity 6000.5.5f1 editor executable.'
}

$target = if ($Check) { 'Checks' } else { 'Windows' }
$method = if ($Check) { 'TintBuilder.BuildChecks' } else { 'TintBuilder.Build' }
$out = Join-Path $project "Build\$target"
$player = Join-Path $out 'TINT.exe'
$buildLog = Join-Path $project "Build\$target.log"
New-Item -ItemType Directory -Path $out -Force | Out-Null

Write-Host "Building $target with Unity..."
$arguments = @('-batchmode', '-nographics', '-quit', '-projectPath', ('"{0}"' -f $project),
               '-executeMethod', $method, '-logFile', ('"{0}"' -f $buildLog))
$editor = Start-Process -FilePath $Unity -WorkingDirectory $project -ArgumentList $arguments -WindowStyle Hidden -PassThru
$editor.WaitForExit()
if ($editor.ExitCode -ne 0 -or !(Test-Path -LiteralPath $player) -or
    !(Select-String -LiteralPath $buildLog -SimpleMatch 'TINT windows build result Succeeded' -Quiet)) {
    throw "Build failed. Check $buildLog"
}
Write-Host "Built $player"
if (!$Check) { return }

# Use a fresh output directory so an earlier pass can never hide a new failure.
$run = Join-Path $project ('Build\Results\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $run | Out-Null
$log = Join-Path $run 'player.log'
$options = @('-batchmode', '-force-d3d11', '-screen-width', '1152', '-screen-height', '648',
             '-screen-fullscreen', '0', '-silent-crashes', '-logFile', ('"{0}"' -f $log),
             '-tintCheck', ('"{0}"' -f $run))
Write-Host "Running the simulation checks in $run"
$test = Start-Process -FilePath $player -WorkingDirectory $out -ArgumentList $options -WindowStyle Hidden -PassThru
$test.WaitForExit()
if ($test.ExitCode -ne 0 -or !(Test-Path -LiteralPath (Join-Path $run 'pass.txt')) -or
    (Test-Path -LiteralPath (Join-Path $run 'check-failed.txt'))) {
    throw "Player checks failed. Inspect $log"
}

function Get-FrameHash([string]$Name) {
    (Get-FileHash -LiteralPath (Join-Path $run "$Name.png") -Algorithm SHA256).Hash
}
foreach ($trial in 'a', 'b', 'c', 'd') {
    if ((Get-FrameHash "$trial-hold-before") -ne (Get-FrameHash "$trial-hold-after")) {
        throw "Paint changed while paused in trial $trial"
    }
}
foreach ($pair in 'ac', 'bd') {
    $first = $pair[0]
    $second = $pair[1]
    foreach ($frame in 'mix-10-inside', 'mix-50-overhead', 'mix-77-inside', 'open') {
        $same = (Get-FrameHash "$first-$frame") -eq (Get-FrameHash "$second-$frame")
        if ($same -ne ($frame -eq 'open')) {
            throw "Unexpected repeat comparison for pair $pair at $frame"
        }
    }
}
Get-Content -LiteralPath (Join-Path $run 'pass.txt')
Get-Content -LiteralPath (Join-Path $run 'mixing-fps.txt')
Write-Host "Repeat and pause checks passed. Results in $run"
