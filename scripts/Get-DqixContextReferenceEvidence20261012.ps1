[CmdletBinding()]
param(
    [string]$RomRoot,
    [string]$Workspace,
    [string]$ResearchDirectory,
    [string]$OutputPath
)
# [CmdletBinding()] leaves $PSScriptRoot empty in param() defaults under -File.
if(!$Workspace){$Workspace = (Split-Path -Parent $PSScriptRoot)}
if(!$RomRoot){$RomRoot=(Join-Path $Workspace 'UNPACKED')}
if(!$ResearchDirectory){$ResearchDirectory=(Join-Path $Workspace 'TEXTURE_LIBRARY_V2.work\context-refinement-20261012\research')}
if(!$OutputPath){$OutputPath=(Join-Path $Workspace 'TEXTURE_LIBRARY_V2.work\context-refinement-20261012\evidence\public-reference-hashes.json')}
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $OutputPath) { throw 'Reference-hash output must be fresh.' }
$pin='cfa6f3853d38bec8283798dde99c1dc13ead5c13'
$wikiPin='35ff9d3ef01aa51256568e4b4e45460b9ab316d8'
$tree=Get-Content -LiteralPath "$ResearchDirectory\public-tree.json" -Raw | ConvertFrom-Json
$wikiTree=Get-Content -LiteralPath "$ResearchDirectory\public-wiki-tree.json" -Raw | ConvertFrom-Json
if ($tree.sha -ne $pin -or $tree.truncated -or $wikiTree.sha -ne $wikiPin -or $wikiTree.truncated) { throw 'Reference tree is incomplete or unpinned.' }
function Get-BlobHash([string]$Path) {
    $bytes=[IO.File]::ReadAllBytes($Path)
    $prefix=[Text.Encoding]::ASCII.GetBytes("blob $($bytes.Length)`0")
    $sha=[Security.Cryptography.SHA1]::Create()
    try {
        $null=$sha.TransformBlock($prefix,0,$prefix.Length,$null,0)
        $null=$sha.TransformFinalBlock($bytes,0,$bytes.Length)
        return [BitConverter]::ToString($sha.Hash).Replace('-','').ToLowerInvariant()
    }
    finally { $sha.Dispose() }
}
$references=[Collections.Generic.List[object]]::new()
$specs=@(
    @{Repository='ZevyaDev/dqix-decomp'; Commit=$pin; Tree=$tree; Root="$ResearchDirectory\dqix-decomp-$pin"; Paths=@(
        'src/Resource/Script.cpp','src/Combat/Main/RegisterNode02064d48.cpp',
        'src/Combat/Overlay_17/func_ov017_021a2c14.cpp','src/Combat/Main/func_0203fd5c.cpp',
        'src/Combat/Main/func_0205308c.cpp','src/Combat/Main/LoadEightEntriesFromTable.cpp',
        'src/Combat/Overlay_0/func_ov000_02166a94.cpp','src/Combat/Main/LoadObjectResourceFiles02039f04.cpp',
        'config/usa/arm9/symbols.txt','config/usa/arm9/relocs.txt',
        'config/usa/arm9/overlays/ov000/symbols.txt','config/usa/arm9/overlays/ov000/relocs.txt',
        'config/usa/arm9/overlays/ov017/symbols.txt','config/usa/arm9/overlays/ov017/relocs.txt'
    )},
    @{Repository='DQIX/wiki'; Commit=$wikiPin; Tree=$wikiTree; Root=$ResearchDirectory; Paths=@(
        'Area-Cast.md','Tagged-Data-Table.md','Sprites.md','Pac.md','Party-Tricks.md'
    )}
)
foreach ($spec in $specs) {
    foreach ($path in $spec.Paths) {
        $entries=@($spec.Tree.tree | Where-Object path -ceq $path)
        if ($entries.Count -ne 1 -or $entries[0].type -ne 'blob') { throw "Unverified public reference tree path: $path" }
        $local=Join-Path $spec.Root $path.Replace('/','\')
        $blobHash=Get-BlobHash $local
        if ($blobHash -cne $entries[0].sha) { throw "Public reference bytes differ from pinned Git blob: $path" }
        $references.Add([pscustomobject]@{
            Repository=$spec.Repository; Commit=$spec.Commit; Path=$path; GitBlobSHA1=$blobHash
            SHA256=(Get-FileHash -LiteralPath $local -Algorithm SHA256).Hash.ToLowerInvariant()
            PublicURL="https://github.com/$($spec.Repository)/blob/$($spec.Commit)/$path"
        })
    }
}
[ordered]@{
    SchemaVersion=1; Status='Verified'; References=@($references.ToArray())
    DecompCommit=$pin; WikiCommit=$wikiPin; PublicationPerformed=$false
    Verification='Every retained reference exactly matches its immutable public Git tree blob hash. Hashing is local; no private data is transmitted.'
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $OutputPath -Encoding UTF8
Write-Host "Verified $($references.Count) exact public reference blobs against pinned trees."
