[CmdletBinding()]
param([string]$TestRoot)
# Covers the P1-03 surface from the outside: enumeration over a synthetic
# workspace, canonical hex rendering, and raw export byte-for-byte. No prepared
# ROM output is read, so it runs unattended in the synthetic gate.
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if([Threading.Thread]::CurrentThread.ApartmentState -ne 'STA'){throw 'Run with Windows PowerShell -STA.'}
. "$PSScriptRoot\DqixTestOutput.ps1"
$ownTestRoot=$false
if(!$TestRoot){$TestRoot=Get-DqixTestRoot 'af';$ownTestRoot=$true}
trap { $failure=$_; if($ownTestRoot){Clear-DqixTestRun -Path $TestRoot -Quiet}; throw $failure }
$run=Join-Path $TestRoot ('run-'+[guid]::NewGuid().ToString('N'))
$root=Join-Path $run 'workspace'
$exports=Join-Path $run 'exports'
[void][IO.Directory]::CreateDirectory((Join-Path $root 'sub'))
[void][IO.Directory]::CreateDirectory($exports)
if(!('DqixAllFiles' -as [type])){. (Join-Path $PSScriptRoot 'CompileAll2.ps1')}
$checks=[Collections.Generic.List[object]]::new()
function Assert([string]$Name,[bool]$Value){$checks.Add([pscustomobject]@{Test=$Name;Passed=$Value});if(!$Value){throw "FAIL: $Name"}}
# Fixtures: sixteen counting bytes plus three printable ones, an empty file and a nested 512-byte file.
$counting=New-Object byte[] 16
for($i=0;$i -lt 16;$i++){$counting[$i]=[byte]$i}
$text=[Text.Encoding]::ASCII.GetBytes('ABC')
$first=New-Object byte[] 19
[Array]::Copy($counting,0,$first,0,16)
[Array]::Copy($text,0,$first,16,3)
[IO.File]::WriteAllBytes((Join-Path $root 'a.pak'),$first)
[IO.File]::WriteAllBytes((Join-Path $root 'b.bin'),(New-Object byte[] 0))
$nested=New-Object byte[] 512
for($i=0;$i -lt 512;$i++){$nested[$i]=[byte]($i % 256)}
[IO.File]::WriteAllBytes((Join-Path $root 'sub\c.bin'),$nested)
$rootHashBefore=(Get-FileHash -LiteralPath (Join-Path $root 'a.pak') -Algorithm SHA256).Hash
$countBefore=@(Get-ChildItem -LiteralPath $root -Recurse -File).Count
# Enumeration
$entries=[DqixAllFiles]::Enumerate($root)
Assert 'Enumerates every file in the prepared root' ($entries.Count -eq 3)
Assert 'Ordering is ordinal by relative path' ($entries[0].RelativePath -eq 'a.pak' -and $entries[1].RelativePath -eq 'b.bin' -and $entries[2].RelativePath.EndsWith('c.bin'))
Assert 'Nested paths stay relative to the root' ($entries[2].RelativePath -match '^sub[\\/]c\.bin$')
Assert 'Recorded lengths match the files' ($entries[0].Length -eq 19 -and $entries[1].Length -eq 0 -and $entries[2].Length -eq 512)
Assert 'Every entry carries an absolute path' (@($entries | Where-Object { [IO.Path]::IsPathRooted($_.FullPath) }).Count -eq 3)
Assert 'A missing root yields no entries' ([DqixAllFiles]::Enumerate((Join-Path $run 'absent')).Count -eq 0)
# Hex rendering
$hex=[DqixAllFiles]::RenderHex($counting)
$lines=$hex -split "`r`n"
Assert 'First row is the canonical offset and byte layout' ($lines[0] -ceq '00000000  00 01 02 03 04 05 06 07 08 09 0A 0B 0C 0D 0E 0F  |................|')
Assert 'Printable bytes are shown beside the hex' ((($hex -split "`r`n")[0]).Contains('|................|'))
$abc=[DqixAllFiles]::RenderHex($text)
Assert 'Printable run is rendered as text' ($abc -ceq '00000000  41 42 43                                         |ABC|')
Assert 'An empty buffer says so instead of rendering nothing' ([DqixAllFiles]::RenderHex((New-Object byte[] 0)) -eq [DqixAllFiles]::EmptyFileText)
$bounded=[DqixAllFiles]::RenderHex($nested,16)
Assert 'A byte limit renders exactly one row' (($bounded -split "`r`n").Count -eq 1 -and $bounded.StartsWith('00000000  00 01 02 03'))
$multi=[DqixAllFiles]::RenderHex($nested,32)
Assert 'A 32-byte limit renders two rows with the second offset' (($multi -split "`r`n").Count -eq 2 -and ($multi -split "`r`n")[1].StartsWith('00000010  '))
Assert 'ReadHex matches rendering the same file bytes' ([DqixAllFiles]::ReadHex((Join-Path $root 'sub\c.bin'),32) -ceq $multi)
# Raw export
$destination=Join-Path $exports 'c.bin'
$hash=[DqixAllFiles]::ExportRaw($entries[2].FullPath,$destination)
Assert 'Export reports the source SHA256' ($hash -ceq [DqixAllFiles]::Sha256($nested))
$exported=[IO.File]::ReadAllBytes($destination)
Assert 'Exported bytes are identical to the source' ($exported.Length -eq 512 -and @(Compare-Object $exported $nested -SyncWindow 0).Count -eq 0)
$failed=$false
try{[void][DqixAllFiles]::ExportRaw($entries[2].FullPath,$destination)}catch{$failed=$true}
Assert 'Raw export refuses to overwrite an existing destination' $failed
$failed=$false
try{[void][DqixAllFiles]::ExportRaw((Join-Path $root 'a.pak'),(Join-Path $root 'a.pak'))}catch{$failed=$true}
Assert 'Raw export refuses to overwrite its own source' $failed
Assert 'Workspace is unchanged by enumeration and export' ((Get-FileHash -LiteralPath (Join-Path $root 'a.pak') -Algorithm SHA256).Hash -ceq $rootHashBefore -and @(Get-ChildItem -LiteralPath $root -Recurse -File).Count -eq $countBefore)
# Panel wiring
$browser=[DqixAllFilesBrowser]::new(16)
$browser.LoadFromRoot($root)
Assert 'Panel lists the same entries as the enumeration' ($browser.EntryCount -eq 3)
Assert 'Panel reports what it holds' ($browser.StatusText -match 'Catalog: 3 of 3 file')
$browser.SelectIndex(2)
Assert 'Selection renders a bounded hex view' ($browser.HexText.StartsWith('00000000  00 01 02 03') -and ($browser.HexText -split "`r`n").Count -eq 1)
Assert 'Selection reports the preview limit' ($browser.StatusText -match 'hex preview limited to 16 bytes')
$panelExport=Join-Path $exports 'panel-c.bin'
$panelHash=$browser.ExportSelectedTo($panelExport)
Assert 'Panel export writes the same bytes as the direct export' ($panelHash -ceq $hash -and @(Compare-Object ([IO.File]::ReadAllBytes($panelExport)) $nested -SyncWindow 0).Count -eq 0)
Assert 'Panel reports the export result' ($browser.StatusText -match 'Exported')
$browser.LoadFromRoot((Join-Path $run 'absent'))
Assert 'Panel states when no workspace is attached' ($browser.EntryCount -eq 0 -and $browser.StatusText -match 'unavailable')
$empty=[DqixAllFilesBrowser]::new(16)
$empty.LoadFromRoot($root)
$empty.SelectIndex(1)
Assert 'Empty file renders the explicit empty marker' ($empty.HexText -ceq [DqixAllFiles]::EmptyFileText)
# Universal catalog: classification, capability level, search and family filter
Assert 'A model file is catalogued as a model' ([DqixResourceCatalog]::FamilyOf('chara/a.nsbmd') -eq 'model')
Assert 'A texture set is catalogued as a texture' ([DqixResourceCatalog]::FamilyOf('chara/a.nsbtx') -eq 'texture')
Assert 'A movie is catalogued as a movie' ([DqixResourceCatalog]::FamilyOf('movie/mv0000.mods') -eq 'movie')
Assert 'A string table is catalogued as text' ([DqixResourceCatalog]::FamilyOf('message/str_dc_en.bin') -eq 'text')
Assert 'A package is catalogued as a package' ([DqixResourceCatalog]::FamilyOf('chara/chara.chr') -eq 'package')
Assert 'An unrecognised file is catalogued as unknown' ([DqixResourceCatalog]::FamilyOf('misc/blob.xyz') -eq 'unknown')
Assert 'Levels follow the five-level definition' ([DqixResourceCatalog]::LevelOf('texture') -eq 5 -and [DqixResourceCatalog]::LevelOf('model') -eq 4 -and [DqixResourceCatalog]::LevelOf('movie') -eq 3 -and [DqixResourceCatalog]::LevelOf('unknown') -eq 2)
Assert 'Level names are spoken, not numbered' ([DqixResourceCatalog]::LevelName(5) -eq 'standard export' -and [DqixResourceCatalog]::LevelName(2) -eq 'bytes')
$catRoot=Join-Path $run 'catalog'
[void][IO.Directory]::CreateDirectory($catRoot)
$catFiles=@{'a.nsbmd'=4;'b.nsbtx'=4;'c.nsbca'=4;'d.sdat'=4;'str_x.bin'=4;'e.ambl'=4;'f.mods'=4;'g.xyz'=4}
foreach($name in $catFiles.Keys){[IO.File]::WriteAllBytes((Join-Path $catRoot $name),(New-Object byte[] $catFiles[$name]))}
$catalog=[DqixAllFilesBrowser]::new(16)
$catalog.LoadFromRoot($catRoot)
Assert 'The catalog lists every prepared file' ($catalog.CatalogCount -eq 8 -and $catalog.VisibleCount -eq 8)
Assert 'The catalog names the families it holds' ($catalog.CatalogSummary -match 'in 8 family')
Assert 'The family filter offers all families first' ($catalog.FamilyChoices[0] -eq [DqixResourceCatalog]::AllFamilies)
$catalog.SearchText='str_'
Assert 'Search narrows the visible rows' ($catalog.VisibleCount -eq 1 -and $catalog.CatalogCount -eq 8)
Assert 'Search says how many of how many are shown' ($catalog.StatusText -match 'Catalog: 1 of 8 file'
)
$catalog.SearchText=''
$catalog.SetFamily('model')
Assert 'A family filter shows only that family' ($catalog.VisibleCount -eq 1 -and $catalog.StatusText -match 'model 1')
$catalog.SetFamily([DqixResourceCatalog]::AllFamilies)
Assert 'Clearing the family filter restores every row' ($catalog.VisibleCount -eq 8)
$catalog.SearchText='MODS'
Assert 'Search is case-insensitive' ($catalog.VisibleCount -eq 1)
$catalog.SearchText=''
Assert 'A search with no match shows nothing and keeps the catalog' ($catalog.VisibleCount -eq 8 -and $catalog.CatalogCount -eq 8)
# Member index: the cache is validated against the workspace identity, the package fingerprint and the
# cache and reader schemas. A stale index is refused by name and rebuilt; it is never trusted.
$memberCache = [DqixMemberIndex]::CachePath($catRoot)
$members = [Collections.Generic.List[DqixCatalogMember]]::new()
$members.Add([DqixCatalogMember]@{PackageRelative='a.chr';PackageFullPath='';MemberPath='p_x.nsbmd';Family='model';Length=10})
$members.Add([DqixCatalogMember]@{PackageRelative='a.chr';PackageFullPath='';MemberPath='p_x.nsbtx';Family='texture';Length=20})
Assert 'The member cache writes without error' ($null -eq [DqixMemberIndex]::Save($memberCache,0,$members))
Assert 'The member cache reads back at the same package count' ([DqixMemberIndex]::Load($memberCache,0).Count -eq 2)
Assert 'A cache built for another package count is refused' ($null -eq [DqixMemberIndex]::Load($memberCache,2))
$wanted = [DqixIndexRequirements]::For('unsigned','',0)
Assert 'A cache with the same requirements is explained as trusted' ($null -eq [DqixMemberIndex]::Explain($memberCache,$wanted))
$wrongPrint = [DqixIndexRequirements]::For('unsigned','0123456789abcdef',0)
Assert 'A differing package fingerprint refuses the cache and says so' (([DqixMemberIndex]::Explain($memberCache,$wrongPrint)) -match 'package fingerprint')
Assert 'A refused cache yields no rows at all' ([DqixMemberIndex]::Load($memberCache,$wrongPrint).Refused)
$wrongWorkspace = [DqixIndexRequirements]::For('another-build','',0)
Assert 'A cache from another workspace identity is refused' (([DqixMemberIndex]::Explain($memberCache,$wrongWorkspace)) -match 'workspace identity')
$wrongReader = [DqixIndexRequirements]::For('unsigned','',0)
$wrongReader.Reader = 99
Assert 'A cache from another reader schema is refused' (([DqixMemberIndex]::Explain($memberCache,$wrongReader)) -match 'reader schema')
$wrongSchema = [DqixIndexRequirements]::For('unsigned','',0)
$wrongSchema.Schema = 1
Assert 'A cache in another file format is refused' ((([DqixMemberIndex]::Explain($memberCache,$wrongSchema)) -match 'against 1'))
$failures = [Collections.Generic.List[DqixCatalogFailure]]::new()
$failures.Add([DqixCatalogFailure]@{PackageRelative='broken.chr';Reason='member table runs past the file'})
$withFailures = [Collections.Generic.List[DqixCatalogMember]]::new()
$withFailures.Add([DqixCatalogMember]@{PackageRelative='pack.chr';PackageFullPath='';MemberPath='inner.narc!p_x.nsbmd';Family='model';Length=10})
Assert 'A cache with a failed archive writes without error' ($null -eq [DqixMemberIndex]::Save($memberCache,$wanted,$withFailures,$failures))
$reread = [DqixMemberIndex]::Load($memberCache,$wanted)
Assert 'The refused archive survives a round trip with its reason' ($reread.Failures.Count -eq 1 -and $reread.Failures[0].Reason -match 'member table runs past')
Assert 'A nested member keeps its whole chain in its identity' ($reread.Members[0].Identity -ceq 'pack.chr!inner.narc!p_x.nsbmd')
Assert 'A nested member carries the archive it came through in its ancestry' ($reread.Members[0].Ancestry -ceq 'pack.chr>inner.narc')
Assert 'A nested member keeps its leaf as a display label' ($reread.Members[0].Leaf -ceq 'p_x.nsbmd')
$text = [IO.File]::ReadAllText($memberCache)
$tampered = $text.Replace("pack.chr>inner.narc", "pack.chr")
[IO.File]::WriteAllText($memberCache,$tampered,(New-Object Text.UTF8Encoding($false)))
Assert 'A cache whose ancestry disagrees with its identity is refused' ([DqixMemberIndex]::Load($memberCache,$wanted).Refused)

