[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$ConfirmPreference = 'None'
Add-Type -AssemblyName System.Drawing

$repo = Split-Path -Parent $PSScriptRoot
$sources = @(
    (Join-Path $repo 'src\DqixDesktop\Preparation\DqixPreparationCache.cs'),
    (Join-Path $repo 'src\DqixDesktop\Preparation\DqixPreparationFiles.cs'),
    (Join-Path $repo 'src\DqixDesktop\Export\DqixExportRules.cs'),
    (Join-Path $repo 'src\DqixDesktop\DqixRow.cs'),
    (Join-Path $repo 'src\DqixDesktop\DqixTextureCatalog.cs'),
    (Join-Path $repo 'src\DqixDesktop\Preparation\PreparationPaths.cs'),
    (Join-Path $repo 'src\DqixDesktop\Preparation\StageResources.cs'),
    (Join-Path $repo 'src\DqixDesktop\Preparation\LibraryText.cs'),
    (Join-Path $repo 'src\DqixDesktop\Preparation\LibraryStage.cs')
)
$shim = Join-Path $env:TEMP ('dqix-library-csvshim-' + [Guid]::NewGuid().ToString('N') + '.cs')
[IO.File]::WriteAllText($shim, @'
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
namespace Dqix.Preparation {
    public static class CandidateStage {
        public static List<string[]> ReadCsv(string path) {
            string text = File.ReadAllText(path, Encoding.UTF8);
            List<string[]> rows = new List<string[]>();
            List<string> fields = new List<string>();
            StringBuilder field = new StringBuilder();
            bool quoted = false;
            int length = text.Length;
            for (int i = 0; i < length; i++) {
                char character = text[i];
                if (quoted) {
                    if (character == '"') { if (i + 1 < length && text[i + 1] == '"') { field.Append('"'); i++; } else quoted = false; }
                    else field.Append(character);
                    continue;
                }
                if (character == '"') { quoted = true; continue; }
                if (character == ',') { fields.Add(field.ToString()); field.Length = 0; continue; }
                if (character == '\r' || character == '\n') {
                    if (character == '\r' && i + 1 < length && text[i + 1] == '\n') i++;
                    fields.Add(field.ToString()); field.Length = 0;
                    if (!(fields.Count == 1 && fields[0].Length == 0)) rows.Add(fields.ToArray());
                    fields.Clear();
                    continue;
                }
                field.Append(character);
            }
            if (field.Length > 0 || fields.Count > 0) { fields.Add(field.ToString()); if (!(fields.Count == 1 && fields[0].Length == 0)) rows.Add(fields.ToArray()); }
            return rows;
        }
    }
}
'@)
if (!('Dqix.Preparation.LibraryStage' -as [type])) {
    Add-Type -Path (@($sources) + @($shim)) -ReferencedAssemblies @('System.Drawing', 'System.Core', 'System') -ErrorAction Stop
}
Remove-Item -LiteralPath $shim -Force -ErrorAction SilentlyContinue

$checks = 0
function Assert([bool]$Ok, [string]$Message) {
    if (!$Ok) { throw "FAIL: $Message" }
    $script:checks++
}

function New-HashMap {
    $table = Get-Content -LiteralPath (Join-Path $repo 'data\dqix-preparation-stages.json') -Raw -Encoding UTF8 | ConvertFrom-Json
    $row = @($table.Stages | Where-Object { $_.Name -ceq 'library' })[0]
    if ($null -eq $row) { throw 'library stage row missing from the stage table.' }
    $names = @(@($row.Files) + @($row.Bodies) + @($row.Scripts) + @($row.Tools))
    $map = New-Object 'System.Collections.Generic.Dictionary[string,string]' ([StringComparer]::Ordinal)
    foreach ($name in $names) {
        $file = Join-Path $repo ($name -replace '/', '\')
        if (!(Test-Path -LiteralPath $file -PathType Leaf) -and $name -notmatch '[\\\\/]') {
            $dqixHit = @(Get-ChildItem -LiteralPath (Join-Path $repo 'src\DqixDesktop') -Recurse -File -Filter $name -ErrorAction SilentlyContinue | Where-Object { $_.FullName -notmatch '[\\\\/](bin|obj)[\\\\/]' } | Sort-Object FullName | Select-Object -First 1) + @(Get-ChildItem -LiteralPath (Join-Path $repo 'data') -File -Filter $name -ErrorAction SilentlyContinue)
            if ($dqixHit.Count -gt 0) { $file = $dqixHit[0].FullName }
        }
        if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Declared library dependency missing: $name" }
        $map[$name] = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
    }
    return $map
}

function Clone-HashMap($Source) {
    $copy = New-Object 'System.Collections.Generic.Dictionary[string,string]' ([StringComparer]::Ordinal)
    foreach ($pair in $Source.GetEnumerator()) { $copy[$pair.Key] = $pair.Value }
    return $copy
}

function New-Png([string]$Path, [Drawing.Color]$Color) {
    [void][IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Path))
    $bitmap = [Drawing.Bitmap]::new(2, 2)
    try {
        $bitmap.SetPixel(0, 0, $Color); $bitmap.SetPixel(1, 0, $Color)
        $bitmap.SetPixel(0, 1, $Color); $bitmap.SetPixel(1, 1, $Color)
        $bitmap.Save($Path, [Drawing.Imaging.ImageFormat]::Png)
    } finally { $bitmap.Dispose() }
}

function New-CandidateRow([string]$Id, [string]$Image, [string]$Language, [string]$Kind) {
    return [pscustomobject]@{
        ImagePath = $Image
        Source = 'synthetic-' + $Id
        SourcePath = $Image
        SourceTexture = 'synthetic-' + $Id
        Palette = 'embedded'
        Evidence = 'synthetic fixture'
        Kind = $Kind
        Category = 'UI'
        Language = $Language
        OriginalId = 'fixture:' + $Id
        Layout = 'row-major'
    }
}

function New-Fixture([string]$BuildRoot) {
    $metadata = Join-Path $BuildRoot 'TEXTURE_METADATA'
    $maps = Join-Path $BuildRoot 'TEXTURE_MAPS'
    [void][IO.Directory]::CreateDirectory($metadata)
    [void][IO.Directory]::CreateDirectory($maps)
    New-Png (Join-Path $metadata 'native-a.png') ([Drawing.Color]::Red)
    New-Png (Join-Path $metadata 'native-b.png') ([Drawing.Color]::Blue)
    New-Png (Join-Path $metadata 'native-d.png') ([Drawing.Color]::Green)
    $rows = @(
        (New-CandidateRow 'a' 'TEXTURE_METADATA\native-a.png' 'English' 'sprite-part'),
        (New-CandidateRow 'b' 'TEXTURE_METADATA\native-b.png' 'English' 'sprite-part'),
        (New-CandidateRow 'c' 'TEXTURE_METADATA\native-missing.png' 'French' 'sprite-frame'),
        (New-CandidateRow 'd' 'TEXTURE_METADATA\native-d.png' 'French' 'sprite-part')
    )
    $rows | Export-Csv -LiteralPath (Join-Path $metadata 'candidates.csv') -NoTypeInformation -Encoding UTF8
    [pscustomobject]@{ Source = 'synthetic-a'; SourcePath = 'TEXTURE_2D\files.csv'; OriginalId = 'fixture:a'; Reason = 'fixture' } |
        Export-Csv -LiteralPath (Join-Path $metadata 'review.csv') -NoTypeInformation -Encoding UTF8
    [pscustomobject]@{ Source = 'synthetic-a'; SourcePath = 'UNPACKED\data\map\a.bin' } |
        Export-Csv -LiteralPath (Join-Path $maps 'obg-sources.csv') -NoTypeInformation -Encoding UTF8
}

function Copy-Fixture([string]$FromBuild, [string]$ToBuild) {
    [void][IO.Directory]::CreateDirectory($ToBuild)
    Copy-Item -LiteralPath (Join-Path $FromBuild 'TEXTURE_METADATA') -Destination (Join-Path $ToBuild 'TEXTURE_METADATA') -Recurse
    Copy-Item -LiteralPath (Join-Path $FromBuild 'TEXTURE_MAPS') -Destination (Join-Path $ToBuild 'TEXTURE_MAPS') -Recurse
}

function Invoke-LibraryRun([string]$BuildRoot, [string]$OutRoot, $Hashes) {
    [Dqix.Preparation.DqixStageResourceSession]::UseDependencyHashes($Hashes, $repo)
    $log = New-Object 'System.Collections.Generic.List[string]'
    $logger = [Action[string]]{ param($message) $log.Add([string]$message) }
    $summary = [Dqix.Preparation.LibraryStage]::Run($BuildRoot, $OutRoot, $logger, [Threading.CancellationToken]::None)
    $line = @($log | Where-Object { $_ -match '^Library resource store: (\d+) processed, (\d+) reused$' })
    if ($line.Count -ne 1) { throw ('Missing resource store log line. Log: ' + ($log -join ' | ')) }
    $null = $line[0] -match '^Library resource store: (\d+) processed, (\d+) reused$'
    return [pscustomobject]@{ Summary = $summary; Processed = [int]$Matches[1]; Reused = [int]$Matches[2]; Log = @($log) }
}

function Get-Tree([string]$Folder) {
    $map = @{}
    foreach ($file in Get-ChildItem -LiteralPath $Folder -File -Recurse) {
        $map[$file.FullName.Substring($Folder.Length)] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash
    }
    return $map
}
function Assert-SameTree([string]$Left, [string]$Right, [string]$Message) {
    $a = Get-Tree $Left
    $b = Get-Tree $Right
    $different = @($a.Keys | Where-Object { -not $b.ContainsKey($_) -or $b[$_] -ne $a[$_] })
    Assert (($a.Count -eq $b.Count) -and ($different.Count -eq 0)) ($Message + ' (left=' + $a.Count + ' right=' + $b.Count + ' differing=' + (($different | Select-Object -First 5) -join ', ') + ')')
}

$run = Join-Path $env:TEMP ('dqix-stage-wiring-library-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
try {
    $build = Join-Path $run 'build'
    New-Fixture $build
    $baselineHashes = New-HashMap

    # 1. Fresh run processes every decodable resource.
    $out1 = Join-Path $run 'out-1'
    $r1 = Invoke-LibraryRun $build $out1 $baselineHashes
    Assert ($r1.Processed -eq 3 -and $r1.Reused -eq 0) "Fresh run wrong counts: $($r1.Processed)/$($r1.Reused)"
    Assert ($r1.Summary.LanguageExcluded -eq 1 -and $r1.Summary.InvalidImages -eq 0) 'Excluded language row was decoded or counted wrong.'
    Assert ($r1.Summary.CanonicalAssets -eq 3 -and $r1.Summary.Occurrences -eq 3) 'Fresh library counts differ.'

    # 2. No change: zero resource processing, byte-identical output.
    $out2 = Join-Path $run 'out-2'
    $r2 = Invoke-LibraryRun $build $out2 $baselineHashes
    Assert ($r2.Processed -eq 0 -and $r2.Reused -eq 3) "No-change run processed resources: $($r2.Processed)/$($r2.Reused)"
    Assert-SameTree $out1 $out2 'No-change output differs from the first run.'

    # 3. One image changed: only its row is reprocessed and output equals a clean full rebuild.
    New-Png (Join-Path $build 'TEXTURE_METADATA\native-a.png') ([Drawing.Color]::Yellow)
    $out3 = Join-Path $run 'out-3'
    $r3 = Invoke-LibraryRun $build $out3 $baselineHashes
    Assert ($r3.Processed -eq 1 -and $r3.Reused -eq 2) "One image change processed wrong set: $($r3.Processed)/$($r3.Reused)"
    $cleanBuild = Join-Path $run 'clean-one-image'
    Copy-Fixture $build $cleanBuild
    $cleanOut = Join-Path $run 'clean-one-image-out'
    $clean = Invoke-LibraryRun $cleanBuild $cleanOut $baselineHashes
    Assert ($clean.Processed -eq 3 -and $clean.Reused -eq 0) 'Clean full rebuild did not process every resource.'
    Assert-SameTree $out3 $cleanOut 'One-image incremental output differs from clean full rebuild.'

    # 4. New candidate row: only the new row is processed and output equals a clean full rebuild.
    New-Png (Join-Path $build 'TEXTURE_METADATA\native-e.png') ([Drawing.Color]::Purple)
    $rows = @(Import-Csv -LiteralPath (Join-Path $build 'TEXTURE_METADATA\candidates.csv'))
    $rows += New-CandidateRow 'e' 'TEXTURE_METADATA\native-e.png' 'English' 'sprite-part'
    $rows | Export-Csv -LiteralPath (Join-Path $build 'TEXTURE_METADATA\candidates.csv') -NoTypeInformation -Encoding UTF8
    $out4 = Join-Path $run 'out-4'
    $r4 = Invoke-LibraryRun $build $out4 $baselineHashes
    Assert ($r4.Processed -eq 1 -and $r4.Reused -eq 3) "New row processed wrong set: $($r4.Processed)/$($r4.Reused)"
    $cleanBuild2 = Join-Path $run 'clean-new-row'
    Copy-Fixture $build $cleanBuild2
    $cleanOut2 = Join-Path $run 'clean-new-row-out'
    $null = Invoke-LibraryRun $cleanBuild2 $cleanOut2 $baselineHashes
    Assert-SameTree $out4 $cleanOut2 'New-row incremental output differs from clean full rebuild.'

    # 5. GUI-only/viewer-only change: a file outside the stage table does not change versions; same map gives zero processing.
    $out5 = Join-Path $run 'out-5'
    $r5 = Invoke-LibraryRun $build $out5 (Clone-HashMap $baselineHashes)
    Assert ($r5.Processed -eq 0 -and $r5.Reused -eq 4) "Unchanged declared dependencies processed resources: $($r5.Processed)/$($r5.Reused)"
    Assert-SameTree $out4 $out5 'Viewer-only incremental output differs.'

    # 6. Decoder change: a declared decoder hash change reprocesses every resource.
    $decoderChanged = Clone-HashMap $baselineHashes
    $decoderChanged['DqixTextureCatalog.cs'] = ('0' * 64)
    $out6 = Join-Path $run 'out-6'
    $r6 = Invoke-LibraryRun $build $out6 $decoderChanged
    Assert ($r6.Processed -eq 4 -and $r6.Reused -eq 0) "Decoder change processed wrong set: $($r6.Processed)/$($r6.Reused)"
    Assert-SameTree $out4 $out6 'Decoder-change output differs.'
    # Processing version change is independent of the decoder hash and also reprocesses all.
    $processorChanged = Clone-HashMap $baselineHashes
    $processorChanged['src/DqixDesktop/Preparation/LibraryStage.cs'] = ('1' * 64)
    $out6b = Join-Path $run 'out-6b'
    $r6b = Invoke-LibraryRun $build $out6b $processorChanged
    Assert ($r6b.Processed -eq 4 -and $r6b.Reused -eq 0) "Processor change processed wrong set: $($r6b.Processed)/$($r6b.Reused)"
    Assert-SameTree $out4 $out6b 'Processor-change output differs.'

    # 7. Damaged store manifest: every resource is processed as a full rebuild and output is identical.
    $manifestPath = Join-Path $build '.prepared-resources\library\resource-manifest.json'
    Assert (Test-Path -LiteralPath $manifestPath -PathType Leaf) 'Resource manifest was not written under the build.'
    [IO.File]::WriteAllText($manifestPath, '{broken manifest')
    $out7 = Join-Path $run 'out-7'
    $r7 = Invoke-LibraryRun $build $out7 $baselineHashes
    Assert ($r7.Processed -eq 4 -and $r7.Reused -eq 0) "Damaged manifest did not fall back to full processing: $($r7.Processed)/$($r7.Reused)"
    Assert-SameTree $out4 $out7 'Damaged-manifest run output differs from clean full rebuild.'
    $store = New-Object DqixResourceStore -ArgumentList (Join-Path $build '.prepared-resources\library')
    $problem = ''
    $index = $store.LoadIndex([ref]$problem)
    Assert ($null -ne $index -and $problem -ceq '') 'Damaged manifest run did not rebuild a valid store index.'

    # 8. Removed resource: no processing, cached record and artifact object are removed from the manifest.
    $rows = @(Import-Csv -LiteralPath (Join-Path $build 'TEXTURE_METADATA\candidates.csv') | Where-Object { $_.OriginalId -cne 'fixture:e' })
    $rows | Export-Csv -LiteralPath (Join-Path $build 'TEXTURE_METADATA\candidates.csv') -NoTypeInformation -Encoding UTF8
    $out8 = Join-Path $run 'out-8'
    $r8 = Invoke-LibraryRun $build $out8 $baselineHashes
    Assert ($r8.Processed -eq 0 -and $r8.Reused -eq 3) "Removed row processed resources: $($r8.Processed)/$($r8.Reused)"
    $records = $store.LoadRecords([ref]$problem)
    Assert ($problem -ceq '' -and $records.Count -eq 3) 'Removed resource record was not dropped from the manifest.'

    # 5b. Decoder changes outside the library stage declaration do not move library versions.
    $unrelatedDecoder = Clone-HashMap $baselineHashes
    $unrelatedDecoder['DqixGraphics.cs'] = ('2' * 64)
    $unrelatedDecoder['DqixArchiveExtraction.cs'] = ('3' * 64)
    $out5b = Join-Path $run 'out-5b'
    $r5b = Invoke-LibraryRun $build $out5b $unrelatedDecoder
    Assert ($r5b.Processed -eq 0 -and $r5b.Reused -eq 3) "Unrelated decoder hash changed library resource processing: $($r5b.Processed)/$($r5b.Reused)"
    Assert-SameTree $out8 $out5b 'Unrelated-decoder incremental output differs.'

    # 9. Shared image used by two candidate rows: both rows have one content hash and two identities.
    $sharedBuild = Join-Path $run 'shared'
    New-Fixture $sharedBuild
    New-Png (Join-Path $sharedBuild 'TEXTURE_METADATA\native-shared.png') ([Drawing.Color]::Aqua)
    $sharedRowsPath = Join-Path $sharedBuild 'TEXTURE_METADATA\candidates.csv'
    $sharedRows = @(Import-Csv -LiteralPath $sharedRowsPath)
    $sharedRows += New-CandidateRow 's1' 'TEXTURE_METADATA\native-shared.png' 'English' 'sprite-part'
    $sharedRows += New-CandidateRow 's2' 'TEXTURE_METADATA\native-shared.png' 'French' 'sprite-part'
    $sharedRows | Export-Csv -LiteralPath $sharedRowsPath -NoTypeInformation -Encoding UTF8
    $sharedOut1 = Join-Path $run 'shared-out-1'
    $shared1 = Invoke-LibraryRun $sharedBuild $sharedOut1 $baselineHashes
    Assert ($shared1.Processed -eq 5 -and $shared1.Reused -eq 0) "Shared-image fresh run processed wrong counts: $($shared1.Processed)/$($shared1.Reused)"
    $sharedHash = (Get-FileHash -LiteralPath (Join-Path $sharedBuild 'TEXTURE_METADATA\native-shared.png') -Algorithm SHA256).Hash.ToLowerInvariant()
    $sharedStore = New-Object DqixResourceStore -ArgumentList (Join-Path $sharedBuild '.prepared-resources\library')
    $sharedProblem = ''
    $sharedIndex = $sharedStore.LoadIndex([ref]$sharedProblem)
    Assert ($null -ne $sharedIndex -and $sharedProblem -ceq '') 'Shared-image store index did not load.'
    Assert (@($sharedIndex.Content.$sharedHash).Count -eq 2) 'Shared image content hash does not map to both row identities.'
    New-Png (Join-Path $sharedBuild 'TEXTURE_METADATA\native-shared.png') ([Drawing.Color]::Orange)
    $sharedOut2 = Join-Path $run 'shared-out-2'
    $shared2 = Invoke-LibraryRun $sharedBuild $sharedOut2 $baselineHashes
    Assert ($shared2.Processed -eq 2 -and $shared2.Reused -eq 3) "Shared-image change processed wrong counts: $($shared2.Processed)/$($shared2.Reused)"
    $sharedClean = Join-Path $run 'shared-clean'
    Copy-Fixture $sharedBuild $sharedClean
    $sharedCleanOut = Join-Path $run 'shared-clean-out'
    $null = Invoke-LibraryRun $sharedClean $sharedCleanOut $baselineHashes
    Assert-SameTree $sharedOut2 $sharedCleanOut 'Shared-image incremental output differs from clean full rebuild.'

    # 10. Metadata-only row change: decodes reused, fresh metadata, byte-identical to clean full.
    $metaRows = @(Import-Csv -LiteralPath $sharedRowsPath)
    $metaEdited = @($metaRows | Where-Object { $_.OriginalId -ceq 'fixture:a' })[0]
    $metaEdited.SourceTexture = 'renamed-source'
    $metaRows | Export-Csv -LiteralPath $sharedRowsPath -NoTypeInformation -Encoding UTF8
    $metaOut = Join-Path $run 'shared-meta-out'
    $metaRun = Invoke-LibraryRun $sharedBuild $metaOut $baselineHashes
    Assert ($metaRun.Processed -eq 0 -and $metaRun.Reused -eq 5) "Metadata-only change processed resources: $($metaRun.Processed)/$($metaRun.Reused)"
    $metaClean = Join-Path $run 'shared-meta-clean'
    Copy-Fixture $sharedBuild $metaClean
    $metaCleanOut = Join-Path $run 'shared-meta-clean-out'
    $null = Invoke-LibraryRun $metaClean $metaCleanOut $baselineHashes
    Assert-SameTree $metaOut $metaCleanOut 'Metadata-only incremental output differs from clean full rebuild (stale metadata).'

    # 11. Metadata changes a row's language/kind so it is excluded: no decoding, stale record removed.
    $excludeRows = @(Import-Csv -LiteralPath $sharedRowsPath)
    $excludedRow = @($excludeRows | Where-Object { $_.OriginalId -ceq 'fixture:a' })[0]
    $excludedRow.Language = 'French'
    $excludedRow.Kind = 'sprite-frame'
    $excludeRows | Export-Csv -LiteralPath $sharedRowsPath -NoTypeInformation -Encoding UTF8
    $excludeOut = Join-Path $run 'shared-exclude-out'
    $excludeRun = Invoke-LibraryRun $sharedBuild $excludeOut $baselineHashes
    Assert ($excludeRun.Processed -eq 0 -and $excludeRun.Reused -eq 4) "Metadata exclusion processed resources: $($excludeRun.Processed)/$($excludeRun.Reused)"
    $excludeRecords = $sharedStore.LoadRecords([ref]$sharedProblem)
    Assert ($sharedProblem -ceq '' -and $excludeRecords.Count -eq 4) 'Metadata exclusion left a stale resource record.'
    $excludeClean = Join-Path $run 'shared-exclude-clean'
    Copy-Fixture $sharedBuild $excludeClean
    $excludeCleanOut = Join-Path $run 'shared-exclude-clean-out'
    $null = Invoke-LibraryRun $excludeClean $excludeCleanOut $baselineHashes
    Assert-SameTree $excludeOut $excludeCleanOut 'Metadata-exclusion incremental output differs from clean full rebuild.'

    Write-Output "PASS: $checks library stage resource wiring checks."
} finally {
    if (Test-Path -LiteralPath $run) { Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue }
}
