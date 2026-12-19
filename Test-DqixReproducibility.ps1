[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
$ConfirmPreference='None'
& "$PSScriptRoot\Initialize-DqixSymbolsHelpers.ps1"
$token=[Threading.CancellationToken]::None
$checks=0
function Assert([string]$Name,[bool]$Passed){if(!$Passed){throw "FAIL: $Name"};$script:checks++;Write-Host "PASS: $Name"}
$run=Join-Path $env:TEMP ('dqix-reproducibility-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
function Set-U16([byte[]]$b,[int]$o,[int]$v){$b[$o]=$v -band 255;$b[$o+1]=($v -shr 8) -band 255}
function Set-U32([byte[]]$b,[int]$o,[long]$v){for($i=0;$i -lt 4;$i++){$b[$o+$i]=[byte](($v -shr (8*$i)) -band 255)}}
function Set-Ascii([byte[]]$b,[int]$o,[string]$s){[Text.Encoding]::ASCII.GetBytes($s).CopyTo($b,$o)}
function New-NamedNarc([string]$name,[byte[]]$payload){
    $names=[Collections.Generic.List[byte]]::new()
    $names.Add([byte]$name.Length)
    foreach($c in $name.ToCharArray()){$names.Add([byte][char]$c)}
    $names.Add(0)
    while(($names.Count % 4) -ne 0){$names.Add(0)}
    $btaf=20;$btnf=16+$names.Count;$total=16+$btaf+$btnf+8+$payload.Length
    $b=New-Object byte[] $total
    Set-Ascii $b 0 'NARC';Set-U16 $b 4 0xFFFE;Set-U16 $b 6 0x100;Set-U32 $b 8 $total;Set-U16 $b 12 16;Set-U16 $b 14 3
    Set-Ascii $b 16 'BTAF';Set-U32 $b 20 $btaf;Set-U16 $b 24 1;Set-U32 $b 28 0;Set-U32 $b 32 $payload.Length
    $table=36
    Set-Ascii $b $table 'BTNF';Set-U32 $b ($table+4) $btnf;Set-U32 $b ($table+8) 8;Set-U16 $b ($table+12) 0;Set-U16 $b ($table+14) 1
    [Array]::Copy($names.ToArray(),0,$b,($table+16),$names.Count)
    $stream=$table+$btnf
    Set-Ascii $b $stream 'GMIF';Set-U32 $b ($stream+4) (8+$payload.Length)
    [Array]::Copy($payload,0,$b,($stream+8),$payload.Length)
    return ,$b
}
$archive=New-NamedNarc 'note.txt' ([Text.Encoding]::ASCII.GetBytes('synthetic-map-payload-v1'))
function New-Workspace([string]$Root){
    $map=Join-Path $Root 'UNPACKED\data\data\map'
    [void][IO.Directory]::CreateDirectory($map)
    foreach($area in @('F02','S03')){
        [IO.File]::WriteAllBytes((Join-Path $map ($area+'.amdj')),$archive)
        [IO.File]::WriteAllBytes((Join-Path $map ($area+'.ambl')),$archive)
    }
    # Distinct modification times make the old wall-clock/mtime stamp differ.
    $stamp=[DateTime]::UtcNow.AddHours(-2)
    foreach($file in Get-ChildItem -LiteralPath $map -File){$file.LastWriteTimeUtc=$stamp;$stamp=$stamp.AddMinutes(1)}
}
function Manifest-FileMap([string]$Dir){
    $map=@{}
    foreach($file in Get-ChildItem -LiteralPath $Dir -Recurse -File){
        $rel=$file.FullName.Substring($Dir.Length).TrimStart('\')
        $map[$rel]=@((Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash,$file.Length,$file.LastWriteTimeUtc.Ticks)
    }
    return $map
}
$short=Join-Path $run 'ws-a'
$long=Join-Path $run 'workspace-fresh-build-with-a-longer-folder-name'
New-Workspace $short
New-Workspace $long
$logA=[Collections.Generic.List[string]]::new()
$logAction=[Action[string]]{param($m) $logA.Add($m)}
$first=[DqixAreaModelManifestBuilder]::Ensure($short,$null,$logAction,$token)
$outA=$first.OutputDirectory
$filesA=@(Get-ChildItem -LiteralPath $outA -Recurse -File)
Assert 'Builder writes the complete manifest at the workspace path' ($first.Built -and !$first.Reused -and $first.Areas -eq 2 -and $first.Supported -eq 0 -and $first.Blocked -eq 2 -and $outA -ieq (Join-Path $short 'AREA_MODEL_MANIFEST') -and $filesA.Count -eq 5 -and (Test-Path -LiteralPath (Join-Path $outA 'areas\F02.json')) -and (Test-Path -LiteralPath (Join-Path $outA 'areas\S03.json')) -and !(Test-Path -LiteralPath (Join-Path $outA 'INCOMPLETE.txt')))
$manifestA=Get-Content -LiteralPath (Join-Path $outA 'dqix-area-model-manifest.json') -Raw|ConvertFrom-Json
$summaryA=Get-Content -LiteralPath (Join-Path $outA 'dqix-area-model-manifest-summary.json') -Raw|ConvertFrom-Json
$sourceA=Get-Content -LiteralPath (Join-Path $outA 'dqix-area-model-manifest-source.json') -Raw|ConvertFrom-Json
$sliceA=Get-Content -LiteralPath (Join-Path $outA 'areas\F02.json') -Raw|ConvertFrom-Json
$allTextA=((Get-ChildItem -LiteralPath $outA -Recurse -File)|ForEach-Object {[IO.File]::ReadAllText($_.FullName)}) -join "`n"
Assert 'Manifest stores workspace-relative map paths and no wall-clock stamp' ($manifestA.Sources.MapRoot -ceq 'UNPACKED/data/data/map' -and $summaryA.Sources.MapRoot -ceq 'UNPACKED/data/data/map' -and $sourceA.MapRoot -ceq 'UNPACKED/data/data/map' -and $sliceA.Area.AmdjPath -ceq 'UNPACKED/data/data/map/F02.amdj' -and $sliceA.Area.AmblPath -ceq 'UNPACKED/data/data/map/F02.ambl' -and $sourceA.PSObject.Properties['BuiltAtUtc'] -eq $null -and $allTextA -notmatch [regex]::Escape($short) -and $allTextA -notmatch '"BuiltAtUtc"')
$viewA=[DqixAreaAssociationReader]::Area($short,$outA,'F02',$token)
Assert 'Reader verifies a relative-path slice and its receipt' ($viewA['Area']['Area'] -ceq 'F02' -and $viewA['Area']['AmdjPath'] -ceq 'UNPACKED/data/data/map/F02.amdj' -and $sourceA.Areas -eq 2)
$beforeA=Manifest-FileMap $outA
$relocated=Join-Path $run 'ws-a-after-relocation-to-a-much-longer-folder-path'
Move-Item -LiteralPath $short -Destination $relocated
$movedOut=Join-Path $relocated 'AREA_MODEL_MANIFEST'
Start-Sleep -Milliseconds 80
$reuseLog=[Collections.Generic.List[string]]::new()
$reuse=[DqixAreaModelManifestBuilder]::Ensure($relocated,$null,[Action[string]]{param($m) $reuseLog.Add($m)},$token)
$afterA=Manifest-FileMap $movedOut
$same=$true
if($beforeA.Count -ne $afterA.Count){$same=$false}else{foreach($key in $beforeA.Keys){if(-not $afterA.ContainsKey($key)){$same=$false;break};if($beforeA[$key][0] -cne $afterA[$key][0] -or $beforeA[$key][1] -ne $afterA[$key][1] -or $beforeA[$key][2] -ne $afterA[$key][2]){$same=$false;break}}}
Assert 'Relocated workspace reuses the manifest without rewriting bytes or mtimes' ($reuse.Reused -and !$reuse.Built -and $reuse.Areas -eq 2 -and $reuse.Supported -eq 0 -and $reuse.Blocked -eq 2 -and $same)
$viewMoved=[DqixAreaAssociationReader]::Area($relocated,$movedOut,'F02',$token)
Assert 'Reader accepts the reused manifest after relocation' ($viewMoved['Area']['Area'] -ceq 'F02' -and $viewMoved['Area']['AmdjPath'] -ceq 'UNPACKED/data/data/map/F02.amdj')
$freshBLog=[Collections.Generic.List[string]]::new()
$freshB=[DqixAreaModelManifestBuilder]::Ensure($long,$null,[Action[string]]{param($m) $freshBLog.Add($m)},$token)
$outB=$freshB.OutputDirectory
$freshA=Manifest-FileMap $movedOut
$freshBMap=Manifest-FileMap $outB
$equalFresh=$true
if($freshA.Count -ne $freshBMap.Count -or $freshA.Count -ne 5){$equalFresh=$false}else{foreach($key in $freshA.Keys){if(-not $freshBMap.ContainsKey($key)){$equalFresh=$false;break};if($freshA[$key][0] -cne $freshBMap[$key][0] -or $freshA[$key][1] -ne $freshBMap[$key][1]){$equalFresh=$false;break}}}
$sourceB=Get-Content -LiteralPath (Join-Path $outB 'dqix-area-model-manifest-source.json') -Raw|ConvertFrom-Json
Assert 'Fresh preparations at different path lengths produce byte-identical manifests' ($freshB.Built -and $freshB.Areas -eq 2 -and $equalFresh -and $sourceA.Stamp -ceq $sourceB.Stamp)
$legacy=Join-Path $run 'legacy-absolute-manifest'
Copy-Item -LiteralPath $outB -Destination $legacy -Recurse
$legacyMap=Join-Path $long 'UNPACKED\data\data\map'
$legacySlicePath=Join-Path $legacy 'areas\F02.json'
$legacySlice=Get-Content -LiteralPath $legacySlicePath -Raw|ConvertFrom-Json
$legacySlice.Area.AmdjPath=Join-Path $legacyMap 'F02.amdj'
$legacySlice.Area.AmblPath=Join-Path $legacyMap 'F02.ambl'
[IO.File]::WriteAllText($legacySlicePath,($legacySlice|ConvertTo-Json -Depth 20 -Compress),(New-Object Text.UTF8Encoding($false)))
$legacySummaryPath=Join-Path $legacy 'dqix-area-model-manifest-summary.json'
$legacySummary=Get-Content -LiteralPath $legacySummaryPath -Raw|ConvertFrom-Json
$legacySummary.AreaFiles.F02=(Get-FileHash -LiteralPath $legacySlicePath -Algorithm SHA256).Hash.ToLowerInvariant()
[IO.File]::WriteAllText($legacySummaryPath,($legacySummary|ConvertTo-Json -Depth 20 -Compress),(New-Object Text.UTF8Encoding($false)))
$legacyView=[DqixAreaAssociationReader]::Area($long,$legacy,'F02',$token)
Assert 'Reader still accepts an older manifest slice with absolute map paths' ($legacyView['Area']['Area'] -ceq 'F02' -and $legacyView['Area']['AmblPath'] -ieq (Join-Path $legacyMap 'F02.ambl'))
$wsLogA=Join-Path $run 'ws-log-a'
$wsLogB=Join-Path $run 'ws-log-b-with-a-longer-workspace-folder-name'
$buildLeaf='a5bbe96f69256d97\b-251d452f2153'
$buildA=Join-Path $wsLogA $buildLeaf
$buildB=Join-Path $wsLogB $buildLeaf
$randomA='11111111111111111111111111111111'
$randomB='abcdefabcdefabcdefabcdefabcdefab'
[void][IO.Directory]::CreateDirectory($buildA);[void][IO.Directory]::CreateDirectory($buildB)
$logTemplates=@{
    '2d'=@('DQIX 2D: inventorying 77359 inputs; output {dir}','2d resource store: 14844 processed, 0 reused','DQIX 2D: finished 79365 files, 11326 PNGs, 0 failed, 77765 unresolved (including 20220 upstream and 139 metadata skips); Complete=false')
    'maps'=@('DQIX maps: inventorying 268 minimap OBG sources; output {dir}','DQIX maps: wrote 268 sources to {dir}')
    'candidates'=@('Inspected 100/3216 Nitro contexts; 158 candidates.','Candidates resource store: 1997 processed, 0 reused','DQIX candidates: 21171 rows, 12520 review, 21127 images; {dir}')
    'context'=@('DQIX context: 21171 rows, 12520 review; {dir}')
    'library'=@('Library resource store: 21042 processed, 0 reused','DQIX library: 16026 assets, 21042 occurrences, 18062 review rows; {dir}')
    'checkpoint'=@('Wrote checkpoint: {dir}\viewer-checkpoint.json (assets=16026, occurrences=21042)')
}
foreach($stage in @('2d','maps','candidates','context','library','checkpoint')){
    $dirA=Join-Path $buildA ('.'+$stage+'.staging-'+$randomA)
    $dirB=Join-Path $buildB ('.'+$stage+'.staging-'+$randomB)
    $linesA=@($logTemplates[$stage]|ForEach-Object { $_.Replace('{dir}',$dirA) })
    $linesA+=('Forward slash output: '+$dirA.Replace([char]92,'/'))
    $linesB=@($logTemplates[$stage]|ForEach-Object { $_.Replace('{dir}',$dirB) })
    $linesB+=('Forward slash output: '+$dirB.Replace([char]92,'/'))
    $linesA=[string[]]$linesA
    $linesB=[string[]]$linesB
    $textA=[Dqix.Preparation.PreparationPaths]::FormatGenerationLog($wsLogA,$buildA,$stage,$linesA)
    $textB=[Dqix.Preparation.PreparationPaths]::FormatGenerationLog($wsLogB,$buildB,$stage,$linesB)
    $fileA=Join-Path $buildA ($stage+'-generation.log')
    $fileB=Join-Path $buildB ($stage+'-generation.log')
    [IO.File]::WriteAllText($fileA,$textA,(New-Object Text.UTF8Encoding($false)))
    [IO.File]::WriteAllText($fileB,$textB,(New-Object Text.UTF8Encoding($false)))
    $bytesA=[IO.File]::ReadAllBytes($fileA);$bytesB=[IO.File]::ReadAllBytes($fileB)
    $sameBytes=$bytesA.Length -eq $bytesB.Length
    if($sameBytes){for($i=0;$i -lt $bytesA.Length;$i++){if($bytesA[$i] -ne $bytesB[$i]){$sameBytes=$false;break}}}
    $relativePrefix='a5bbe96f69256d97\b-251d452f2153\.'+$stage+'.staging-'
    $ok=$textA -ceq $textB -and $sameBytes -and $textA -notmatch [regex]::Escape($wsLogA) -and $textA -notmatch [regex]::Escape($wsLogB) -and $textA -notmatch [regex]::Escape($buildA) -and $textA -notmatch $randomA -and $textA -notmatch $randomB -and $textA.Contains($relativePrefix) -and $textA.EndsWith("`r`n")
    Assert "Generation log $stage is workspace-relative and deterministic" $ok
}
$probe2d=[Dqix.Preparation.PreparationPaths]::SanitizeGenerationLogLine(('out '+(Join-Path $buildA ('.2d.staging-'+$randomA))),$wsLogA,$buildA,'2d')
$probeMaps=[Dqix.Preparation.PreparationPaths]::SanitizeGenerationLogLine(('out '+(Join-Path $buildA ('.maps.staging-'+$randomA))),$wsLogA,$buildA,'maps')
Assert 'Stage-specific stable staging ids differ between stages' ($probe2d -cne $probeMaps)
Write-Output "PASS: $checks reproducibility regression checks (manifest relocation reuse, deterministic manifest, legacy absolute reader, generation log determinism)."
