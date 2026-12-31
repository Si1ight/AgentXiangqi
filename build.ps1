param([switch]$Deep,[switch]$ScriptTests,[string]$Python="python.exe")
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $target = Join-Path $PSScriptRoot 'dist'
    New-Item -ItemType Directory -Path $target -Force | Out-Null
    foreach ($project in @('Client','Cli','Tests')) {
        dotnet build $project -c Release --nologo
        if ($LASTEXITCODE -ne 0) { throw "Build failed ($project)" }
    }
    $xq = (Resolve-Path -LiteralPath '.\Cli\bin\Release\net48\xq.exe').Path
    $checks = (Resolve-Path -LiteralPath '.\Tests\bin\Release\net48\Checks.exe').Path
    $testArgs = @('--cli',$xq)
    if ($Deep) { $testArgs += '--deep' }
    & $checks @testArgs
    if ($LASTEXITCODE -ne 0) { throw 'Verification failed' }
    if ($ScriptTests) {
        & $Python .\Tests\MatchChecks.py $xq
        if ($LASTEXITCODE -ne 0) { throw 'Contest integration failed' }
    }
    foreach($file in @($xq,'.\Client\bin\Release\net48\象棋.exe','.\Docs\AGENTS.md','.\Docs\机制说明.md')){
        Copy-Item -LiteralPath $file -Destination $target -Force
    }
    Write-Output "Package ready in $target"
}
finally { Pop-Location }
