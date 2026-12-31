# Manage Release runs and generated diagnostics in this checkout.
[CmdletBinding(SupportsShouldProcess)]
param([string]$TriggerDirectory)

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$link = [IO.FileAttributes]::ReparsePoint

$runPattern = '^release-[0-9]{8}-[0-9]{6}-[a-f0-9]{32}$'

function Test-CompletedRun([IO.DirectoryInfo]$Run) {
    # Test-Release also writes a summary when a project failed to produce a TRX.
    # Preserve that evidence. Failed tests in a complete set still count.
    try {
        $summary = [IO.FileInfo]::new((Join-Path $Run.FullName 'summary.json'))
        if (!$summary.Exists -or ($summary.Attributes -band $link)) { return $false }
        $rows = [IO.File]::ReadAllText($summary.FullName) | ConvertFrom-Json
        $exclusive = @($rows | Where-Object Stage -eq 'exclusive-wpf')
        $parallel = @($rows | Where-Object Stage -eq 'parallel')
        if ($rows.Count -ne 5 -or $exclusive.Count -ne 1 -or
            $exclusive[0].Project -ne 'personaltradingjournal.desktop.tests' -or
            $parallel.Count -ne 4) { return $false }
        foreach ($project in 'domain', 'application', 'infrastructure', 'desktop') {
            if ($parallel.Project -notcontains "personaltradingjournal.$project.tests") { return $false }
        }
        return $true
    }
    catch {
        Write-Warning "Skipping unreadable summary in $($Run.FullName)"
        return $false
    }
}

function Remove-OldReleaseRuns {
    [CmdletBinding(SupportsShouldProcess)]
    param([string]$Root)

    $completed = foreach ($run in Get-ChildItem -LiteralPath $root -Directory -Filter 'release-*') {
        if ($run.Name -cmatch $runPattern -and $run.Parent.FullName -eq $root -and
            !($run.Attributes -band $link) -and (Test-CompletedRun $run)) { $run }
    }

    # The directory name starts with the UTC start time. Preserve runs with extra
    # top-level material, links, or files outside the test output formats.
    $kept = 0
    foreach ($run in $completed | Sort-Object { $_.Name.Substring(8, 15) }, CreationTimeUtc, Name -Descending) {
        try {
            $path = (Resolve-Path -LiteralPath $run.FullName).ProviderPath
            if ($path -ne $run.FullName -or [IO.Path]::GetDirectoryName($path) -ne $root) { continue }
            $items = @(Get-ChildItem -LiteralPath $path -Force)
            if ($items.Count -ne 3 -or ($items | Where-Object { $_.Attributes -band $link })) { continue }
            $stages = @($items | Where-Object { $_.PSIsContainer -and $_.Name -in 'exclusive-wpf', 'parallel' })
            if ($stages.Count -ne 2) { continue }

            $unexpected = Get-ChildItem -LiteralPath $path -Force -Recurse | Where-Object {
                ($_.Attributes -band $link) -or
                ($_.PSIsContainer -and $_.Name -match $protected) -or
                (!$_.PSIsContainer -and $_.Extension -notin '.log', '.trx', '.dmp', '.png', '.jsonl', '.json', '.xml', '.txt' -and
                    $_.Name -ne 'not-a-directory')
            } | Select-Object -First 1
            if ($unexpected) { continue }
            if ($kept -lt 3) {
                $kept++
                continue
            }

            if ($PSCmdlet.ShouldProcess($path, 'Remove old Release test results')) {
                Remove-Item -LiteralPath $path -Recurse -Force
            }
        }
        catch { Write-Warning "Could not clean $($run.FullName): $_" }
    }
}