# The panel computes the requirements itself, reads a valid cache, and rebuilds a stale one. A build
# that cannot read a package names that package instead of dropping it.
[IO.File]::WriteAllBytes((Join-Path $catRoot 'pack.chr'),[Text.Encoding]::ASCII.GetBytes('NARC000000000000'))
$panelWanted=[DqixIndexRequirements]::For([DqixWorkspaceIdentity]::Capture($catRoot).Id,[DqixWorkspaceIdentity]::PackageFingerprint([DqixAllFiles]::Enumerate($catRoot)),([DqixWorkspaceIdentity]::PackageCount([DqixAllFiles]::Enumerate($catRoot))))
$panelMembers=[Collections.Generic.List[DqixCatalogMember]]::new()
$one=[DqixCatalogMember]::new(); $one.PackageRelative='pack.chr'; $one.MemberPath='inner.narc!p_x.nsbmd'; $one.Family='model'; $one.Length=10
$panelMembers.Add($one)
$two=[DqixCatalogMember]::new(); $two.PackageRelative='pack.chr'; $two.MemberPath='p_y.nsbtx'; $two.Family='texture'; $two.Length=20
$panelMembers.Add($two)
$panelFailures=[Collections.Generic.List[DqixCatalogFailure]]::new()
$panelFailures.Add([DqixCatalogFailure]@{PackageRelative='broken.chr';Reason='member table runs past the file'})
Assert 'The panel-shaped cache writes without error' ($null -eq [DqixMemberIndex]::Save($memberCache,$panelWanted,$panelMembers,$panelFailures))
$cachedPanel=[DqixAllFilesBrowser]::new(16)
$cachedPanel.LoadFromRoot($catRoot)
$script:readerCalls=0
$cachedPanel.MemberIndexReader=[Func[string,Collections.Generic.List[DqixArchiveMemberView]]]{ param($p) $script:readerCalls++; return $null }
$cachedPanel.LoadMemberIndex($catRoot)
Assert 'A valid cache is read without calling the reader at all' ($cachedPanel.MemberIndexCount -eq 2 -and $script:readerCalls -eq 0)
Assert 'A cached index says it came from the cache' ($cachedPanel.MemberIndexStatus -match 'read from the cache')
Assert 'A refused archive is reported beside the cached members' ($cachedPanel.MemberIndexFailureCount -eq 1 -and $cachedPanel.MemberIndexStatus -match 'broken\.chr')
Assert 'The panel says which identity and schema it validated' ($cachedPanel.MemberIndexDetail -match 'member-index 2')
[IO.File]::WriteAllBytes((Join-Path $catRoot 'extra.chr'),[Text.Encoding]::ASCII.GetBytes('NARC000000000000'))
$stalePanel=[DqixAllFilesBrowser]::new(16)
$stalePanel.LoadFromRoot($catRoot)
$stalePanel.MemberIndexReader=[Func[string,Collections.Generic.List[DqixArchiveMemberView]]]{ param($p) throw 'member table runs past the file' }
$stalePanel.LoadMemberIndex($catRoot)
Assert 'A cache from another package inventory is refused by name and rebuilt' ($stalePanel.MemberIndexStatus -match 'package fingerprint')
$deadline=[DateTime]::UtcNow.AddSeconds(20)
while($stalePanel.MemberIndexBuilding -and [DateTime]::UtcNow -lt $deadline){Start-Sleep -Milliseconds 100}
Assert 'A rebuild that cannot read a package reports every refusal' ($stalePanel.MemberIndexFailureCount -eq 2 -and $stalePanel.MemberIndexStatus -match 'archive\(s\) refused')
# A fresh build (no cache yet) must raise MemberIndexReady exactly once; the v1/16 branch had two consecutive calls.
$readyForm=New-Object Windows.Forms.Form
$readyForm.ShowInTaskbar=$false
$readyForm.StartPosition=[Windows.Forms.FormStartPosition]::Manual
$readyForm.Location=New-Object Drawing.Point(-20000,-20000)
$readyForm.Show()
$readyRoot=Join-Path $run 'ready-workspace'
[void][IO.Directory]::CreateDirectory($readyRoot)
[IO.File]::WriteAllBytes((Join-Path $readyRoot 'pack.gp2'),[Text.Encoding]::ASCII.GetBytes('GPC2'))
$readyPanel=[DqixAllFilesBrowser]::new(16)
$readyForm.Controls.Add($readyPanel)
[void]$readyPanel.Handle
$readyPanel.LoadFromRoot($readyRoot)
$readyPanel.MemberIndexReader=[Func[string,Collections.Generic.List[DqixArchiveMemberView]]]{ param($p) return [Collections.Generic.List[DqixArchiveMemberView]]::new() }
$script:memberReadyCount=0
$readyHandler=[Action]{ $script:memberReadyCount++ }
$readyPanel.add_MemberIndexReady($readyHandler)
$readyPanel.LoadMemberIndex($readyRoot)
$readyWatch=[Diagnostics.Stopwatch]::StartNew()
while($script:memberReadyCount -lt 1 -and $readyWatch.Elapsed.TotalSeconds -lt 20){[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 25}
$extraWatch=[Diagnostics.Stopwatch]::StartNew()
while($extraWatch.ElapsedMilliseconds -lt 250){[Windows.Forms.Application]::DoEvents();Start-Sleep -Milliseconds 25}
Assert 'MemberIndexReady fires exactly once after a fresh member index build' ($script:memberReadyCount -eq 1 -and -not $readyPanel.MemberIndexBuilding)
$readyPanel.remove_MemberIndexReady($readyHandler)
$readyForm.Close()
$readyForm.Dispose()

$cancelPanel=[DqixAllFilesBrowser]::new(16)
$cancelPanel.LoadFromRoot($catRoot)
$cancelPanel.MemberIndexReader=[Func[string,Collections.Generic.List[DqixArchiveMemberView]]]{ param($p) return $null }
$cancelPanel.LoadMemberIndex($catRoot)
$cancelPanel.CancelMemberIndex()
Assert 'The member index build is cancellable and says so' ($cancelPanel.MemberIndexBuildCancelled -or $cancelPanel.MemberIndexStatus -match 'cancel')


# Member search: every match is kept and the list pages over them, so no cap hides a member.
$pageCache = [DqixMemberIndex]::CachePath($catRoot)
$many = [Collections.Generic.List[DqixCatalogMember]]::new()
for($i=0; $i -lt 1200; $i++){
    $m = [DqixCatalogMember]::new()
    $m.PackageRelative='pack.chr'
    $m.MemberPath=('m{0:D4}.nsbmd' -f $i)
    $m.Family='model'
    $m.Length=$i
    $many.Add($m)
}
$manyWanted=[DqixIndexRequirements]::For([DqixWorkspaceIdentity]::Capture($catRoot).Id,[DqixWorkspaceIdentity]::PackageFingerprint([DqixAllFiles]::Enumerate($catRoot)),([DqixWorkspaceIdentity]::PackageCount([DqixAllFiles]::Enumerate($catRoot))))
Assert 'A large member cache writes without error' ($null -eq [DqixMemberIndex]::Save($pageCache,$manyWanted,$many,$null))
$pagePanel=[DqixAllFilesBrowser]::new(16)
$pagePanel.LoadFromRoot($catRoot)
$pagePanel.MemberIndexReader = [Func[string,Collections.Generic.List[DqixArchiveMemberView]]]{ param($p) return [Collections.Generic.List[DqixArchiveMemberView]]::new() }
$pagePanel.LoadMemberIndex($catRoot)
Assert 'The panel reads the large cache' ($pagePanel.MemberIndexCount -eq 1200)
$pagePanel.SearchText='m0'
Assert 'Every member match is kept, with no silent 400-row cap' ($pagePanel.MemberMatchCount -eq 1000 -and !$pagePanel.MemberSearchLimited)
Assert 'The member list pages the matches' ($pagePanel.MemberPageCount -eq 2 -and $pagePanel.MemberPageText.StartsWith('1-500 of 1000'))
$firstPage=$pagePanel.MemberPageIdentities
$pagePanel.NextMemberPage()
Assert 'The second member page holds different rows' ($pagePanel.MemberPageIndex -eq 1 -and $pagePanel.MemberPageIdentities[0] -cne $firstPage[0])
$pagePanel.SetFamily('model')
Assert 'A family filter reaches archive members without a search' ($pagePanel.MemberMatchCount -eq 1000)
$pagePanel.SetFamily([DqixResourceCatalog]::AllFamilies)
$pagePanel.SearchText=''
Assert 'Clearing the filter removes the member hits and their status' ($pagePanel.StatusText -notmatch 'member\(s\) inside packages' -and $pagePanel.MemberMatchCount -eq 0)

# Per-resource capability records: the family map names the research branch's groups from the bytes or
# the archive context, and the report counts files, not families. Nine capabilities are counted apart
# and the totals reconcile.
Assert 'A collision file is named from its extension' ([DqixResourceCatalog]::FamilyOf('map/C01A0000.col2') -eq 'collision')
Assert 'A Nitro cell file is named' ([DqixResourceCatalog]::FamilyOf('pac/tmap_field_obj.NCER') -eq 'cell')
Assert 'A cell animation is named' ([DqixResourceCatalog]::FamilyOf('pac/tmap_ufix_obj.NANR') -eq 'cell-animation')
Assert 'A minimap grid is named' ([DqixResourceCatalog]::FamilyOf('minimap.gp2!C01M0001.obg') -eq 'minimap')
Assert 'A monster archive routes to the package family' ([DqixResourceCatalog]::FamilyOf('enemy.gp2!z077a.mon') -eq 'package')
Assert 'A motion archive routes to the package family' ([DqixResourceCatalog]::FamilyOf('enemy.gp2!z077a.cmot') -eq 'package')
Assert 'An NPC archive routes to the package family' ([DqixResourceCatalog]::FamilyOf('data/C01.npc') -eq 'package')
Assert 'A map event archive routes to the package family' ([DqixResourceCatalog]::FamilyOf('data/C01.mse') -eq 'package')
Assert 'A container under an unlisted extension routes to the package family' ([DqixResourceCatalog]::FamilyOf('data/x.nsarc') -eq 'package')
Assert 'A placement script is named' ([DqixResourceCatalog]::FamilyOf('data/x.bpos') -eq 'script')
Assert 'A sound definition is named' ([DqixResourceCatalog]::FamilyOf('sound/x.sadl') -eq 'sound-defines')
$narcHead=[byte[]](0x4E,0x41,0x52,0x43,0xFE,0xFF,0x01,0x00,0x20,0x00,0x00,0x00,0x10,0x00,0x00,0x00)
Assert 'The bytes beat the name: a NARC called .bin is a package' ([DqixResourceCatalog]::FamilyOf('data/x.bin',$narcHead,32) -eq 'package')
# A cell the Nitro reader accepts: 64 bytes, three blocks (CEBK 32, LABL 8, UEXT 8) that tile the file.
$cellHead=New-Object byte[] 64
[Array]::Copy([Text.Encoding]::ASCII.GetBytes('RECN'),0,$cellHead,0,4)
$cellHead[4]=0xFF; $cellHead[5]=0xFE; $cellHead[6]=0x00; $cellHead[7]=0x01
$cellHead[8]=64; $cellHead[12]=16; $cellHead[14]=3
[Array]::Copy([Text.Encoding]::ASCII.GetBytes('KBEC'),0,$cellHead,0x10,4); $cellHead[0x14]=32
[Array]::Copy([Text.Encoding]::ASCII.GetBytes('LBAL'),0,$cellHead,0x30,4); $cellHead[0x34]=8
[Array]::Copy([Text.Encoding]::ASCII.GetBytes('TXEU'),0,$cellHead,0x38,4); $cellHead[0x3C]=8
$cellHead[0x1C]=24
Assert 'Reverse-stored Nitro tags are named from the bytes' ([DqixResourceCatalog]::FamilyOf('data/x.dat',$cellHead,32) -eq 'cell')
# A table the real reader accepts: one instruction, no string block (the instructions-only rule), so
# the reader itself decides the family, not a copy of its header rule.
$tableHead=New-Object byte[] 64
$tableHead[0]=1; $tableHead[4]=64; $tableHead[8]=0; $tableHead[12]=0
Assert 'A table header names a .bin as text' ([DqixResourceCatalog]::FamilyOf('data/x.bin',$tableHead,64) -eq 'text')
Assert 'A ROM resource is in the population' ([DqixCatalogPopulation]::IsResource('UNPACKED/data/x.bin'))
Assert 'A PNG preview is not a resource' (-not [DqixCatalogPopulation]::IsResource('UNPACKED/data/x.png'))
Assert 'A source-control leftover is named apart' ([DqixCatalogPopulation]::LeftoverOf('UNPACKED/data/.svn/entries') -eq 'source-control-leftover')
Assert 'The library index is the tool output, not a resource' ([DqixCatalogPopulation]::LeftoverOf('TEXTURE_LIBRARY/assets.csv') -eq 'tool-output')
$capRoot=Join-Path $run 'capability'
[void][IO.Directory]::CreateDirectory((Join-Path $capRoot 'UNPACKED\data\.svn'))
[void][IO.Directory]::CreateDirectory((Join-Path $capRoot 'TEXTURE_LIBRARY'))
[IO.File]::WriteAllBytes((Join-Path $capRoot 'UNPACKED\data\str_one.bin'),$tableHead)
$col2=New-Object byte[] 64
$col2[0]=0x10; $col2[2]=0x00; $col2[3]=0x40
[IO.File]::WriteAllBytes((Join-Path $capRoot 'UNPACKED\data\x.col2'),$col2)
[IO.File]::WriteAllBytes((Join-Path $capRoot 'UNPACKED\data\x.ncer'),$cellHead)
$obg=New-Object byte[] 72
$obg[4]=1
[IO.File]::WriteAllBytes((Join-Path $capRoot 'UNPACKED\data\x.obg'),$obg)
$badModel=[byte[]](0x42,0x4D,0x44,0x30,0xFF,0xFE,0x01,0x00,0x99,0x00,0x00,0x00,0x10,0x00,0x01,0x00)
[IO.File]::WriteAllBytes((Join-Path $capRoot 'UNPACKED\data\bad.nsbmd'),$badModel)
[IO.File]::WriteAllBytes((Join-Path $capRoot 'UNPACKED\data\mystery.weird'),[byte[]](9,8,7,6,5,4,3,2,1,0))
[IO.File]::WriteAllBytes((Join-Path $capRoot 'UNPACKED\data\.svn\entries'),[Text.Encoding]::ASCII.GetBytes('K 25'))
[IO.File]::WriteAllText((Join-Path $capRoot 'TEXTURE_LIBRARY\assets.csv'),'AssetId'+(13).ToString()+'Path')
$probeRecord=[DqixCapabilityProbe]::new([DqixCapabilityLedger]::CreateDefault())
$capReport=$probeRecord.Run($capRoot)
Assert 'The report counts the files in the population only' ($capReport.Total -eq 6)
Assert 'The report counts a source-control leftover apart' ($capReport.Excluded['source-control-leftover'] -eq 1)
Assert 'The report counts the tool output apart' ($capReport.Excluded['tool-output'] -eq 1)
Assert 'Every file is counted once in the exclusive buckets' ($capReport.Count('standard-format-exportable')+$capReport.Count('partially-supported')+$capReport.Count('raw-only')+$capReport.Count('refused')+$capReport.Count('unidentified') -eq $capReport.Total)
Assert 'The nine capabilities reconcile against each other' (@($capReport.Unreconciled()).Count -eq 0)
$capRows=@{}
foreach($r in $capReport.Rows){ $capRows[$r.Identity]=$r }
Assert 'The cell row names the Nitro reader that accepted it' ($capRows['UNPACKED/data/x.ncer'].ReadBy -eq 'DqixNitroResource' -and $capRows['UNPACKED/data/x.ncer'].StructurallyDecoded)
Assert 'The text row names the dialogue reader that accepted it' ($capRows['UNPACKED/data/str_one.bin'].ReadBy -eq 'DqixTextTable' -and $capRows['UNPACKED/data/str_one.bin'].StructurallyDecoded)
Assert 'The reader note keeps what the reader said' ($capRows['UNPACKED/data/x.ncer'].ReaderNote -match 'cell\(s\)')
$brokenCell=[byte[]]$cellHead.Clone()
$brokenCell[0x0C]=0
[IO.File]::WriteAllBytes((Join-Path $capRoot 'UNPACKED\data\bad.ncer'),$brokenCell)
$brokenReport=$probeRecord.Run($capRoot)
$broken=$null
foreach($r in $brokenReport.Rows){ if($r.Identity -eq 'UNPACKED/data/bad.ncer'){$broken=$r} }
Assert 'A cell the reader refuses carries the reader rule as its reason' ($broken.Resolution -eq 'refused' -and $broken.Reason -match 'Rule 1|Rule 2|Rule 4')
Assert 'A report with a refused reader file still reconciles' (@($brokenReport.Unreconciled()).Count -eq 0)
Assert 'A text table is decoded but not claimed as exportable without a family preview run' ($capRows['UNPACKED/data/str_one.bin'].Resolution -eq 'partially-supported' -and -not $capRows['UNPACKED/data/str_one.bin'].StandardFormatExportable)
Assert 'A cell proved by the fresh family probe is exportable, and the report says so' ($capReport.Count('standard-format-exportable') -eq 1 -and @($capReport.Files('standard-format-exportable',0))[0] -eq 'UNPACKED/data/x.ncer')
Assert 'A collision file is decoded in part, not claimed as supported' ([DqixResourceCapability]::new().Resolution -eq 'unidentified' -and $capReport.Count('partially-supported') -ge 3)
Assert 'A file whose own container check fails is refused' ($capReport.Count('refused') -eq 1 -and @($capReport.Files('refused',0))[0] -eq 'UNPACKED/data/bad.nsbmd')
Assert 'A file no rule names stays unidentified' ($capReport.Count('unidentified') -eq 1)
Assert 'The report names the files behind a claim' (@($capReport.Files('structurally-decoded',0)).Count -ge 4)
Assert 'The one-line summary says the counts reconcile' ($capReport.Describe() -match 'counts reconcile')
Assert 'The report describes the refused file with its failing rule' ((@($capReport.Rows) | Where-Object { $_.Identity -eq 'UNPACKED/data/bad.nsbmd' })[0].Reason -match 'shorter than a Nitro header|declared size')
$capCsv=$capReport.ToCsv(5)
Assert 'The CSV carries one line per capability with its count' ($capCsv -match 'capability,standard-format-exportable,,,1')
Assert 'The CSV carries the backing files for each claim' ($capCsv -match 'backing,structurally-decoded,,UNPACKED/data/x.col2')
$summaryLines=$capReport.FamilySummary($probeRecord.Ledger)
Assert 'The family summary prints the proof size beside the family' (@($summaryLines | Where-Object { $_ -match '^collision ' -and $_ -match 'structure proved on all 1 file' }).Count -eq 1)


# Byte-range navigation
$range=[DqixAllFiles]::RenderHexRange($nested,[long]16,32)
$rangeLines=$range -split "`r`n"
Assert 'A range starts at the requested byte with its true offset' ($rangeLines[0].StartsWith('00000010  10 11 12 13') -and $rangeLines.Count -eq 2)
Assert 'The second range row carries the next offset' ($rangeLines[1].StartsWith('00000020  '))
$unaligned=[DqixAllFiles]::RenderHexRange($nested,[long]3,16)
Assert 'An unaligned range does not claim alignment' (($unaligned -split "`r`n")[0].StartsWith('00000003  03 04 05 06'))
$openEnded=[DqixAllFiles]::RenderHexRange($nested,[long]496,0)
Assert 'A zero length runs to the end of the file' (($openEnded -split "`r`n").Count -eq 1 -and $openEnded.StartsWith('000001F0  F0 F1'))
Assert 'A range at the end of file reports the empty marker' ([DqixAllFiles]::RenderHexRange($nested,[long]512,16) -eq [DqixAllFiles]::EmptyFileText)
$failed=$false
try{[void][DqixAllFiles]::RenderHexRange($nested,[long]513,16)}catch{$failed=$true}
Assert 'A range beyond the file is refused' $failed
Assert 'ReadHexRange agrees with rendering the same bytes' ([DqixAllFiles]::ReadHexRange((Join-Path $root 'sub\c.bin'),[long]16,32) -ceq $range)
# Batch extraction
$batchDestination=Join-Path $run 'batch'
$manifest=[DqixAllFiles]::ExportBatch(@($entries[0],$entries[2]),$root,$batchDestination,10)
Assert 'Batch reports one manifest line per file' ($manifest.Count -eq 2)
Assert 'Batch preserves relative paths' ((Test-Path -LiteralPath (Join-Path $batchDestination 'a.pak') -PathType Leaf) -and (Test-Path -LiteralPath (Join-Path $batchDestination 'sub\c.bin') -PathType Leaf))
Assert 'Batch bytes are identical to the sources' (@(Compare-Object ([IO.File]::ReadAllBytes((Join-Path $batchDestination 'a.pak'))) $first -SyncWindow 0).Count -eq 0)
Assert 'Manifest lines carry the source hash and size' ($manifest[0] -ceq ([DqixAllFiles]::Sha256($first)+'  a.pak  19'))
[DqixAllFiles]::WriteManifest($manifest,(Join-Path $run 'manifest-out\manifest.sha256'))
$manifestText=[IO.File]::ReadAllText((Join-Path $run 'manifest-out\manifest.sha256'))
Assert 'Manifest file records both entries' ($manifestText -match 'a.pak' -and $manifestText -match 'sub/c\.bin')
$failed=$false
try{[void][DqixAllFiles]::ExportBatch(@($entries[0]),$root,(Join-Path $root 'inside'),10)}catch{$failed=$true}
Assert 'Batch refuses a destination inside the source workspace' $failed
$failed=$false
try{[void][DqixAllFiles]::ExportBatch(@($entries[0]),$root,$batchDestination,10)}catch{$failed=$true}
Assert 'Batch refuses to overwrite an existing file' $failed
$failed=$false
try{[void][DqixAllFiles]::ExportBatch(@($entries),$root,(Join-Path $run 'batch-limit'),1)}catch{$failed=$true}
Assert 'Batch stops above its file limit' $failed
# Panel range view and batch path
$rangeBrowser=[DqixAllFilesBrowser]::new(4096)
$rangeBrowser.LoadFromRoot($root)
$rangeBrowser.SelectIndex(2)
$rangeBrowser.ShowByteRange([long]16,32)
Assert 'Panel shows the requested byte range' ($rangeBrowser.HexText -ceq $range)
Assert 'Panel reports the range it is showing' ($rangeBrowser.StatusText -match 'bytes 16..48 of 512')
$rangeBrowser.ShowByteRange([long]4096,16)
Assert 'Panel reports a refused range instead of throwing' ($rangeBrowser.HexText -eq '' -and $rangeBrowser.StatusText -match 'refused')
$panelBatch=Join-Path $run 'panel-batch'
$rangeBrowser.SelectIndexes([int[]]@(0,2))
$panelManifest=$rangeBrowser.ExtractSelectedTo($panelBatch,10)
if($null -eq $panelManifest){throw "Panel batch returned nothing; status was: $($rangeBrowser.StatusText)"}
Assert 'Panel extracts the selected files' (@($panelManifest).Count -eq 2 -and (Test-Path -LiteralPath (Join-Path $panelBatch 'manifest.sha256')))
Assert 'Panel reports the extraction' ($rangeBrowser.StatusText -match 'manifest\.sha256')
# Catalog reconciliation
$manifestDir=Join-Path $run 'manifests'
[void][IO.Directory]::CreateDirectory($manifestDir)
$catalogPath=Join-Path $manifestDir 'assets.csv'
$catalogText=@(
    'NamespaceId,AssetId,PixelHash,Path,Width,Height',
    'tex,Asset:catalog-only,deadbeef,catalog-only.png,8,8',
    'tex,Asset:already-listed,deadbeef,sub/c.bin,8,8',
    'tex,Asset:missing,deadbeef,gone.png,8,8',
    'tex,Asset:quoted,deadbeef,"quoted,name,both.png",8,8',
    'tex,Asset:dup,deadbeef,catalog-only.png,8,8'
) -join "`r`n"
[IO.File]::WriteAllText($catalogPath,$catalogText,(New-Object Text.UTF8Encoding($false)))
[IO.File]::WriteAllBytes((Join-Path $manifestDir 'catalog-only.png'),[byte[]](9,9,9))
[IO.File]::WriteAllBytes((Join-Path $manifestDir 'quoted,name,both.png'),[byte[]](8,8))
$catalogRows=[DqixCatalogInventory]::ReadCsv($catalogPath)
Assert 'Catalog parsing keeps every row' (@($catalogRows).Count -eq 6)
Assert 'Catalog parsing keeps a comma inside quotes' ($catalogRows[4][3] -ceq 'quoted,name,both.png')
$catalog=[DqixCatalogInventory]::ReadAssets($manifestDir)
Assert 'Catalog reads one asset per row' (@($catalog).Count -eq 5)
Assert 'Catalog resolves a declared path against the manifest directory' ($catalog[0].Exists -and $catalog[0].ResolvedPath -eq (Join-Path $manifestDir 'catalog-only.png'))
Assert 'Catalog reports a missing declared path' (!$catalog[2].Exists)
Assert 'Catalog counts present and missing' ([DqixCatalogInventory]::PresentCount($catalog) -eq 3 -and [DqixCatalogInventory]::MissingCount($catalog) -eq 2)
Assert 'Catalog counts duplicated declared paths' ([DqixCatalogInventory]::DuplicatePathCount($catalog) -eq 1)
Assert 'Catalog summary reads as one line' ([DqixCatalogInventory]::Describe($catalog) -ceq '5 catalog assets: 3 present, 2 missing, 1 duplicated path(s).')
$failed=$false
try{[void][DqixCatalogInventory]::ReadAssets((Join-Path $run 'no-manifest'))}catch{$failed=$true}
Assert 'Catalog refuses a directory with no assets.csv' $failed
$catalogBrowser=[DqixAllFilesBrowser]::new(4096)
$catalogBrowser.LoadFromRoot($root)
$listedBefore=$catalogBrowser.EntryCount
$missingAssets=$catalogBrowser.LoadCatalog($manifestDir)
Assert 'Catalog adds only the entries the listing lacks' ($catalogBrowser.EntryCount -eq $listedBefore+2)
Assert 'Catalog returns the missing assets' (@($missingAssets).Count -eq 2)
Assert 'Catalog status reports the reconciliation' ($catalogBrowser.StatusText -match '5 catalog assets: 3 present, 2 missing' -and $catalogBrowser.StatusText -match '2 added to the list')
$catalogBrowser.SelectIndex($listedBefore)
Assert 'A catalog-only entry is selectable and readable' ($catalogBrowser.HexText.StartsWith('00000000  09 09 09'))
$catalogBrowser.SelectIndex($catalogBrowser.EntryCount-1)
Assert 'A quoted catalog path is listed under its real name' ($catalogBrowser.StatusText -match 'quoted,name,both\.png')
# Resource identity: full source path, container ancestry and native identifier.
[void][IO.Directory]::CreateDirectory((Join-Path $root 'other'))
[IO.File]::WriteAllBytes((Join-Path $root 'other\c.bin'),[byte[]]@(7,7,7))
$identityEntries=[DqixAllFiles]::Enumerate($root)
$sameLeaf=@($identityEntries | Where-Object { $_.RelativePath -match 'c\.bin$' })
Assert 'Two files with the same leaf name are two entries' ($sameLeaf.Count -eq 2)
Assert 'Their identities differ although their leaf names match' ($sameLeaf[0].Identity -cne $sameLeaf[1].Identity)
Assert 'Identity is the workspace-relative full path' ($sameLeaf[0].Identity -ceq 'other\c.bin' -and $sameLeaf[1].Identity -ceq 'sub\c.bin')
Assert 'Ancestry records the container directory' ($sameLeaf[0].Ancestry -ceq 'other' -and $sameLeaf[1].Ancestry -ceq 'sub')
Assert 'A root file has empty ancestry' ((@($identityEntries | Where-Object { $_.RelativePath -ceq 'a.pak' })[0]).Ancestry -ceq '')
Assert 'An empty native identifier is unknown, not zero' ([DqixResourceIdentity]::Native('') -ceq '(none)')
Assert 'Describe prints path, ancestry and native id' ([DqixResourceIdentity]::Describe('bg\m0001.obg','narc:3') -ceq 'bg\m0001.obg | ancestry: bg | native: narc:3')
Assert 'Duplicate leaf names are counted rather than assumed away' ([DqixResourceIdentity]::DuplicateLeafCount($identityEntries) -eq 1)
$dupBrowser=[DqixAllFilesBrowser]::new(4096)
$dupBrowser.LoadFromRoot($root)
Assert 'The panel reports duplicated file names as distinct resources' ($dupBrowser.StatusText -match '1 duplicated file name')
$subIndex=[Array]::IndexOf([object[]]$identityEntries.ToArray(),(@($identityEntries | Where-Object { $_.RelativePath -ceq 'sub\c.bin' })[0]))
$dupBrowser.SelectIndex($subIndex)
Assert 'The status line shows identity, ancestry and native id' ($dupBrowser.StatusText -match 'sub\\c\.bin \| ancestry: sub \| native: \(none\)')
# Bounded stream inspection: a 3 MB member is previewed from the bytes asked for.
$big=Join-Path $root 'big.bin'
$bigSize=3*1024*1024
$bigBytes=New-Object byte[] $bigSize
$pattern=New-Object byte[] 251
for($i=0;$i -lt 251;$i++){$pattern[$i]=[byte]$i}
for($o=0;$o -lt $bigSize;$o+=251){[Array]::Copy($pattern,0,$bigBytes,$o,[Math]::Min(251,$bigSize-$o))}
[IO.File]::WriteAllBytes($big,$bigBytes)
$preview=[DqixAllFiles]::ReadHex($big,32)
Assert 'A bounded preview renders only the bytes requested' (($preview -split "`r`n").Count -eq 2)
Assert 'A bounded preview keeps the true byte offsets' ((($preview -split "`r`n")[1]).StartsWith('00000010'))
$range=[DqixAllFiles]::ReadHexRange($big,4096,16)
Assert 'A ranged read labels rows with their file offset' ($range.StartsWith('00001000'))
Assert 'A ranged read returns exactly the bytes asked for' ((($range -split "`r`n")[0]).Split(' ')[0] -ceq '00001000' -and (($range -split "`r`n").Count -eq 1))
$clamped=[DqixAllFiles]::ReadHexRange($big,($bigSize-4),64)
Assert 'A range that runs past the end is clamped, not refused' ((($clamped -split "`r`n").Count -eq 1) -and $clamped.StartsWith(('{0:X8}' -f ($bigSize-4))))
Assert 'A range at the end of the file reports empty' ([DqixAllFiles]::ReadHexRange($big,$bigSize,16) -ceq [DqixAllFiles]::EmptyFileText)
# Streaming export through the guarded path: native bytes and the hash of what was written.
$blocked=$false
try{[void][DqixAllFiles]::ExportRaw($big,$root,(Join-Path $root 'copy-inside.bin'))}catch{$blocked=$true}
Assert 'Export into the prepared workspace is refused' $blocked
$outsideSource=Join-Path $run 'outside.bin'
[IO.File]::WriteAllBytes($outsideSource,[byte[]]@(1,2,3))
$blocked=$false
try{[void][DqixAllFiles]::ExportRaw($outsideSource,$root,(Join-Path $exports 'outside-copy.bin'))}catch{$blocked=$true}
Assert 'Export of a source outside the workspace root is refused' $blocked
$streamedHash=[DqixAllFiles]::ExportRaw($big,$root,(Join-Path $exports 'big-copy.bin'))
Assert 'Streamed export hashes what it wrote' ($streamedHash -ceq (Get-FileHash -LiteralPath (Join-Path $exports 'big-copy.bin') -Algorithm SHA256).Hash)
Assert 'Streamed export copies identical bytes' ((Get-FileHash -LiteralPath $big -Algorithm SHA256).Hash -ceq $streamedHash)
# Batch: identity is the relative path, so escapes and duplicates are refused.
$batchDir=Join-Path $run 'batch-identity'
$batchManifest=[DqixAllFiles]::ExportBatch($identityEntries,$root,$batchDir,50,$true)
Assert 'Batch manifest carries the identity as a fourth column' (@($batchManifest | Where-Object { ($_ -split '  ').Count -eq 4 }).Count -eq @($batchManifest).Count)
Assert 'Batch manifest identity is the source path, not the leaf' (@($batchManifest | Where-Object { $_ -match '  other/c\.bin$' -or $_ -match '  sub/c\.bin$' }).Count -eq 2)
$escape=New-Object DqixAllFileEntry
$escape.RelativePath='..\escape.txt'; $escape.FullPath=(Join-Path $root 'a.pak'); $escape.Length=19; $escape.Identity='..\escape.txt'; $escape.Ancestry=''
$blocked=$false
try{[void][DqixAllFiles]::ExportBatch(@($escape),$root,(Join-Path $run 'bad-batch-escape'),10)}catch{$blocked=$true}
Assert 'A batch entry that steps outside the workspace is refused' $blocked
$foreign=New-Object DqixAllFileEntry
$foreign.RelativePath='outside.bin'; $foreign.FullPath=$outsideSource; $foreign.Length=3; $foreign.Identity='outside.bin'; $foreign.Ancestry=''
$blocked=$false
try{[void][DqixAllFiles]::ExportBatch(@($foreign),$root,(Join-Path $run 'bad-batch-2'),10)}catch{$blocked=$true}
Assert 'A batch entry whose source is outside the root is refused' $blocked
# Native clip surface: the panel renders the decoded summary and exports through the
# application delegates, so the control stays free of the animation readers.
[IO.File]::WriteAllBytes((Join-Path $root 'scene.nsbtp'),[byte[]]@(66,84,80,48))
$clipBrowser=[DqixAllFilesBrowser]::new(64)
$clipBrowser.LoadFromRoot($root)
$clipIndex=-1
for($i=0;$i -lt $clipBrowser.EntryCount;$i++){if($clipBrowser.EntryCount -gt 0){$clipBrowser.SelectIndex($i);if($clipBrowser.SelectedRelativePath -eq 'scene.nsbtp'){$clipIndex=$i;break}}}
Assert 'The new clip file is listed as its own resource' ($clipIndex -ge 0)
$clipBrowser.ClipSummaryProvider=[Func[string,string]]{param($path) if($path -match '\.nsbtp$'){return 'nsbtp clip: 4 frame(s) at 60 Hz, 2 channel(s), 0 undecoded.'} return $null}
$clipBrowser.ClipExporter=[Func[string,string,string]]{param($path,$destination) [IO.File]::WriteAllBytes($destination,[byte[]]@(123,125));(Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash.ToLowerInvariant()}
$clipBrowser.SelectIndex($clipIndex)
Assert 'A selected native clip shows its decoded summary in the status line' ($clipBrowser.StatusText -match 'nsbtp clip: 4 frame' -and $clipBrowser.SelectedClipSummary -match '2 channel')
$clipDestination=Join-Path $run 'exports\scene.nsbtp.json'
$clipExported=$clipBrowser.ExportSelectedClipTo($clipDestination)
Assert 'Clip export writes through the supplied exporter and reports its hash' ($clipExported -ceq (Get-FileHash -LiteralPath $clipDestination -Algorithm SHA256).Hash.ToLowerInvariant())
Assert 'Clip export status names the identity and the summary' ($clipBrowser.StatusText -match 'scene\.nsbtp' -and $clipBrowser.StatusText -match 'Exported JSON SHA256')
$clipBrowser.ClipExporter=[Func[string,string,string]]{param($path,$destination) throw 'destination already exists'}
Assert 'A refusing clip exporter is reported in the status instead of thrown' ($null -eq $clipBrowser.ExportSelectedClipTo($clipDestination) -and $clipBrowser.StatusText -match 'clip export refused')
$plainIndex=-1
for($i=0;$i -lt $clipBrowser.EntryCount;$i++){$clipBrowser.SelectIndex($i);if($clipBrowser.SelectedRelativePath -eq 'a.pak'){$plainIndex=$i;break}}
$clipBrowser.SelectIndex($plainIndex)
Assert 'A file that is not a native clip is refused with the reason' ($null -eq $clipBrowser.ExportSelectedClipTo((Join-Path $run 'exports\a.pak.json')) -and $clipBrowser.StatusText -match 'is not a native clip')
$bareBrowser=[DqixAllFilesBrowser]::new(64)
$bareBrowser.LoadFromRoot($root)
$bareBrowser.SelectIndex($clipIndex)
Assert 'Clip export reports itself unavailable when no exporter is wired in' ($null -eq $bareBrowser.ExportSelectedClipTo((Join-Path $run 'exports\bare.json')) -and $bareBrowser.StatusText -match 'unavailable')

[IO.File]::WriteAllBytes((Join-Path $root 'pack.chr'),[Text.Encoding]::ASCII.GetBytes('NARC'))
$archiveBrowser=[DqixAllFilesBrowser]::new(64)
$archiveBrowser.LoadFromRoot($root)
$archiveIndex=-1
for($i=0;$i -lt $archiveBrowser.EntryCount;$i++){$archiveBrowser.SelectIndex($i);if($archiveBrowser.SelectedRelativePath -eq 'pack.chr'){$archiveIndex=$i;break}}
Assert 'The package file is listed as its own resource' ($archiveIndex -ge 0)
$archiveBrowser.ArchiveSummaryProvider=[Func[string,string]]{param($path) if($path -match '\.chr$'){return 'NARC archive: 3 member(s), 3 named, 1 model(s), 1 texture(s), 1 animation(s).'} return $null}
$archiveBrowser.ArchiveExporter=[Func[string,string,string]]{param($path,$destination) [IO.Directory]::CreateDirectory($destination)|Out-Null;[IO.File]::WriteAllBytes((Join-Path $destination 'm.nsbmd'),[byte[]]@(66,77,68,48));(Get-FileHash -LiteralPath (Join-Path $destination 'm.nsbmd') -Algorithm SHA256).Hash.ToLowerInvariant()}
$archiveBrowser.SelectIndex($archiveIndex)
Assert 'A selected package shows what it holds in the status line' ($archiveBrowser.StatusText -match 'NARC archive: 3 member' -and $archiveBrowser.SelectedArchiveSummary -match '1 model')
$archiveDestination=Join-Path $run 'exports\pack'
$archiveResult=$archiveBrowser.ExportSelectedArchiveTo($archiveDestination)
Assert 'Archive export writes through the supplied exporter and reports its hash' ($archiveResult -ceq (Get-FileHash -LiteralPath (Join-Path $archiveDestination 'm.nsbmd') -Algorithm SHA256).Hash.ToLowerInvariant() -and (Test-Path -LiteralPath (Join-Path $archiveDestination 'm.nsbmd')))
Assert 'Archive export status names the identity and the result' ($archiveBrowser.StatusText -match 'pack\.chr' -and $archiveBrowser.StatusText -match $archiveResult)
$archiveBrowser.ArchiveExporter=[Func[string,string,string]]{param($path,$destination) throw 'destination already holds a member'}
Assert 'A refusing archive exporter is reported in the status instead of thrown' ($null -eq $archiveBrowser.ExportSelectedArchiveTo($archiveDestination) -and $archiveBrowser.StatusText -match 'archive export refused')
$archiveBrowser.SelectIndex($plainIndex)
Assert 'A file that is not a package is refused with the reason' ($null -eq $archiveBrowser.ExportSelectedArchiveTo((Join-Path $run 'exports\plain')) -and $archiveBrowser.StatusText -match 'is not an archive')
$bareArchive=[DqixAllFilesBrowser]::new(64)
$bareArchive.LoadFromRoot($root)
$bareArchive.SelectIndex($archiveIndex)
Assert 'Archive export reports itself unavailable when no exporter is wired in' ($null -eq $bareArchive.ExportSelectedArchiveTo((Join-Path $run 'exports\bare-archive')) -and $bareArchive.StatusText -match 'unavailable')


$memberView = [DqixArchiveMemberView]::new()
$memberView.Path = 'm.nsbmd'
$memberView.Description = '1748 bytes stored; BMD0: model "fixture", 1 node(s).'
$memberView.Data = [byte[]]@(66, 77, 68, 48, 0, 0, 0, 0)
$memberViews = [Collections.Generic.List[DqixArchiveMemberView]]::new()
$memberViews.Add($memberView)
$archiveBrowser.ArchiveMemberProvider = [Func[string, Collections.Generic.List[DqixArchiveMemberView]]] { param($path) $memberViews }
$archiveBrowser.ArchiveMemberExporter = [Func[string, DqixArchiveMemberView, string, string]] { param($path, $member, $destination) [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination)) | Out-Null; [IO.File]::WriteAllBytes($destination, $member.Data); (Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash.ToLowerInvariant() }
$archiveBrowser.SelectIndex($archiveIndex)
Assert 'A selected package fills the member list without extracting it' ($archiveBrowser.ArchiveMemberCount -eq 1 -and $archiveBrowser.SelectedArchiveMemberPath -ceq 'm.nsbmd')
Assert 'The member list shows the member interpretation in the status line' ($archiveBrowser.StatusText -match 'BMD0: model "fixture"')
$memberDestination = Join-Path $run 'exports\pack-members\m.nsbmd'
$memberExported = $archiveBrowser.ExportSelectedArchiveMember($memberDestination)
Assert 'The panel exports exactly one member and reports its hash' ($memberExported -ceq (Get-FileHash -LiteralPath $memberDestination -Algorithm SHA256).Hash.ToLowerInvariant())
$archiveBrowser.ArchiveMemberExporter = [Func[string, DqixArchiveMemberView, string, string]] { param($path, $member, $destination) throw 'destination already exists' }
Assert 'A refusing member exporter is reported in the status instead of thrown' ($null -eq $archiveBrowser.ExportSelectedArchiveMember($memberDestination) -and $archiveBrowser.StatusText -match 'member export refused')
$bareMemberBrowser = [DqixAllFilesBrowser]::new(64)
$bareMemberBrowser.ArchiveMemberProvider = [Func[string, Collections.Generic.List[DqixArchiveMemberView]]] { param($path) $memberViews }
$bareMemberBrowser.LoadFromRoot($root)
$bareMemberBrowser.SelectIndex($archiveIndex)
Assert 'Member export reports itself unavailable when no exporter is wired in' ($null -eq $bareMemberBrowser.ExportSelectedArchiveMember((Join-Path $run 'exports\bare-member')) -and $bareMemberBrowser.StatusText -match 'unavailable')

# Paging (B7 step 3): the retail catalog holds 154,147 files, so the list shows one page of the one
# filtered list at a time. The fixture holds 1,207 files, so every page edge is a real edge.
$pagingRoot = Join-Path $run 'paging'
for ($i = 0; $i -lt 1207; $i++) {
    $folder = Join-Path $pagingRoot ('f{0:D2}' -f ($i % 7))
    if (-not (Test-Path -LiteralPath $folder)) { [IO.Directory]::CreateDirectory($folder) | Out-Null }
    [IO.File]::WriteAllBytes((Join-Path $folder ('r{0:D4}.bin' -f $i)), [byte[]]@($i -band 255))
}
$paged = [DqixAllFilesBrowser]::new(64)
$paged.LoadFromRoot($pagingRoot)
Assert 'The catalog pages the one filtered list instead of filling it' ($paged.VisibleCount -eq 1207 -and $paged.RowsOnPage -eq 500 -and $paged.PageCount -eq 3)
Assert 'The header names the visible run and the total' ($paged.PageText.StartsWith('1-500 of 1207 (page 1 of 3)'))
$firstPage = $paged.PageIdentities
$paged.NextPage()
$secondPage = $paged.PageIdentities
Assert 'Two pages show different rows' ($secondPage.Count -eq 500 -and $firstPage[0] -ne $secondPage[0] -and $firstPage[499] -ne $secondPage[499])
Assert 'The header follows the page' ($paged.PageText.StartsWith('501-1000 of 1207 (page 2 of 3)'))
$paged.LastPage()
Assert 'The last page is short and says so' ($paged.RowsOnPage -eq 207 -and $paged.PageText.StartsWith('1001-1207 of 1207 (page 3 of 3)'))
$paged.SelectIndex(1200)
Assert 'Selecting a row on the last page shows that row in the status line' ($paged.SelectedRelativePath -ceq $paged.Identities[1200] -and $paged.StatusText.StartsWith($paged.Identities[1200]))
$paged.SearchText = 'r0001'
Assert 'A filter resets the page and shrinks the count' ($paged.VisibleCount -eq 1 -and $paged.PageIndex -eq 0 -and $paged.PageCount -eq 1 -and $paged.RowsOnPage -eq 1)
Assert 'A filter that leaves one page has one page' ($paged.PageIndex -eq 0 -and $paged.PageCount -eq 1)
$paged.NextPage()
Assert 'A filter that leaves one page cannot move past it' ($paged.PageIndex -eq 0 -and $paged.PageText.StartsWith('1-1 of 1'))

# Jump by identity (B7 step 4): a resource is selected from its full relative path, and a path the
# catalog does not hold is refused.
$paged.GoToPage(0)
$paged.SearchText = ''
$deep = $paged.Identities[750]
$paged.Reveal($deep)
Assert 'A jump by identity moves to the page that holds the row and selects it' ($paged.PageIndex -eq 1 -and $paged.SelectedRelativePath -ceq $deep)
$paged.SearchText = 'r0001'
$paged.Reveal($deep)
Assert 'A jump widens a filter that was hiding the row instead of failing' ($paged.SearchText -eq '' -and $paged.VisibleCount -eq 1207 -and $paged.SelectedRelativePath -ceq $deep)
$before = $paged.SelectedRelativePath
$refused = try { $paged.Reveal('absent\nothing.bin'); $false } catch { $_.Exception.Message -match 'No catalog resource has the identity' }
Assert 'A path the catalog does not hold is refused with a reason' ($refused -and $paged.SelectedRelativePath -ceq $before)
$blankRefused = try { $paged.Reveal(''); $false } catch { $true }
Assert 'An empty identity is refused' $blankRefused
# The wide version-4 sprite approval is a closed set: it answers yes only for a hash it holds, so a
# wide part in any other file keeps the reader's refusal.
Assert 'The sprite layout approval covers 49 distinct files' ([DqixSpriteLayoutApproval]::Count -eq 49)
Assert 'A reviewed quiz sprite hash is approved' ([DqixSpriteLayoutApproval]::Approves('18dd7c2c971423db8d5eb6b655fe6a1c7dcdf805ce83e42b0ae04d6a8a06e428'))
Assert 'An unrelated hash is not approved' (-not [DqixSpriteLayoutApproval]::Approves('0000000000000000000000000000000000000000000000000000000000000000'))
Assert 'An empty hash is not approved' (-not [DqixSpriteLayoutApproval]::Approves(''))
Assert 'A null hash is not approved' (-not [DqixSpriteLayoutApproval]::Approves($null))
# A packed texture, byte for byte the head of B01M05T1.nsbtx (17,269 bytes on disk): the LZ10 header
# names 34,764 bytes, the two opening literal groups spell BTX0 and repeat 34,764 as the BTX0 size.
$lz=New-Object byte[] 24
$lz[0]=0x10; $lz[1]=0xCC; $lz[2]=0x87; $lz[3]=0x00
$lz[5]=0x42; $lz[6]=0x54; $lz[7]=0x58; $lz[8]=0x30
$lz[9]=0xFF; $lz[10]=0xFE
$lz[11]=0x01
$lz[14]=0xCC; $lz[15]=0x87
$lz[18]=0x10; $lz[20]=0x01
$packed=[DqixStructureCheck]::Check('texture','x.nsbtx',$lz,17269)
Assert 'A packed BTX0 is read from its wrapper and its own size word' ($packed.StartsWith('decoded: LZ10 wrapper, 34764 bytes of BTX0 from 17269 on disk'))
$mismatch=$lz.Clone(); $mismatch[15]=0x86
Assert 'A wrapper whose inner size disagrees is refused' ([DqixStructureCheck]::Check('texture','x.nsbtx',$mismatch,17269) -match 'the BTX0 inside declares 34508 bytes, the wrapper 34764')
$notBtx=$lz.Clone(); $notBtx[6]=0x55
Assert 'A wrapper whose payload is not BTX0 is refused' ([DqixStructureCheck]::Check('texture','x.nsbtx',$notBtx,17269) -match 'the payload at 5 is not BTX0')
Assert 'A packed file longer than its declared size is refused' ([DqixStructureCheck]::Check('texture','x.nsbtx',$lz,40000) -match 'does not exceed the packed length 40000')
$compressedFlag=$lz.Clone(); $compressedFlag[4]=0xFF
Assert 'A packed file whose first group is compressed keeps the wrapper verdict' ([DqixStructureCheck]::Check('texture','x.nsbtx',$compressedFlag,17269).StartsWith('wrapped: LZ10 wrapper'))
Write-Host "$($checks.Count) all-files assertions passed. Artifacts: $run"
if($ownTestRoot){Clear-DqixTestRun -Path $TestRoot -Quiet}
