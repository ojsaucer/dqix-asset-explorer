function Resolve-DqixWorkspaceSourcePath {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory = $true)][string]$Workspace,
        [Parameter(Mandatory = $true)][string]$SourcePath
    )

    if ([string]::IsNullOrWhiteSpace($SourcePath)) { throw 'Workspace source path is empty.' }
    $root = [IO.Path]::GetFullPath($Workspace).TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
    $full = if ([IO.Path]::IsPathRooted($SourcePath)) {
        [IO.Path]::GetFullPath($SourcePath)
    } else {
        [IO.Path]::GetFullPath((Join-Path $root ($SourcePath -replace '/', [IO.Path]::DirectorySeparatorChar)))
    }
    $prefix = $root + [IO.Path]::DirectorySeparatorChar
    if (!$full.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Workspace source path escapes the workspace: $SourcePath"
    }
    if (!(Test-Path -LiteralPath $full -PathType Leaf)) {
        throw "Workspace source file is missing: $SourcePath"
    }
    return $full
}
