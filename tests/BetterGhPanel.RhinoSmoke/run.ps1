# Runs each native fixture in its own windowless Rhino, one at a time.
param(
    [string]$PluginPath, # Default: build and test the current source.
    [ValidateRange(1, 3600)][int]$TimeoutSeconds = 60,
    [ValidateSet('capture-safety', 'preview-safety', 'standalone-compatibility', 'input-routing')]
    [string[]]$Fixture = @('capture-safety', 'preview-safety', 'standalone-compatibility', 'input-routing')
)
$ErrorActionPreference = 'Stop'
if (!$PluginPath) {
    & dotnet build "$PSScriptRoot/../../src/BetterGhPanel/BetterGhPanel.csproj" -c Release -f net7.0 --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    $PluginPath = "$PSScriptRoot/../../src/BetterGhPanel/bin/Release/net7.0/BetterGhPanel.gha"
}
$PluginPath = (Resolve-Path $PluginPath).Path
& dotnet build "$PSScriptRoot/BetterGhPanel.RhinoSmoke.csproj" -c Release --nologo -v quiet
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
$output = "$PSScriptRoot/bin/Release/net7.0-windows"
$logs = (New-Item -ItemType Directory -Force "$output/runs/$(Get-Date -Format yyyyMMdd-HHmmss)").FullName
$failed = 0
foreach ($name in $Fixture) {
    $log = "$logs/$name.log"
    $process = Start-Process "$output/BetterGhPanel.RhinoSmoke.exe" -ArgumentList '--fixture', $name, "`"$PluginPath`"" `
        -RedirectStandardOutput $log -RedirectStandardError "$logs/$name.err.log" -WindowStyle Hidden -PassThru
    $null = $process.Handle # Keeps ExitCode readable after the process ends.
    $finished = $process.WaitForExit($TimeoutSeconds * 1000)
    if (!$finished) { $process.Kill($true); $process.WaitForExit() }
    $passed = Select-String -Path $log -Pattern "^PASSED $name`: \d+ checks$"
    if ($finished -and $process.ExitCode -eq 0 -and $passed) { $passed.Line; continue }
    $failed++
    "FAILED ${name}: $(if ($finished) { "exit code $($process.ExitCode)" } else { "stopped after $TimeoutSeconds s" }). Log: $log"
    Get-Content "$logs/$name.err.log" -TotalCount 5
    if (!(Select-String -Path $log -Pattern '^Rhino initialized' -Quiet)) { 'Rhino did not start, so the remaining fixtures were not run.'; break }
}
exit [Math]::Min($failed, 1)
