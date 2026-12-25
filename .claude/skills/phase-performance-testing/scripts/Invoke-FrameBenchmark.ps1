[CmdletBinding(DefaultParameterSetName = "Run")]
param(
    # Run the simulation with no window (see DungeonCrawlerWorld/GameShell/HeadlessBenchmark.cs): seconds
    # instead of ~75s per run, no Draw or frame pacing in the numbers, and a determinism check.
    [Parameter(ParameterSetName = "Run")]
    [switch]$Headless,

    # Also record every named gauge per frame (--diagnostics=gauges): GC collections and pauses,
    # allocation, entity and pool counts, streamer queues. Prints each gauge's summary and the
    # gauges on the slowest frames. Sampling runs after each frame's cost is measured, so the
    # per-system rows stay comparable with runs made without it.
    [Parameter(ParameterSetName = "Run")]
    [switch]$Gauges,

    # How many of the slowest frames -Gauges lists.
    [Parameter(ParameterSetName = "Run")]
    [int]$WorstFrameCount = 10,

    # Copy the current build aside as the "before" side of a later -Compare, then stop. Run it
    # after building the code you want to compare against, before making the change.
    [Parameter(ParameterSetName = "SaveBaseline", Mandatory)]
    [switch]$SaveBaseline,

    # Headless A/B: alternate runs of the saved baseline build and the current build in this one
    # session, and compare per-system medians. Machine drift hits both sides equally.
    [Parameter(ParameterSetName = "Compare", Mandatory)]
    [switch]$Compare,

    # Runs per side. 0 = default: 1 windowed, 5 headless, 3 per side for -Compare.
    [int]$Repeat = 0,

    # Which build to measure. Build it first (dotnet build DungeonCrawlerWorld.sln -c Release).
    # Debug and Release results are never compared with each other: Release inlines and optimises
    # tight loops Debug does not, so every system reads cheaper. Release is what ships.
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug",

    # Default: DungeonCrawlerWorld/GameShell/bin/<Configuration>/net10.0/DungeonCrawlerWorld.exe
    [string]$ExePath = "",
    # Default: Log/phase-benchmarks/baseline-build-<configuration>, or
    # baseline-build-<configuration>-<BaselineName> when a name is given.
    [string]$BaselineDirectory = "",
    # Keeps more than one baseline per configuration: -SaveBaseline writes the named one and
    # -Compare runs against it. The unnamed baseline is untouched.
    [ValidatePattern("^[A-Za-z0-9_-]*$")]
    [string]$BaselineName = "",
    [string]$DiagnosticsDirectory = "Log/diagnostics",
    [string]$OutputDir = "Log/phase-benchmarks",
    # Frame cost depends on what the world is doing, so a run is only comparable against runs of
    # the same seed AND the same frame range -- both are checked against what the game stamps
    # into its report, and both select the comparison baseline.
    [int]$Seed = 1,
    # Simulation frames measured, StartFrame inclusive to EndFrame exclusive. The frames before
    # StartFrame are warm-up (JIT, first fights); 3000 frames is 50 simulated seconds.
    [long]$StartFrame = 600,
    [long]$EndFrame = 3600,
    # Square map width and height, always passed as --map-size= so every report records the real
    # size (runs saved as 0 before 2026-09-15 were FloorBuilder's old 1000x1000 default). 3072 is the
    # 3x3 of neighborhoods, today's default. Part of what makes runs comparable, like the seed and
    # range: a different size is a different workload.
    [int]$MapSize = 3072,
    # More game arguments, separated by spaces (for example "--setting=AurasModule.StressAuraCreaturePercent=100" for the
    # aura stress benchmark). Recorded with every saved run, and only a run with the same ones is a previous run to compare with.
    [string]$ExtraArguments = "",
    [int]$TimeoutSeconds = 300,
    # Default 20 for a single run against a saved one, 10 for -Compare (medians of interleaved
    # runs are much tighter).
    [double]$RegressionPercent = -1,
    [double]$RegressionMinMsPerFrame = 0.02,
    # A windowed run whose wall-clock time exceeds FrameCount/60 seconds by more than this fraction
    # fell behind, so FNA ran several Updates per Draw -- Draw costs per frame aren't comparable.
    [double]$FellBehindTolerance = 0.10
)

$ErrorActionPreference = "Stop"

if ([string]::IsNullOrEmpty($ExePath)) {
    $ExePath = "DungeonCrawlerWorld/GameShell/bin/$Configuration/net10.0/DungeonCrawlerWorld.exe"
}
if ([string]::IsNullOrEmpty($BaselineDirectory)) {
    $BaselineDirectory = "Log/phase-benchmarks/baseline-build-$($Configuration.ToLowerInvariant())"
    if (-not [string]::IsNullOrEmpty($BaselineName)) { $BaselineDirectory += "-$BaselineName" }
}

