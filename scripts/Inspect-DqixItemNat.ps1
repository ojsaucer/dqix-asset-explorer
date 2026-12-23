[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$ArchivePath,
    [string]$MemberName='itemdt_en.nat',
    [Parameter(Mandatory=$true)][string]$OutputPath
)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Add-Type -Path @((Join-Path $root 'src\DqixDesktop\Containers\DqixGpcVerifier.cs'),(Join-Path $root 'src\DqixDesktop\Export\DqixExportRules.cs')) -ReferencedAssemblies @('System.Core')

if(!(Test-Path -LiteralPath $ArchivePath -PathType Leaf)){throw "Archive not found: $ArchivePath"}
$archive=[DqixGpcVerifier]::Read([IO.File]::ReadAllBytes($ArchivePath))
$member=@($archive.Members|Where-Object Name -eq $MemberName)
if($member.Count -ne 1){throw "Expected one NAT member named $MemberName; found $($member.Count)."}
$data=$member[0].Data
$headerBytes=0x3c; $stride=0x20
if($data.Length -lt $headerBytes -or (($data.Length-$headerBytes) % $stride) -ne 0){throw 'NAT does not match the inferred header/record geometry.'}
$count=[int](($data.Length-$headerBytes)/$stride)
$rows=[Collections.Generic.List[object]]::new()
for($i=0;$i -lt $count;$i++){
    $offset=$headerBytes+($i*$stride); $words=@()
    for($w=0;$w -lt 8;$w++){ $words += [BitConverter]::ToUInt32($data,$offset+($w*4)) }
    # Decomp evidence: GetField0x18Short reads the key at +0x18 on the parsed
    # Element object; raw NAT records still require correlation before that
    # offset is promoted to a semantic item key.
    $packed=$words[2]
    $key16=[int]($words[6] -band 0xffff); if($key16 -ge 0x8000){$key16-=0x10000}
    $rows.Add([ordered]@{schemaVersion=1;recordIndex=$i;byteOffset=('0x{0:x}' -f $offset);words=$words;candidateKeyAtPlus0x18=$key16;candidateCategory=($packed -band 0xf);candidateKind=(($packed -shr 4) -band 0x1f);provenance='extracted';confidence='structural';fieldSemantics='raw-offsets-uncorrelated;category-kind-structural-candidate'})
}
$report=[ordered]@{
    schemaVersion=1
    archive=[IO.Path]::GetFileName($ArchivePath)
    archiveSHA256=(Get-FileHash -LiteralPath $ArchivePath -Algorithm SHA256).Hash.ToLowerInvariant()
    member=$MemberName
    memberBytes=$data.Length
    memberSHA256=(-join ([Security.Cryptography.SHA256]::Create().ComputeHash($data)|ForEach-Object ToString x2))
    headerBytes=$headerBytes
    recordStride=$stride
    recordCount=$count
    records=$rows
}
$dir=Split-Path -Parent $OutputPath
if($dir -and !(Test-Path -LiteralPath $dir)){New-Item -ItemType Directory -Path $dir -Force|Out-Null}
$report|ConvertTo-Json -Depth 8|Set-Content -LiteralPath $OutputPath -Encoding UTF8
Write-Host "Wrote $count structural NAT records: $OutputPath"
