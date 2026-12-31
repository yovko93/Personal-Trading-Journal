# Windows / PowerShell 7 regression test. The cleanup script only sees the temporary fixture.
$ErrorActionPreference = 'Stop'
$fixture = [IO.Directory]::CreateTempSubdirectory('ptj-cleanup-')
$now = [DateTime]::UtcNow
$old = $now.AddHours(-73)
$recent = $now.AddHours(-71)
$complete = @'
[
  {"Stage":"exclusive-wpf","Project":"personaltradingjournal.desktop.tests"},
  {"Stage":"parallel","Project":"personaltradingjournal.desktop.tests","Failed":1},
  {"Stage":"parallel","Project":"personaltradingjournal.domain.tests"},
  {"Stage":"parallel","Project":"personaltradingjournal.application.tests"},
  {"Stage":"parallel","Project":"personaltradingjournal.infrastructure.tests"}
]
'@

function New-FixtureFile([string]$Path, [string]$Content = 'test') {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Path))
    [IO.File]::WriteAllText($Path, $Content)
    [IO.File]::SetCreationTimeUtc($Path, $old)
    [IO.File]::SetLastWriteTimeUtc($Path, $old)
}

function Assert-FixtureFile([string]$Path, [bool]$Expected) {
    if ([IO.File]::Exists($Path) -ne $Expected) { throw "Expected existence $Expected for $Path" }
}

try {
    $base = $fixture.FullName
    $scripts = [IO.Directory]::CreateDirectory((Join-Path $base 'scripts'))
    $cleanup = Join-Path $scripts.FullName 'Remove-OldReleaseResults.ps1'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Remove-OldReleaseResults.ps1') -Destination $cleanup
    $parents = 'TestResults/old/gate', 'artifacts/full', 'TestResults/review', 'artifacts/final',
               'TestResults/review/gate', 'artifacts/partial', 'TestResults/notes', 'artifacts/manual'
    $runs = @()
    foreach ($parent in $parents) {
        $day = $runs.Count + 1
        $name = 'release-202501{0:00}-120000-{1}' -f $day, [guid]::NewGuid().ToString('N')
        $run = Join-Path $base $parent $name
        $runs += $run
        New-FixtureFile "$run/summary.json" $complete
        New-FixtureFile "$run/exclusive-wpf/test-output.log"
        New-FixtureFile "$run/parallel/case/ui-evidence/result.png"
        New-FixtureFile "$run/parallel/case/results.trx"
    }
    New-FixtureFile "$($runs[5])/summary.json" '{"Stage":"exclusive-wpf"}'
    New-FixtureFile "$($runs[6])/notes.txt"
    # A missing TRX still leaves a summary with both stage names.
    $partial = Join-Path $base 'TestResults/review' ('release-20250109-120000-' + [guid]::NewGuid().ToString('N'))
    New-FixtureFile "$partial/summary.json" (($complete | ConvertFrom-Json | Select-Object -First 4) | ConvertTo-Json)
    New-FixtureFile "$partial/exclusive-wpf/test-output.log"
    New-FixtureFile "$partial/parallel/test-output.log"

    $direct = foreach ($day in 1..6) {
        $path = Join-Path $base 'TestResults' ('release-202502{0:00}-120000-{1}' -f $day, [guid]::NewGuid().ToString('N'))
        New-FixtureFile "$path/summary.json" $complete
        New-FixtureFile "$path/exclusive-wpf/test-output.log"
        New-FixtureFile "$path/parallel/test-output.log"
        $path
    }
    New-FixtureFile "$($direct[4])/parallel/journal.db"
    New-FixtureFile "$($direct[5])/notes.txt"
    $first = $runs[0]
    $remove = 'case/calendar-timings.jsonl', 'testhost_1_hangdump.dmp'
    $keep = 'journal.db', 'archive.zip', 'notes.png', 'manual/keep.log', 'new.log', 'copied.log'
    foreach ($file in $remove + $keep) { New-FixtureFile "$first/parallel/$file" }
    [IO.File]::SetLastWriteTimeUtc("$first/parallel/new.log", $recent)
    [IO.File]::SetCreationTimeUtc("$first/parallel/copied.log", $recent)
    New-FixtureFile "$base/artifacts/standalone.log"
    New-FixtureFile "$base/custom/sentinel.log"
    New-Item -ItemType Junction -Path "$first/parallel/link" -Target "$base/custom" | Out-Null

    & $cleanup -TriggerDirectory "$base/custom"
    & $cleanup -TriggerDirectory "$base/artifacts/manual"
    & $cleanup -WhatIf
    foreach ($run in $runs) { Assert-FixtureFile "$run/exclusive-wpf/test-output.log" $true }

    & $cleanup -TriggerDirectory "$base/TestResults/review/gate"
    Assert-FixtureFile "$base/artifacts/standalone.log" $false
    Assert-FixtureFile "$partial/parallel/test-output.log" $true
    for ($i = 0; $i -lt $direct.Count; $i++) {
        Assert-FixtureFile "$($direct[$i])/parallel/test-output.log" ($i -ge 1)
    }
    for ($i = 0; $i -lt $runs.Count; $i++) {
        $run = $runs[$i]
        Assert-FixtureFile "$run/exclusive-wpf/test-output.log" ($i -ge 2)
        Assert-FixtureFile "$run/parallel/case/ui-evidence/result.png" ($i -ge 2)
        Assert-FixtureFile "$run/summary.json" $true
        Assert-FixtureFile "$run/parallel/case/results.trx" $true
    }
    foreach ($file in $remove) { Assert-FixtureFile "$first/parallel/$file" $false }
    foreach ($file in $keep) { Assert-FixtureFile "$first/parallel/$file" $true }
    Assert-FixtureFile "$base/custom/sentinel.log" $true
    New-FixtureFile "$first/parallel/repeat.log"
    & $cleanup -TriggerDirectory "$base/artifacts/full"
    Assert-FixtureFile "$first/parallel/repeat.log" $false
    Write-Host 'Nested Release cleanup tests passed.'
}
finally {
    $path = (Resolve-Path -LiteralPath $fixture.FullName).ProviderPath
    if ($path -eq $fixture.FullName -and $fixture.Name.StartsWith('ptj-cleanup-') -and
        $fixture.Parent.FullName -eq [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath())) {
        [IO.Directory]::Delete($path, $true)
    }
}