function Assert-GameNotRunning {
    # Refuse rather than kill: an already-running game may be someone's session, and two
    # instances would compete for the CPU and skew both.
    $existing = @(Get-Process -Name DungeonCrawlerWorld -ErrorAction SilentlyContinue)
    if ($existing.Count -gt 0) {
        throw "DungeonCrawlerWorld is already running (pid $($existing.Id -join ', ')). Close it before benchmarking."
    }
}

# Flattens a benchmark report's Update/Draw sections into "Category.Group.Name" -> ms/frame.
function Get-PerFrameMap {
    param($Report)

    $perFrame = @{}
    foreach ($category in @("Update", "Draw")) {
        $section = $Report.$category
        if (-not $section) { continue }
        foreach ($groupProperty in $section.PSObject.Properties) {
            foreach ($item in $groupProperty.Value) {
                $perFrame["$category.$($groupProperty.Name).$($item.Name)"] = [double]$item.MillisecondsPerFrame
            }
        }
    }
    return $perFrame
}

# The slowest single EcsContext.Update frame in the range; null for a build whose report predates
# WorstMilliseconds.
function Get-WorstUpdateFrame {
    param($Report)

    $item = @($Report.Update.GameLoop) | Where-Object { $_.Name -eq "EcsContext.Update (all systems)" } | Select-Object -First 1
    if ($null -eq $item -or $null -eq $item.WorstMilliseconds) { return $null }
    return [double]$item.WorstMilliseconds
}

# One line per run: its worst frame.
function Write-RunDetails {
    param($Runs, [string]$Label)

    for ($i = 0; $i -lt $Runs.Count; $i++) {
        $run = $Runs[$i]
        $worst = if ($null -ne $run.WorstFrameMs) { "{0:N2} ms" -f $run.WorstFrameMs } else { "n/a" }
        Write-Host "  $Label run $($i + 1): worst frame $worst"
    }
}

# The one limit: a frame must fit in 1/60 s. Costs may creep up from feature to feature, so long as the
# game holds a steady 60 fps; periodic cleanups take the drift back.
$FrameBudgetMs = 1000.0 / 60.0

# Everything measured in a frame: the simulation, and when windowed the UI's update and draw with the
# sprite batch's flush.
$FrameParts = @(
    @{ Category = "Update"; Name = "EcsContext.Update (all systems)" },
    @{ Category = "Update"; Name = "Shell.Update" },
    @{ Category = "Draw"; Name = "Shell.Draw" },
    @{ Category = "Draw"; Name = "SpriteBatch.End" })

# Prints a frame's measured processor time against $FrameBudgetMs, on average and at worst, as the median
# of one side's runs: every run plays the same frames, so one that is really too dear is too dear in most
# of them, and a spike in a single run (listed by Write-RunDetails) is the machine's. Returns whether both fit.
function Write-FrameBudget {
    param($Runs, [string]$Label)

    $averages = @()
    $worsts = @()
    foreach ($run in $Runs) {
        $average = 0.0
        $worst = 0.0
        foreach ($part in $FrameParts) {
            $item = @($run.Report.($part.Category).GameLoop) | Where-Object { $_.Name -eq $part.Name } | Select-Object -First 1
            if ($null -eq $item) { continue }
            $average += [double]$item.MillisecondsPerFrame
            if ($null -ne $item.WorstMilliseconds) { $worst += [double]$item.WorstMilliseconds }
        }
        $averages += $average
        $worsts += $worst
    }

    $average = Get-Median -Values $averages
    $worst = Get-Median -Values $worsts
    $averageFits = $average -le $FrameBudgetMs
    $worstFits = $worst -le $FrameBudgetMs
    $averageText = if ($averageFits) { "within" } else { "OVER BUDGET" }
    $worstText = if ($worstFits) { "within" } else { "OVER BUDGET" }
    Write-Host ("  {0}: average {1:N2} ms ({2:P0} of {3:N2} ms at 60 fps, {4}); worst at most {5:N2} ms ({6:P0}, {7})" -f $Label, $average, ($average / $FrameBudgetMs), $FrameBudgetMs, $averageText, $worst, ($worst / $FrameBudgetMs), $worstText)
    return $averageFits -and $worstFits
}

function Get-Median {
    param([double[]]$Values)

    $sorted = @($Values | Sort-Object)
    $middle = [math]::Floor($sorted.Count / 2)
    if ($sorted.Count % 2 -eq 1) { return $sorted[$middle] }
    return ($sorted[$middle - 1] + $sorted[$middle]) / 2
}

