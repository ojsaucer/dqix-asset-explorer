[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
. (Join-Path $repo 'DqixPreparationCache.ps1')

function HashText([string]$Text) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Text)))).Replace('-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}

$run = Join-Path $env:TEMP ('dqix-orphan-repro-' + [Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
try {
    $decoders = @{ texture = 'd-texture-1' }
    $processors = @{ texture = 'p-texture-1' }
    $id = [DqixIncrementalResourceIdentity]::Build('texture', 'data/foo.narc', 'member[0000]')
    $processor = {
        param($input)
        $d = $input.Resource
        $out = New-Object DqixResourceOutput
        $artifact = New-Object DqixResourceArtifact
        $artifact.Path = 'artifact.bin'
        [IO.File]::WriteAllText((Join-Path $input.OutputDirectory 'artifact.bin'), ('texture|' + $d.ContentSHA256))
        $out.Artifacts.Add($artifact)
        return $out
    }
    function Invoke-ReproRun([string]$Root, [string]$Content) {
        $store = New-DqixResourceStore -Root $Root
        $descriptor = New-DqixResourceDescriptor -Kind 'texture' -SourcePath 'data/foo.narc' -ContainerChain 'member[0000]' -ContentSHA256 (HashText $Content) -Bytes $Content.Length
        return Invoke-DqixIncrementalResourcePreparation -Store $store -Resources @($descriptor) -DecoderVersions $decoders -ProcessorVersions $processors -Processor $processor
    }
    function Get-ArtifactHash([string]$Root) {
        $manifest = Get-Content -LiteralPath (Join-Path $Root 'resource-manifest.json') -Raw -Encoding UTF8 | ConvertFrom-Json
        return [string]@($manifest.Records)[0].Artifacts[0].SHA256
    }
    $incRoot = Join-Path $run 'incremental'
    $cleanRoot = Join-Path $run 'clean'
    $null = Invoke-ReproRun $incRoot 'texture-v1'
    $v1Hash = Get-ArtifactHash $incRoot
    $v1Path = Join-Path (Join-Path $incRoot 'objects') $v1Hash
    $null = Invoke-ReproRun $incRoot 'texture-v2'
    $v2Hash = Get-ArtifactHash $incRoot
    $v2Path = Join-Path (Join-Path $incRoot 'objects') $v2Hash
    $null = Invoke-ReproRun $cleanRoot 'texture-v2'
    $manifestText = [IO.File]::ReadAllText((Join-Path $incRoot 'resource-manifest.json'), [Text.Encoding]::UTF8)
    $oldReferences = ([regex]::Matches($manifestText, [regex]::Escape($v1Hash))).Count
    $incObjects = @(Get-ChildItem -LiteralPath (Join-Path $incRoot 'objects') -File | ForEach-Object { $_.Name } | Sort-Object)
    $cleanObjects = @(Get-ChildItem -LiteralPath (Join-Path $cleanRoot 'objects') -File | ForEach-Object { $_.Name } | Sort-Object)
    $orphan = Test-Path -LiteralPath $v1Path -PathType Leaf
    Write-Output 'ROM-free resource store orphan reproduction'
    Write-Output ('store root: ' + $incRoot)
    Write-Output ('v1 object: ' + $v1Hash)
    Write-Output ('v2 object: ' + $v2Hash)
    Write-Output ('v2 object exists: ' + (Test-Path -LiteralPath $v2Path -PathType Leaf))
    Write-Output ('old v1 object exists after reprocess: ' + $orphan)
    Write-Output ('references to old v1 object in committed manifest: ' + $oldReferences)
    Write-Output ('incremental objects count: ' + $incObjects.Count)
    Write-Output ('clean build objects count: ' + $cleanObjects.Count)
    Write-Output ('incremental-only objects: ' + (@($incObjects | Where-Object { $cleanObjects -notcontains $_ }) -join ', '))
    Write-Output ('ORPHAN_REPRODUCED: ' + ($orphan -and $oldReferences -eq 0 -and $incObjects.Count -eq ($cleanObjects.Count + 1)))
} finally {
    if (Test-Path -LiteralPath $run) { Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue }
}