# Standalone test sessions may mix generated evidence with handwritten probes
# and journal snapshots. Only expire specific files, never the whole session.
function Test-CiTestArchive([IO.FileInfo]$File) {
    if ($File.Name -notmatch '^ci[0-9]+\.zip$') { return $false }
    $archive = [IO.Compression.ZipFile]::OpenRead($File.FullName)
    try {
        $hasReport = $false
        foreach ($entry in $archive.Entries) {
            if (!$entry.Name -or $entry.Name -eq 'not-a-directory') { continue }
            $extension = [IO.Path]::GetExtension($entry.Name)
            if ($extension -eq '.trx') { $hasReport = $true }
            if ($extension -notin '.trx', '.log', '.dmp', '.png', '.jsonl', '.json', '.xml', '.txt') {
                return $false
            }
        }
        return $hasReport
    }
    finally { $archive.Dispose() }
}

function Test-GeneratedOutput([IO.FileInfo]$File, [string]$Root, [bool]$Artifacts, [bool]$NestedRun) {
    $relative = [IO.Path]::GetRelativePath($Root, $File.FullName).Replace('\', '/')
    if ($relative.StartsWith('../') -or [IO.Path]::IsPathRooted($relative)) { return $false }
    if ($NestedRun) {
        # Keep every report and summary, even for failed runs.
        if ($File.Extension -eq '.log' -or $File.Name -like 'testhost_*.dmp') { return $true }
        if ($File.Extension -eq '.png') {
            return $File.Directory.Name -match '(^|-)(renders|evidence)(-final|-before|-after)?$'
        }
        return $File.Name -in $timingFiles
    }
    if ($File.Extension -in '.log', '.trx') { return $true }

    if ($Artifacts) {
        # Only known timing streams and WPF render names. Keep archives and arbitrary PNGs.
        if ($File.Name -in $timingFiles) { return $true }
        if ($File.Extension -eq '.png') {
            return $File.Name -match '(^|-)(Dark|Light)-[0-9]+-(96|144|192|240)(-.*)?\.png$'
        }
    }
    else {
        if ($File.Extension -eq '.dmp') { return $true }
        if ($File.Extension -eq '.png') {
            return $File.Directory.Name -match '(^|-)(renders|evidence)(-final|-before|-after)?$'
        }
        if ($File.Extension -eq '.zip') { return Test-CiTestArchive $File }
    }

    # Restrict binary cleanup to a project's Debug or Release output tree.
    if (($File.Extension -in $buildTypes -or $File.Name -match '\.(deps|runtimeconfig)\.json$') -and
            $relative -match '^(.+?)/(bin|obj)/(Debug|Release)/') {
        $project = Join-Path $Root $Matches[1]
        return [bool](Get-ChildItem -LiteralPath $project -File -Filter '*.csproj' | Select-Object -First 1)
    }
    return $false
}

$timingFiles = 'process-samples.jsonl', 'calendar-timings.jsonl', 'synthetic-fixture-timings.jsonl', 'playbook-save-diagnostics.jsonl'
$retentionDays = 3
$cutoff = [DateTime]::UtcNow.AddDays(-$retentionDays)
$buildTypes = '.dll', '.so', '.dylib', '.pdb', '.exe', '.a', '.cache', '.up2date'
$protected = '^(release-.*|\.git|backups?|screenshots?|\.ptj-restore|PersonalTradingJournal|isolated|profile|native-profile|publish|assets|imports?|exports?|settings|secrets|attachments|tools|manual)$'
$artifactProtected = '^(pre-m[0-9]+.*|.*-tools|runtime|\.store|outputs|isolated.*|live-data.*|live-isolated|publish[-.].*|backups?[-.].*)$'

function Test-ManagedTrigger([string]$Path) {
    $relative = [IO.Path]::GetRelativePath($repository, [IO.Path]::GetFullPath($Path, $repository))
    $parts = $relative -split '[/\\]'
    if ($parts[0] -notin 'TestResults', 'artifacts') { return $false }

    $current = $repository
    foreach ($part in $parts) {
        if (!$part) { continue }
        if ($part -match $protected -or ($parts[0] -eq 'artifacts' -and $part -match $artifactProtected)) { return $false }
        $current = Join-Path $current $part
        if ((Get-Item -LiteralPath $current -Force).Attributes -band $link) { return $false }
    }
    return $true
}

# Check eligibility before ranking. A partial or manually annotated run must
# never displace one of the three most recent complete runs.
function Get-NestedRun([IO.DirectoryInfo]$Run) {
    if (!(Test-CompletedRun $Run)) { return }
    try { $entries = $Run.GetFileSystemInfos() }
    catch { Write-Warning "Skipping $($Run.FullName): $_"; return }
    if ($entries.Count -ne 3 -or ($entries | Where-Object { $_.Attributes -band $link })) { return }
    $stages = @($entries | Where-Object { $_ -is [IO.DirectoryInfo] -and $_.Name -in 'exclusive-wpf', 'parallel' })
    if ($stages.Count -eq 2) {
        [pscustomobject]@{
            Timestamp = $Run.Name.Substring(8, 15)
            Created = $Run.CreationTimeUtc
            Name = $Run.Name
            Stages = $stages
        }
    }
}

function Remove-ExpiredOutput {
    [CmdletBinding(SupportsShouldProcess)]
    param([IO.DirectoryInfo]$Start, [bool]$Artifacts, [switch]$NestedRun)

    $root = $Start.FullName
    $pending = [Collections.Generic.Stack[IO.DirectoryInfo]]::new()
    $pending.Push($start)
    while ($pending.Count) {
        $directory = $pending.Pop()
        $directory.Refresh()
        if (!$directory.Exists -or ($directory.Attributes -band $link)) { continue }
        try { $items = $directory.GetFileSystemInfos() }
        catch { Write-Warning "Skipping $($directory.FullName): $_"; continue }
        foreach ($item in $items) {
            if ($item.Attributes -band $link) { continue }
            if ($item -is [IO.DirectoryInfo]) {
                # Discover nested runs without entering them during standalone cleanup.
                if (!$NestedRun -and $item.Name -cmatch $runPattern -and
                    ($Artifacts -or $directory.FullName -ne $root)) {
                    $candidate = Get-NestedRun $item
                    if ($candidate) { $nested.Add($candidate) }
                }
                if ($item.Name -match $protected -or ($artifacts -and $item.Name -match $artifactProtected)) { continue }
                $pending.Push($item)
                continue
            }

            # Newly extracted binaries can have old modification times.
            if ($item.LastWriteTimeUtc -ge $cutoff -or $item.CreationTimeUtc -ge $cutoff) { continue }
            try {
                if (!(Test-GeneratedOutput $item $root $artifacts $NestedRun.IsPresent)) { continue }
                if ($PSCmdlet.ShouldProcess($item.FullName, "Remove generated output older than $retentionDays days")) {
                    $item.Refresh()
                    if ($item.Exists -and !($item.Attributes -band $link) -and
                        $item.LastWriteTimeUtc -lt $cutoff -and $item.CreationTimeUtc -lt $cutoff) {
                        $item.Delete()
                    }
                }
            }
            catch { Write-Warning "Could not clean $($item.FullName): $_" }
        }
    }
}

if ($TriggerDirectory -and !(Test-ManagedTrigger $TriggerDirectory)) { return }

$nested = [Collections.Generic.List[object]]::new()
foreach ($folder in 'TestResults', 'artifacts') {
    $root = Join-Path $repository $folder
    if (!(Test-Path -LiteralPath $root -PathType Container)) { continue }
    $start = Get-Item -LiteralPath $root -Force
    if ($start.Attributes -band $link) { continue }
    if ($folder -eq 'TestResults') { Remove-OldReleaseRuns -Root $root }
    Remove-ExpiredOutput -Start $start -Artifacts ($folder -eq 'artifacts')
}

# A new results path is common for each investigation. Rank all nested runs
# together by UTC start time so single-run folders also age out.
foreach ($run in $nested | Sort-Object Timestamp, Created, Name -Descending | Select-Object -Skip 3) {
    foreach ($stage in $run.Stages) {
        $parent = $stage.Parent
        if (!$parent.Exists -or ($parent.Attributes -band $link)) { continue }
        Remove-ExpiredOutput -Start $stage -Artifacts $true -NestedRun
    }
}