# One launch of the game, start to finish. Returns the report, its per-frame map and (headless
# only) the world fingerprint.
function Invoke-BenchmarkRun {
    param([string]$Exe, [bool]$RunHeadless)

    $gameArguments = @("--seed=$Seed", "--benchmark-frames=$StartFrame-$EndFrame")
    $gameArguments += "--map-size=$MapSize"
    $gameArguments += @($ExtraArguments -split "\s+" | Where-Object { $_ })
    $diagnosticsFeatures = @()
    if (-not $RunHeadless) { $diagnosticsFeatures += "frame" }
    if ($Gauges) { $diagnosticsFeatures += "gauges" }
    if ($diagnosticsFeatures.Count -gt 0) {
        $gameArguments = @("--diagnostics=$($diagnosticsFeatures -join ',')") + $gameArguments
    }
    if ($RunHeadless) {
        $gameArguments = @("--headless") + $gameArguments
    }

    $stdoutPath = [System.IO.Path]::GetTempFileName()
    $stderrPath = [System.IO.Path]::GetTempFileName()
    $startedAt = Get-Date
    $process = Start-Process -FilePath $Exe -ArgumentList $gameArguments -PassThru `
        -RedirectStandardOutput $stdoutPath -RedirectStandardError $stderrPath

    $benchmarkFile = $null
    try {
        # The game writes benchmark-<timestamp>-<pid>.json the moment frame EndFrame - 1 ends.
        # Process ids are reused, so an older report can carry this run's pid; only a file written
        # after this run started is its own.
        $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
        while ($true) {
            $benchmarkFile = Get-ChildItem -Path $DiagnosticsDirectory -Filter "benchmark-*-$($process.Id).json" -ErrorAction SilentlyContinue |
                Where-Object { $_.LastWriteTime -ge $startedAt } | Select-Object -First 1
            if ($null -ne $benchmarkFile -and (-not $RunHeadless -or $process.HasExited)) { break }

            if ($process.HasExited -and $null -eq $benchmarkFile) {
                $errorText = Get-Content -LiteralPath $stderrPath -Raw
                throw "The game exited (code $($process.ExitCode)) before writing its benchmark report. $errorText"
            }
            if ((Get-Date) -gt $deadline) {
                throw "No benchmark report after ${TimeoutSeconds}s. A windowed game may be paused or showing a blocking notification -- simulation frames only advance while unpaused."
            }
            Start-Sleep -Milliseconds 500
        }

        # Written with a single File.WriteAllText; a short pause keeps a read from racing it.
        Start-Sleep -Milliseconds 300
        $report = Get-Content -LiteralPath $benchmarkFile.FullName -Raw | ConvertFrom-Json

        # The gauge report is written right after the benchmark report, on the same frame.
        $gaugeReport = $null
        $gaugeFile = $null
        if ($Gauges) {
            while ($true) {
                $gaugeFile = Get-ChildItem -Path $DiagnosticsDirectory -Filter "gauges-*-$($process.Id).json" -ErrorAction SilentlyContinue |
                    Where-Object { $_.LastWriteTime -ge $startedAt } | Select-Object -First 1
                if ($null -ne $gaugeFile) { break }
                if ((Get-Date) -gt $deadline -or ($process.HasExited -and $null -eq $gaugeFile)) {
                    throw "The run wrote its benchmark report but no gauge report. A build from before named gauges ignores --diagnostics=gauges."
                }
                Start-Sleep -Milliseconds 200
            }

            Start-Sleep -Milliseconds 300
            $gaugeReport = Get-Content -LiteralPath $gaugeFile.FullName -Raw | ConvertFrom-Json
        }
    }
    finally {
        if (-not $process.HasExited) {
            Stop-Process -Id $process.Id -Force
            $process.WaitForExit(10000) | Out-Null
        }
    }

    $fingerprint = $null
    $stdout = Get-Content -LiteralPath $stdoutPath -Raw
    if ($stdout -match "\[Headless\] Fingerprint (\w+)") { $fingerprint = $Matches[1] }
    Remove-Item -LiteralPath $stdoutPath, $stderrPath -ErrorAction SilentlyContinue

    if ([int]$report.RandomSeed -ne $Seed -or [long]$report.StartFrame -ne $StartFrame -or [long]$report.EndFrame -ne $EndFrame) {
        throw "$($benchmarkFile.Name) is seed $($report.RandomSeed), frames $($report.StartFrame)-$($report.EndFrame); expected seed $Seed, frames $StartFrame-$EndFrame."
    }
    if ($RunHeadless -and $null -eq $fingerprint) {
        throw "Headless run pid $($process.Id) printed no fingerprint."
    }
    if ($null -ne $report.Conditions) {
        if ($report.Conditions.BuildConfiguration -ne $Configuration) {
            throw "$($benchmarkFile.Name) was measured on a $($report.Conditions.BuildConfiguration) build; expected $Configuration ($Exe)."
        }
        if ([bool]$report.Conditions.IsHeadless -ne $RunHeadless) {
            throw "$($benchmarkFile.Name) says headless=$($report.Conditions.IsHeadless); this run asked for headless=$RunHeadless."
        }
    }

    $perFrame = Get-PerFrameMap -Report $report
    if ($perFrame.Count -eq 0) {
        throw "$($benchmarkFile.Name) recorded nothing inside frames $StartFrame-$EndFrame."
    }

    return [pscustomobject]@{
        Report          = $report
        PerFrame        = $perFrame
        Fingerprint     = $fingerprint
        WorstFrameMs    = Get-WorstUpdateFrame -Report $report
        GaugeReport     = $gaugeReport
        GaugeFile       = if ($gaugeFile) { $gaugeFile.FullName } else { $null }
    }
}

# Formats a gauge value by its name's unit suffix, as the Diagnostics window does.
function Format-GaugeValue {
    param([string]$GaugeName, [double]$Value)

    if ($GaugeName.EndsWith("Bytes")) { return "{0:N1} MB" -f ($Value / 1MB) }
    if ($GaugeName.EndsWith("Milliseconds")) { return "{0:N2} ms" -f $Value }
    if ($Value -eq [math]::Floor($Value)) { return "{0:N0}" -f $Value }
    return "{0:N2}" -f $Value
}

# Every gauge's summary over the range, then the slowest frames with what the gauges recorded on
# each: every counter that moved that frame, and every level that changed from the frame before.
function Write-GaugeReport {
    param($GaugeReport, [string]$GaugeFile)

    Write-Host "Gauges ($GaugeFile):"
    foreach ($gauge in $GaugeReport.Gauges) {
        $name = "$($gauge.Group)/$($gauge.Name)"
        if ($gauge.Kind -eq "Cumulative") {
            Write-Host ("  {0,-50} total {1}, max {2}/frame at {3}, {4:N0} frames nonzero" -f $name, (Format-GaugeValue $gauge.Name $gauge.Total), (Format-GaugeValue $gauge.Name $gauge.MaximumPerFrame), $gauge.MaximumFrame, $gauge.FramesNonzero)
        } else {
            Write-Host ("  {0,-50} mean {1} (min {2}, max {3} at {4})" -f $name, (Format-GaugeValue $gauge.Name $gauge.Mean), (Format-GaugeValue $gauge.Name $gauge.Minimum), (Format-GaugeValue $gauge.Name $gauge.Maximum), $gauge.MaximumFrame)
        }
    }

    $frameCost = @($GaugeReport.Gauges | Where-Object { $_.Group -eq "Frame" -and $_.Name -eq "UpdateMilliseconds" })[0]
    if ($null -eq $frameCost) { return }

    # What a gauge did on a frame: a counter's value, a level's change from the frame before. It is
    # listed on a slow frame only when that is unusual for it -- beyond its own 95th percentile
    # across the range -- so a gauge that moves every frame (allocation, heap) shows only when it
    # moves more than usual, and a rare one (a gen-1 collection) whenever it moves at all.
    $gaugeMovements = @{}
    $unusualMovementThresholds = @{}
    foreach ($gauge in $GaugeReport.Gauges) {
        if ($gauge.Group -eq "Frame") { continue }
        $series = [double[]]@($gauge.Series)
        $movements = [double[]]::new($series.Count)
        for ($i = 0; $i -lt $series.Count; $i++) {
            $movements[$i] = if ($gauge.Kind -eq "Cumulative") { $series[$i] } elseif ($i -gt 0) { $series[$i] - $series[$i - 1] } else { 0 }
        }

        $sortedMagnitudes = @($movements | ForEach-Object { [math]::Abs($_) } | Sort-Object)
        $gaugeMovements["$($gauge.Group)/$($gauge.Name)"] = $movements
        $unusualMovementThresholds["$($gauge.Group)/$($gauge.Name)"] = $sortedMagnitudes[[math]::Min($sortedMagnitudes.Count - 1, [math]::Floor($sortedMagnitudes.Count * 0.95))]
    }

    $frameCostSeries = @($frameCost.Series)
    $worstFrameIndices = 0..($frameCostSeries.Count - 1) | Sort-Object { -$frameCostSeries[$_] } | Select-Object -First $WorstFrameCount
    Write-Host ""
    Write-Host "Slowest $WorstFrameCount frames, with every gauge that moved more than it usually does (a counter's value, a level's change):"
    foreach ($frameIndex in $worstFrameIndices) {
        $events = @()
        foreach ($gauge in $GaugeReport.Gauges) {
            if ($gauge.Group -eq "Frame") { continue }
            $movement = $gaugeMovements["$($gauge.Group)/$($gauge.Name)"][$frameIndex]
            if ($movement -eq 0 -or [math]::Abs($movement) -le $unusualMovementThresholds["$($gauge.Group)/$($gauge.Name)"]) { continue }

            if ($gauge.Kind -eq "Cumulative") {
                $events += "$($gauge.Name) $(Format-GaugeValue $gauge.Name $movement)"
            } else {
                $events += "$($gauge.Name) $(Format-GaugeValue $gauge.Name ([double]$gauge.Series[$frameIndex])) ($(if ($movement -gt 0) { '+' })$(Format-GaugeValue $gauge.Name $movement))"
            }
        }

        $frame = [long]$GaugeReport.StartFrame + $frameIndex
        Write-Host ("  frame {0,6}  {1,9}  {2}" -f $frame, (Format-GaugeValue "Milliseconds" $frameCostSeries[$frameIndex]), ($events -join ", "))
    }
}

# Per-entry median, min and max across runs.
function Get-Summary {
    param($Runs)

    $keys = @($Runs | ForEach-Object { $_.PerFrame.Keys }) | Select-Object -Unique
    $summary = @{}
    foreach ($key in $keys) {
        $values = [double[]]@($Runs | ForEach-Object { if ($_.PerFrame.ContainsKey($key)) { $_.PerFrame[$key] } else { 0.0 } })
        $summary[$key] = [pscustomobject]@{
            Median = Get-Median -Values $values
            Min    = ($values | Measure-Object -Minimum).Minimum
            Max    = ($values | Measure-Object -Maximum).Maximum
        }
    }
    return $summary
}

# Two runs of the same build and seed must end in the same world. Different fingerprints mean the
# simulation isn't deterministic, and the runs measured different workloads.
function Test-Deterministic {
    param($Runs, [string]$Label)

    $distinct = @($Runs | ForEach-Object { $_.Fingerprint } | Select-Object -Unique)
    if ($distinct.Count -gt 1) {
        Write-Host "WARNING: $Label runs ended in different worlds (fingerprints $($distinct -join ', ')). The simulation is not deterministic for this seed -- its costs are not comparable run to run. Investigate before trusting any numbers."
        return $false
    }
    return $true
}

function Get-GitInfo {
    $commit = $null
    $branch = $null
    $dirty = $null
    try { $commit = (git rev-parse --short HEAD 2>$null) } catch {}
    try { $branch = (git branch --show-current 2>$null) } catch {}
    try { $dirty = @(git status --porcelain 2>$null).Count -gt 0 } catch {}
    return [pscustomobject]@{ Commit = $commit; Branch = $branch; HasUncommittedChanges = $dirty }
}

$exeDirectory = Split-Path -Parent $ExePath
$exeName = Split-Path -Leaf $ExePath

if (-not (Test-Path -LiteralPath $ExePath)) {
    throw "Game exe not found: $ExePath. Run 'dotnet build DungeonCrawlerWorld.sln' first."
}

# ---------------------------------------------------------------------------------------------
# -SaveBaseline: copy the build aside and stop.
# ---------------------------------------------------------------------------------------------
if ($SaveBaseline) {
    if (Test-Path -LiteralPath $BaselineDirectory) {
        Remove-Item -LiteralPath $BaselineDirectory -Recurse -Force
    }
    New-Item -ItemType Directory -Force -Path $BaselineDirectory | Out-Null
    Copy-Item -Path (Join-Path $exeDirectory "*") -Destination $BaselineDirectory -Recurse -Force

    $git = Get-GitInfo
    [ordered]@{
        savedUtc              = (Get-Date).ToUniversalTime().ToString("o")
        configuration         = $Configuration
        gitCommit             = $git.Commit
        hasUncommittedChanges = $git.HasUncommittedChanges
        source                = (Resolve-Path -LiteralPath $exeDirectory).Path
    } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $BaselineDirectory "baseline-info.json") -Encoding utf8

    Write-Host "Saved the current build as the A/B baseline: $BaselineDirectory (commit $($git.Commit)$(if ($git.HasUncommittedChanges) { ', with uncommitted changes' }))."
    Write-Host "Make the change, rebuild, then run with -Compare."
    exit 0
}

Assert-GameNotRunning

# ---------------------------------------------------------------------------------------------
# -Compare: interleaved headless A/B.
# ---------------------------------------------------------------------------------------------
if ($Compare) {
    $baselineExe = Join-Path $BaselineDirectory $exeName
    if (-not (Test-Path -LiteralPath $baselineExe)) {
        throw "No saved baseline build at $baselineExe. Build the 'before' code and run with -SaveBaseline first."
    }
    $baselineInfo = Get-Content -LiteralPath (Join-Path $BaselineDirectory "baseline-info.json") -Raw | ConvertFrom-Json

    $pairs = if ($Repeat -gt 0) { $Repeat } else { 3 }
    $threshold = if ($RegressionPercent -ge 0) { $RegressionPercent } else { 10 }

    Write-Host "A/B, headless, $Configuration, seed $Seed, frames $StartFrame-$EndFrame, map $MapSize, $pairs runs per side, interleaved$(if ($ExtraArguments) { ", arguments: $ExtraArguments" })"
    Write-Host "  A (baseline): $baselineExe  (saved $($baselineInfo.savedUtc), commit $($baselineInfo.gitCommit))"
    Write-Host "  B (current):  $ExePath"

    $runsA = @()
    $runsB = @()
    for ($i = 1; $i -le $pairs; $i++) {
        # Alternate which side goes first, so a slow drift over the session doesn't always
        # penalise the same side.
        $order = if ($i % 2 -eq 1) { @("A", "B") } else { @("B", "A") }
        foreach ($side in $order) {
            Write-Host "  run $i/$pairs $side..."
            if ($side -eq "A") { $runsA += Invoke-BenchmarkRun -Exe $baselineExe -RunHeadless $true }
            else { $runsB += Invoke-BenchmarkRun -Exe $ExePath -RunHeadless $true }
        }
    }

    Write-Host ""
    $deterministicA = Test-Deterministic -Runs $runsA -Label "A (baseline)"
    $deterministicB = Test-Deterministic -Runs $runsB -Label "B (current)"
    $sameWorld = $deterministicA -and $deterministicB -and $runsA[0].Fingerprint -eq $runsB[0].Fingerprint
    if ($deterministicA -and $deterministicB) {
        if ($sameWorld) {
            Write-Host "A and B simulated the same world (fingerprint $($runsA[0].Fingerprint)): the change affected cost only, so every row compares like with like."
        } else {
            Write-Host "A and B simulated DIFFERENT worlds (fingerprints $($runsA[0].Fingerprint) vs $($runsB[0].Fingerprint)): the change altered gameplay, so some rows differ because the game did different things, not only because code got faster or slower."
        }
    }
    Write-Host ""

    Write-RunDetails -Runs $runsA -Label "A"
    Write-RunDetails -Runs $runsB -Label "B"
    Write-Host ""

    Write-Host "Frame budget (simulation only):"
    $null = Write-FrameBudget -Runs $runsA -Label "A"
    $withinBudget = Write-FrameBudget -Runs $runsB -Label "B"
    Write-Host ""

    $summaryA = Get-Summary -Runs $runsA
    $summaryB = Get-Summary -Runs $runsB
    $keys = @($summaryA.Keys) + @($summaryB.Keys) | Select-Object -Unique |
        Sort-Object { if ($summaryB.ContainsKey($_)) { -$summaryB[$_].Median } else { 0 } }

    $header = "{0,-53} {1,10} {2,10} {3,8} {4,9}  {5}" -f "System (ms/frame, median)", "A", "B", "Delta%", "A spread", "Flag"
    Write-Host $header
    Write-Host ("-" * $header.Length)

    $regressions = @()
    $improvements = @()
    $rows = [ordered]@{}
    foreach ($key in $keys) {
        $a = if ($summaryA.ContainsKey($key)) { $summaryA[$key] } else { [pscustomobject]@{ Median = 0.0; Min = 0.0; Max = 0.0 } }
        $b = if ($summaryB.ContainsKey($key)) { $summaryB[$key] } else { [pscustomobject]@{ Median = 0.0; Min = 0.0; Max = 0.0 } }
        $delta = $b.Median - $a.Median
        $deltaPct = if ($a.Median -gt 0) { [math]::Round(($delta / $a.Median) * 100, 1) } else { $null }
        $spreadPct = if ($a.Median -gt 0) { [math]::Round((($a.Max - $a.Min) / $a.Median) * 100, 1) } else { 0 }

        # Flag only outside A's own run-to-run range, not just past a percentage: a system whose A
        # runs spread 15% can't be called 12% slower from one comparison.
        $flag = ""
        if ($null -ne $deltaPct -and [math]::Abs($delta) -ge $RegressionMinMsPerFrame -and [math]::Abs($deltaPct) -ge $threshold) {
            if ($delta -gt 0 -and $b.Median -gt $a.Max) { $flag = "REGRESSION"; $regressions += $key }
            elseif ($delta -lt 0 -and $b.Median -lt $a.Min) { $flag = "IMPROVED"; $improvements += $key }
        }

        $rows[$key] = [ordered]@{ a = [math]::Round($a.Median, 4); b = [math]::Round($b.Median, 4); deltaPercent = $deltaPct; aSpreadPercent = $spreadPct; flag = $flag }
        $deltaText = if ($null -eq $deltaPct) { "n/a" } else { "$deltaPct%" }
        Write-Host ("{0,-53} {1,10:N4} {2,10:N4} {3,8} {4,8}%  {5}" -f $key, $a.Median, $b.Median, $deltaText, $spreadPct, $flag)
    }

    $git = Get-GitInfo
    $result = [ordered]@{
        timestampUtc   = (Get-Date).ToUniversalTime().ToString("o")
        sampling       = "ab-headless"
        configuration  = $Configuration
        unit           = "ms/frame"
        randomSeed     = $Seed
        mapSize        = $MapSize
        extraArguments = $ExtraArguments
        startFrame     = $StartFrame
        endFrame       = $EndFrame
        runsPerSide    = $pairs
        baseline       = $baselineInfo
        currentCommit  = $git.Commit
        currentDirty   = $git.HasUncommittedChanges
        fingerprintA   = @($runsA | ForEach-Object { $_.Fingerprint })
        fingerprintB   = @($runsB | ForEach-Object { $_.Fingerprint })
        sameWorld      = $sameWorld
        worstFrameMsA  = @($runsA | ForEach-Object { $_.WorstFrameMs })
        worstFrameMsB  = @($runsB | ForEach-Object { $_.WorstFrameMs })
        frameBudgetMs  = [math]::Round($FrameBudgetMs, 2)
        withinBudget   = $withinBudget
        systems        = $rows
    }
    New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
    $outFile = Join-Path $OutputDir ("ab-{0}.json" -f (Get-Date).ToUniversalTime().ToString("yyyyMMdd-HHmmss"))
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $outFile -Encoding utf8

    Write-Host ""
    Write-Host "Saved: $outFile"
    if ($regressions.Count -gt 0) { Write-Host "REGRESSIONS (>=$threshold%, >=${RegressionMinMsPerFrame}ms/frame, outside A's range): $($regressions -join ', ')" }
    if ($improvements.Count -gt 0) { Write-Host "Improvements (same rule): $($improvements -join ', ')" }
    if ($regressions.Count -eq 0 -and $improvements.Count -eq 0) { Write-Host "No change beyond A's own run-to-run range and the threshold." }
    exit 0
}

# ---------------------------------------------------------------------------------------------
# Default: a benchmark of the current build, compared against the last saved comparable run.
# ---------------------------------------------------------------------------------------------
$runCount = if ($Repeat -gt 0) { $Repeat } elseif ($Headless) { 5 } else { 1 }
$threshold = if ($RegressionPercent -ge 0) { $RegressionPercent } else { 20 }
$sampling = if ($Headless) { "frame-range-headless" } else { "frame-range" }

Write-Host "$(if ($Headless) { 'Headless' } else { 'Windowed' }) benchmark, $Configuration, seed $Seed, frames $StartFrame-$EndFrame, map $MapSize, $runCount run(s)$(if ($ExtraArguments) { ", arguments: $ExtraArguments" })"
$runs = @()
for ($i = 1; $i -le $runCount; $i++) {
    if ($runCount -gt 1) { Write-Host "  run $i/$runCount..." }
    $runs += Invoke-BenchmarkRun -Exe $ExePath -RunHeadless $Headless.IsPresent
}

if ($Headless) {
    if (Test-Deterministic -Runs $runs -Label "Headless") {
        Write-Host "All $runCount runs ended in the same world (fingerprint $($runs[0].Fingerprint))."
    }
}
Write-RunDetails -Runs $runs -Label $(if ($Headless) { "Headless" } else { "Windowed" })
Write-Host "Frame budget ($(if ($Headless) { 'simulation only' } else { 'simulation, UI update and draw' })):"
$withinBudget = Write-FrameBudget -Runs $runs -Label $(if ($Headless) { "Headless" } else { "Windowed" })

if ($Gauges) {
    # One run's gauges stand for all: the same seed plays the same world, and only the timing
    # and the GC's exact frames move between runs.
    Write-Host ""
    Write-GaugeReport -GaugeReport $runs[0].GaugeReport -GaugeFile $runs[0].GaugeFile
    Write-Host ""
}

$summary = Get-Summary -Runs $runs
$medians = [ordered]@{}
foreach ($key in ($summary.Keys | Sort-Object { -$summary[$_].Median })) {
    $medians[$key] = [math]::Round($summary[$key].Median, 4)
}

$fellBehind = $false
if (-not $Headless) {
    $report = $runs[0].Report
    $expectedWallClockMs = $report.FrameCount / 60.0 * 1000.0
    $fellBehind = $report.WallClockMilliseconds -gt $expectedWallClockMs * (1 + $FellBehindTolerance)
}

$git = Get-GitInfo
$result = [ordered]@{
    timestampUtc          = (Get-Date).ToUniversalTime().ToString("o")
    gitCommit             = $git.Commit
    gitBranch             = $git.Branch
    hasUncommittedChanges = $git.HasUncommittedChanges
    sampling              = $sampling
    configuration         = $Configuration
    unit                  = "ms/frame"
    randomSeed            = $Seed
    mapSize               = $MapSize
    extraArguments        = $ExtraArguments
    startFrame            = $StartFrame
    endFrame              = $EndFrame
    runs                  = $runCount
    fingerprint           = $runs[0].Fingerprint
    worstFrameMs          = @($runs | ForEach-Object { $_.WorstFrameMs })
    frameBudgetMs         = [math]::Round($FrameBudgetMs, 2)
    withinBudget          = $withinBudget
    wallClockMilliseconds = @($runs | ForEach-Object { [math]::Round([double]$_.Report.WallClockMilliseconds, 1) })
    fellBehind            = $fellBehind
    gaugeReports          = @($runs | Where-Object { $_.GaugeFile } | ForEach-Object { $_.GaugeFile })
    systems               = $medians
}

New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$outFile = Join-Path $OutputDir ("{0}.json" -f (Get-Date).ToUniversalTime().ToString("yyyyMMdd-HHmmss"))
$result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $outFile -Encoding utf8

Write-Host "Saved benchmark: $outFile"
if (-not $Headless) {
    Write-Host ("Wall clock {0:N1}s for {1} frames (real time would be {2:N1}s)" -f ($runs[0].Report.WallClockMilliseconds / 1000), $runs[0].Report.FrameCount, ($runs[0].Report.FrameCount / 60.0))
    if ($fellBehind) {
        Write-Host "WARNING: the run fell behind real time -- Update costs are still comparable, Draw costs per frame are not."
    }
}
Write-Host ""

# Only an earlier run of the same sampling mode, seed and range is a valid comparison. Windowed
# and headless never compare to each other: headless has no Draw between frames, so every system
# reads far cheaper.
$outFullPath = (Resolve-Path -LiteralPath $outFile).Path
$previousFile = $null
$previous = $null
$skipped = 0
foreach ($candidate in (Get-ChildItem -Path $OutputDir -Filter "2*.json" | Where-Object { $_.FullName -ne $outFullPath } | Sort-Object Name -Descending)) {
    $candidateReport = Get-Content -LiteralPath $candidate.FullName -Raw | ConvertFrom-Json
    # Files from before -Configuration existed were all Debug.
    $candidateConfiguration = if ($candidateReport.configuration) { $candidateReport.configuration } else { "Debug" }
    if ($candidateReport.sampling -eq $sampling -and
        $candidateConfiguration -eq $Configuration -and
        [int]$candidateReport.randomSeed -eq $Seed -and
        [int]$candidateReport.mapSize -eq $MapSize -and
        [string]$(if ($candidateReport.extraArguments) { $candidateReport.extraArguments } else { "" }) -eq $ExtraArguments -and
        [long]$candidateReport.startFrame -eq $StartFrame -and
        [long]$candidateReport.endFrame -eq $EndFrame) {
        $previousFile = $candidate
        $previous = $candidateReport
        break
    }
    $skipped++
}

if ($null -eq $previousFile) {
    Write-Host "No previous $Configuration $sampling seed-$Seed, frames $StartFrame-$EndFrame benchmark in $OutputDir -- this is the first recorded baseline for it."
    if ($skipped -gt 0) {
        Write-Host "($skipped earlier file(s) skipped: a different configuration, seed, frame range or sampling mode, so not comparable.)"
    }
    Write-Host ""
    Write-Host ("{0,-55} {1,10} {2,10}" -f "System", "ms/frame", "spread")
    foreach ($name in $medians.Keys) {
        $entry = $summary[$name]
        $spread = if ($entry.Median -gt 0 -and $runCount -gt 1) { "{0:N1}%" -f ((($entry.Max - $entry.Min) / $entry.Median) * 100) } else { "" }
        Write-Host ("{0,-55} {1,10:N4} {2,10}" -f $name, $medians[$name], $spread)
    }
    exit 0
}

Write-Host "Comparing against previous run: $($previousFile.Name) (commit $($previous.gitCommit), $($previous.timestampUtc))"
Write-Host "Only valid if that run was made in this same sitting -- machine state alone has moved every row ~40% between sessions. For a before/after of a change, use -SaveBaseline and -Compare."
if ($skipped -gt 0) {
    Write-Host "($skipped newer file(s) skipped: a different configuration, seed, frame range or sampling mode, so not comparable.)"
}
if ($previous.fellBehind) {
    Write-Host "WARNING: the previous run fell behind real time -- its Draw costs per frame are not comparable."
}
if ($Headless -and $previous.fingerprint -and $previous.fingerprint -ne $runs[0].Fingerprint) {
    Write-Host "NOTE: the previous run ended in a different world (fingerprint $($previous.fingerprint) vs $($runs[0].Fingerprint)) -- gameplay changed between them."
}
Write-Host ""

$prevSystems = @{}
if ($previous.systems) {
    $previous.systems.PSObject.Properties | ForEach-Object { $prevSystems[$_.Name] = [double]$_.Value }
}

$allCompareNames = @($medians.Keys) + @($prevSystems.Keys) | Select-Object -Unique |
    Sort-Object { if ($medians.Contains($_)) { -$medians[$_] } else { 0 } }

$header = "{0,-53} {1,10} {2,10} {3,10} {4,8}  {5}" -f "System (ms/frame)", "Current", "Previous", "Delta", "Delta%", "Flag"
Write-Host $header
Write-Host ("-" * $header.Length)

$regressions = @()
foreach ($name in $allCompareNames) {
    $cur = if ($medians.Contains($name)) { $medians[$name] } else { 0.0 }
    $prev = if ($prevSystems.ContainsKey($name)) { $prevSystems[$name] } else { 0.0 }
    $delta = $cur - $prev
    $deltaPctStr = "n/a"
    $isRegression = $false
    if ($prev -gt 0) {
        $deltaPct = [math]::Round(($delta / $prev) * 100, 1)
        $deltaPctStr = "$deltaPct%"
        if ($delta -ge $RegressionMinMsPerFrame -and $deltaPct -ge $threshold) {
            $isRegression = $true
        }
    }
    $flag = if ($isRegression) { "REGRESSION" } else { "" }
    if ($isRegression) { $regressions += $name }
    Write-Host ("{0,-53} {1,10:N4} {2,10:N4} {3,10:N4} {4,8}  {5}" -f $name, $cur, $prev, $delta, $deltaPctStr, $flag)
}

Write-Host ""
if ($regressions.Count -gt 0) {
    Write-Host "Flagged regressions (>=$threshold% and >=${RegressionMinMsPerFrame}ms/frame increase): $($regressions -join ', ')"
} else {
    Write-Host "No regressions above threshold (>=$threshold% and >=${RegressionMinMsPerFrame}ms/frame)."
}
