# Manage Release runs and generated diagnostics in this checkout.
[CmdletBinding(SupportsShouldProcess)]
param()

$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot -Parent
$link = [IO.FileAttributes]::ReparsePoint

function Remove-OldReleaseRuns {
    [CmdletBinding(SupportsShouldProcess)]
    param([string]$Root)

    $completed = foreach ($run in Get-ChildItem -LiteralPath $root -Directory -Filter 'release-*') {
        if ($run.Name -cnotmatch '^release-[0-9]{8}-[0-9]{6}-[a-f0-9]{32}$' -or
            $run.Parent.FullName -ne $root -or ($run.Attributes -band $link)) { continue }

        # The runner writes a partial summary after the first stage.
        $summary = Join-Path $run.FullName 'summary.json'
        if (!(Test-Path -LiteralPath $summary -PathType Leaf)) { continue }
        try {
            $file = Get-Item -LiteralPath $summary -Force
            if ($file.Attributes -band $link) { continue }
            $rows = Get-Content -LiteralPath $summary -Raw | ConvertFrom-Json
            if ($rows.Stage -contains 'exclusive-wpf' -and $rows.Stage -contains 'parallel') {
                $run
            }
        }
        catch { Write-Warning "Skipping unreadable summary $summary" }
    }

    # The directory name starts with the UTC start time. Preserve runs with extra
    # top-level material, links, or files outside the test output formats.
    foreach ($run in $completed | Sort-Object Name -Descending | Select-Object -Skip 3) {
        try {
            $path = (Resolve-Path -LiteralPath $run.FullName).ProviderPath
            if ($path -ne $run.FullName -or [IO.Path]::GetDirectoryName($path) -ne $root) { continue }
            $items = @(Get-ChildItem -LiteralPath $path -Force)
            if ($items.Count -ne 3 -or ($items | Where-Object { $_.Attributes -band $link })) { continue }
            $stages = @($items | Where-Object { $_.PSIsContainer -and $_.Name -in 'exclusive-wpf', 'parallel' })
            if ($stages.Count -ne 2) { continue }

            $unexpected = Get-ChildItem -LiteralPath $path -Force -Recurse | Where-Object {
                ($_.Attributes -band $link) -or
                (!$_.PSIsContainer -and $_.Extension -notin '.log', '.trx', '.dmp', '.png', '.jsonl', '.json', '.xml', '.txt' -and
                    $_.Name -ne 'not-a-directory')
            } | Select-Object -First 1
            if ($unexpected) { continue }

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

function Test-GeneratedOutput([IO.FileInfo]$File, [string]$Root, [bool]$Artifacts) {
    $relative = [IO.Path]::GetRelativePath($Root, $File.FullName).Replace('\', '/')
    if ($relative.StartsWith('../') -or [IO.Path]::IsPathRooted($relative)) { return $false }
    if ($File.Extension -in '.log', '.trx') { return $true }

    if ($Artifacts) {
        # Only known timing streams and WPF render names. Keep archives and arbitrary PNGs.
        if ($File.Name -in 'process-samples.jsonl', 'calendar-timings.jsonl',
                'synthetic-fixture-timings.jsonl', 'playbook-save-diagnostics.jsonl') { return $true }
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

$cutoff = [DateTime]::UtcNow.AddDays(-7)
$buildTypes = '.dll', '.so', '.dylib', '.pdb', '.exe', '.a', '.cache', '.up2date'
$protected = '^(release-.*|\.git|backups?|screenshots?|\.ptj-restore|PersonalTradingJournal|isolated|profile|native-profile|publish|assets|imports?|exports?|settings|secrets|attachments|tools|manual)$'
$artifactProtected = '^(pre-m[0-9]+.*|.*-tools|runtime|\.store|outputs|isolated.*|live-data.*|live-isolated|publish[-.].*|backups?[-.].*)$'

foreach ($folder in 'TestResults', 'artifacts') {
    $root = Join-Path $repository $folder
    if (!(Test-Path -LiteralPath $root -PathType Container)) { continue }
    $start = Get-Item -LiteralPath $root -Force
    if ($start.Attributes -band $link) { continue }
    $artifacts = $folder -eq 'artifacts'
    if (!$artifacts) { Remove-OldReleaseRuns -Root $root }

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
                if ($item.Name -match $protected -or ($artifacts -and $item.Name -match $artifactProtected)) { continue }
                $pending.Push($item)
                continue
            }

            # Newly extracted binaries can have old modification times.
            if ($item.LastWriteTimeUtc -ge $cutoff -or $item.CreationTimeUtc -ge $cutoff) { continue }
            try {
                if (!(Test-GeneratedOutput $item $root $artifacts)) { continue }
                if ($PSCmdlet.ShouldProcess($item.FullName, 'Remove generated output older than seven days')) {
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
