[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string[]]$ArchivePath,
    [Parameter(Mandatory=$true)][string]$OutputRoot,
    [string]$ApiculaPath
)
$ErrorActionPreference='Continue'
$root=Split-Path -Parent $PSScriptRoot
if([String]::IsNullOrEmpty($ApiculaPath)){ $ApiculaPath=Join-Path $root 'apicula-latest-windows\apicula.exe' }
Add-Type -Path @((Join-Path $root 'src\DqixDesktop\Containers\DqixGpcVerifier.cs'),(Join-Path $root 'src\DqixDesktop\Export\DqixExportRules.cs')) -ReferencedAssemblies @('System.Core')
if(!(Test-Path -LiteralPath $ApiculaPath)){throw "Apicula not found: $ApiculaPath"}
New-Item -ItemType Directory -Path $OutputRoot -Force|Out-Null
$membersRoot=Join-Path $OutputRoot 'members';$daeRoot=Join-Path $OutputRoot 'dae';New-Item $membersRoot,$daeRoot -ItemType Directory -Force|Out-Null
$manifest=[Collections.Generic.List[object]]::new();$log=Join-Path $OutputRoot 'conversion.log'
$archivePaths=@();foreach($value in $ArchivePath){$archivePaths+=($value -split ',')|?{$_ -and (Test-Path -LiteralPath $_ -PathType Leaf)}}
if($archivePaths.Count -eq 0){throw 'No valid archive paths were supplied.'}
foreach($archivePath in $archivePaths){
    $archiveBytes=[IO.File]::ReadAllBytes($archivePath);$archive=[DqixGpcVerifier]::Read($archiveBytes);$archiveHash=(Get-FileHash $archivePath -Algorithm SHA256).Hash.ToLowerInvariant()
    foreach($member in @($archive.Members|Where-Object Name -match '\.nsbmd$')){
        $safe=($member.Name -replace '[^A-Za-z0-9_.-]','_');$src=Join-Path $membersRoot ($archiveHash.Substring(0,16)+'-'+$safe);$out=Join-Path $daeRoot ($archiveHash.Substring(0,16)+'-'+($safe -replace '\.nsbmd$',''))
        $memberHash=(-join ([Security.Cryptography.SHA256]::Create().ComputeHash($member.Data)|ForEach-Object ToString x2));$status='failed';$conversionError=''
        try{
            if(!(Test-Path $src)){[IO.File]::WriteAllBytes($src,$member.Data)}
            $exit=0
            if(!(Test-Path $out)){& $ApiculaPath convert $src -o $out --overwrite > $null 2>&1; $exit=$LASTEXITCODE}
            else { $exit=0 }
            if($exit -eq 0 -and (Get-ChildItem $out -Filter '*.dae' -File -ErrorAction SilentlyContinue)){ $status='converted' } else {$conversionError="Apicula exit $exit"}
        }catch{ $conversionError=$_.Exception.Message }
        $manifest.Add([ordered]@{schemaVersion=1;archive=[IO.Path]::GetFileName($archivePath);archiveSHA256=$archiveHash;memberName=$member.Name;memberSHA256=$memberHash;memberBytes=$member.Data.Length;sourcePath=$src;outputDirectory=$out;status=$status;error=$conversionError;semanticStatus='unknown';skeletonStatus='unknown';provenance='measured-converter-pass'})
        if($manifest.Count % 25 -eq 0){Write-Host "Processed $($manifest.Count) BMD members"}
    }
}
$manifestPath=Join-Path $OutputRoot 'manifest.json';$manifest|ConvertTo-Json -Depth 8|Set-Content $manifestPath -Encoding UTF8;Write-Host "Wrote $($manifest.Count) model rows: $manifestPath"
