# Shared local-path guards for producers and release tooling. Never deletes inputs.
if (!('DqixPreparationFiles' -as [type])) {
    Add-Type -Path "$PSScriptRoot\..\src\DqixDesktop\Preparation\DqixPreparationFiles.cs" -ReferencedAssemblies System.Core
}
if ([DqixPreparationFiles]::Version -cne 'dqix-preparation-files-1') { throw 'Start in a fresh PowerShell process to load current path guards.' }
function Get-DqixLocalPath([string]$Path) {
    return [DqixPreparationFiles]::LocalPath($Path)
}
function Test-DqixInside([string]$Path, [string]$Root) {
    $p = [IO.Path]::GetFullPath($Path).TrimEnd('\')
    $r = [IO.Path]::GetFullPath($Root).TrimEnd('\')
    return $p.Equals($r, [StringComparison]::OrdinalIgnoreCase) -or $p.StartsWith($r + '\', [StringComparison]::OrdinalIgnoreCase)
}
function Assert-DqixFreshOutput([string]$Path, [string[]]$ProtectedRoots = @()) {
    $full = Get-DqixLocalPath $Path
    if ($full.TrimEnd('\').Length -le 3 -or (Test-Path -LiteralPath $full)) { throw "Output must be a fresh dedicated directory: $full" }
    foreach ($root in $ProtectedRoots) {
        $r = Get-DqixLocalPath $root
        if ((Test-DqixInside $full $r) -or (Test-DqixInside $r $full)) { throw "Output overlaps protected inputs: $root" }
    }
    return $full
}
