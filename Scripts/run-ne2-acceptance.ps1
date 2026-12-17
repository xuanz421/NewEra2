param(
    [int]$TimeoutSeconds = 300,
    [switch]$CitySmallWindow,
    [switch]$GovernanceOnly,
    [switch]$HistoryExportOnly
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path $PSScriptRoot -Parent
[xml]$project = Get-Content -LiteralPath (Join-Path $repo 'NewEra2.csproj') -Raw -Encoding utf8
$game = [IO.Path]::GetFullPath((Join-Path $repo ([string]$project.Project.PropertyGroup.GameRootRelative)))
$exe = Join-Path $game 'worldbox.exe'
if (!(Test-Path -LiteralPath $exe)) { throw "Missing test game: $exe" }
if (Get-Process worldbox -ErrorAction SilentlyContinue) { throw 'Close existing WorldBox instance before running validation.' }

# Phase 2: Build check first
$buildArgs = @('build', (Join-Path $repo 'NewEra2.csproj'), '-c', 'Debug', '--nologo')
if (Test-Path -LiteralPath (Join-Path $repo 'obj\project.assets.json')) { $buildArgs += '--no-restore' }
& dotnet @buildArgs
if ($LASTEXITCODE -ne 0) { throw 'NewEra2 Debug build failed.' }

$modsRoot = Join-Path $game 'mods'
$existing1x = Join-Path $modsRoot 'NewEra'
$backupRoot = Join-Path $repo 'bin\tmp-1x-backup'
$backup1x = Join-Path $backupRoot 'NewEra'
$targetMod = Join-Path $modsRoot 'NewEra2'
$backup2x = Join-Path $repo 'bin\tmp-2x-backup'
if (Test-Path -LiteralPath $backup2x) { throw "Existing manual test backup needs attention at $backup2x" }
if ((Get-Item -LiteralPath $modsRoot).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected mods directory link.' }

$runId = [Guid]::NewGuid().ToString('N')
$reportDir = Join-Path $repo 'bin\acceptance'
New-Item -ItemType Directory -Path $reportDir -Force | Out-Null
$report = Join-Path $reportDir "ne2-2.4-$runId.tsv"
$log = Join-Path $reportDir "ne2-2.4-$runId.log"

$backedUp1x = $false
$backedUp2x = $false
$createdTestMod = $false
$process = $null
try {
    # Isolate NewEra2 from 1.x test copy by temporarily moving 1.x outside mods/ (restored in finally)
    if (Test-Path -LiteralPath $existing1x) {
        if (Test-Path -LiteralPath $backup1x) { throw "Stale 1.x backup already exists at $backup1x; resolve before continuing." }
        New-Item -ItemType Directory -Path $backupRoot -Force | Out-Null
        Move-Item -LiteralPath $existing1x -Destination $backup1x
        $backedUp1x = $true
    }

    if (Test-Path -LiteralPath $targetMod) {
        $manualMod = Get-Item -LiteralPath $targetMod
        if ($manualMod.FullName -ne $targetMod -or ($manualMod.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            (Get-Content -LiteralPath (Join-Path $targetMod 'mod.json') -Raw | ConvertFrom-Json).GUID -ne 'NEWERA2') {
            throw 'Unexpected mod in the NewEra2 deployment directory.'
        }
        Move-Item -LiteralPath $targetMod -Destination $backup2x
        $backedUp2x = $true
    }
    New-Item -ItemType Directory -Path $targetMod | Out-Null
    $createdTestMod = $true

    foreach ($item in @('Source', 'Locales', 'mod.json', 'default_config.json', 'icon.png')) {
        $src = Join-Path $repo $item
        if (Test-Path -LiteralPath $src) {
            Copy-Item -LiteralPath $src -Destination $targetMod -Recurse -Force
        }
    }

    $targetSource = Join-Path $targetMod 'Source'
    foreach ($file in Get-ChildItem -LiteralPath $targetSource -Filter '*.cs' -File -Recurse) {
        $text = [IO.File]::ReadAllText($file.FullName)
        [IO.File]::WriteAllText($file.FullName, "#define NE2_TESTS`n" + $text, [Text.UTF8Encoding]::new($false))
    }

    $argsList = "-ne2-acceptance-report `"$report`" -logFile `"$log`" -screen-fullscreen 0 -screen-width 1280 -screen-height 800"
    if ($CitySmallWindow) { $argsList += ' -ne2-city-small-window' }
    if ($GovernanceOnly) { $argsList += ' -ne2-governance-only' }
    if ($HistoryExportOnly) { $argsList += ' -ne2-history-export-only' }
    $process = Start-Process -FilePath $exe -WorkingDirectory $game -WindowStyle Hidden -PassThru -ArgumentList $argsList

    if (!('Ne2AcceptanceWindow' -as [type])) {
        Add-Type -TypeDefinition 'using System; using System.Runtime.InteropServices; public static class Ne2AcceptanceWindow { [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr window, int command); }'
    }

    $restoredWindow = $false
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while (!(Test-Path -LiteralPath $report)) {
        $process.Refresh()
        if ($process.HasExited) { break }
        if (!$restoredWindow -and $process.MainWindowHandle -ne [IntPtr]::Zero) {
            $null = [Ne2AcceptanceWindow]::ShowWindow($process.MainWindowHandle, 9)
            $restoredWindow = $true
        }
        if ((Get-Date) -gt $deadline) { throw "NewEra2 acceptance probe timed out. See $log" }
        Start-Sleep -Milliseconds 500
    }

    if (!(Test-Path -LiteralPath $report)) {
        throw "Game exited before writing acceptance report. See $log"
    }

    $results = Get-Content -LiteralPath $report -Encoding utf8
    $results | Write-Output
    if (!$results -or ($results | Where-Object { $_ -notmatch '^(PASS|INFO)\t' })) {
        throw "Acceptance probe reported failures. See $report and $log"
    }

    $finalCheck = if ($HistoryExportOnly) { 'PASS\texport/file' } elseif ($GovernanceOnly) { 'PASS\tgovernance/succession' } else { '(PASS|INFO)\tpersistence/careers-reload' }
    if ($results[-1] -notmatch "^$finalCheck\t") {
        throw "Acceptance report is missing the final check. See $report and $log"
    }

    Add-Type -AssemblyName System.Drawing
    $screenshots = @(
        '.tab-cz.png', '.tree-cz.png', '.tree-en.png',
        '.kingdom-tab-cz.png', '.kingdom-admin-cz.png', '.kingdom-policy-cz.png',
        '.kingdom-academy-cz.png', '.kingdom-library-cz.png', '.kingdom-admin-en.png',
        '.city-technology-cz.png', '.city-topics-cz.png', '.city-foundation-cz.png', '.city-books-cz.png', '.book-tooltip-cz.png',
        '.clan-tab-cz.png', '.clan-affairs-cz.png', '.clan-affairs-en.png',
        '.unit-career-cz.png', '.unit-career-en.png',
        '.history-ledger-cz.png'
    )
    if ($GovernanceOnly) {
        $screenshots = @('.kingdom-policy-cz.png', '.kingdom-affairs-cz.png', '.kingdom-academy-cz.png',
            '.kingdom-library-cz.png', '.kingdom-admin-en.png', '.history-ledger-cz.png', '.clan-history-cz.png',
            '.world-tab.png', '.city-index.png', '.tree-cz.png', '.tree-en.png', '.clan-affairs-cz.png')
    }
    if ($HistoryExportOnly) { $screenshots = @('.world-tab.png', '.prompts.png', '.export.png') }
    foreach ($suffix in $screenshots) {
        $shot = [IO.Path]::ChangeExtension($report, $suffix)
        if (!(Test-Path -LiteralPath $shot)) { throw "Missing screenshot: $shot" }
        $bmp = [Drawing.Bitmap]::FromFile($shot)
        try {
            $lit = 0
            for ($x = 0; $x -lt $bmp.Width; $x += 32) {
                for ($y = 0; $y -lt $bmp.Height; $y += 32) {
                    $p = $bmp.GetPixel($x, $y)
                    if (($p.R + $p.G + $p.B) -gt 15) { $lit++ }
                }
            }
            if ($lit -lt 10) { throw "Screenshot appears blank: $shot" }
        }
        finally { $bmp.Dispose() }
    }

    Write-Output "NE2_ACCEPTANCE_OK"
    Write-Output "Report: $report"
    Write-Output "Log: $log"
}
finally {
    if ($process -ne $null) {
        try {
            $process.Refresh()
            if (!$process.HasExited) {
                $null = $process.CloseMainWindow()
                if (!$process.WaitForExit(3000)) { $process.Kill() }
            }
        }
        finally { $process.Dispose() }
    }

    if ($createdTestMod -and (Test-Path -LiteralPath $targetMod)) {
        $testMod = Get-Item -LiteralPath $targetMod
        if ($testMod.FullName -ne (Join-Path $game 'mods\NewEra2') -or ($testMod.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw 'Unexpected test mod path during cleanup.'
        }
        Remove-Item -LiteralPath $testMod.FullName -Recurse -Force
    }
    if ($backedUp2x) {
        if ((Resolve-Path -LiteralPath $backup2x).Path -ne (Join-Path $repo 'bin\tmp-2x-backup')) { throw 'Unexpected backup path.' }
        Move-Item -LiteralPath $backup2x -Destination $targetMod
    }
    if ($backedUp1x -and (Test-Path -LiteralPath $backup1x)) {
        Move-Item -LiteralPath $backup1x -Destination $existing1x
        Remove-Item -LiteralPath $backupRoot -Force -ErrorAction SilentlyContinue
    }
}
