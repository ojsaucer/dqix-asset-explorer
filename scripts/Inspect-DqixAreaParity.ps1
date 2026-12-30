[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$InputJson,
    [Parameter(Mandatory=$true)][string]$Workspace,
    [string]$OutputJson,
    [string]$TablePath
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$source = (Resolve-Path -LiteralPath $InputJson).Path
$document = Get-Content -LiteralPath $source -Raw -Encoding UTF8 | ConvertFrom-Json
$build = (Resolve-Path -LiteralPath $Workspace).Path
$manifestPath = Join-Path $build 'TEXTURE_EXPORT\files.csv'
$manifest = @(Import-Csv -LiteralPath $manifestPath | Where-Object {
    $_.Status -eq 'nitro-input' -and $_.Parent -and $_.Signature -in @('BMD0','BTX0','BTP0') -and
    $_.Extension.ToLowerInvariant() -in @('.nsbmd','.nsbtx','.nsbtp')
})
Add-Type -AssemblyName System.Drawing
Add-Type -Path (Join-Path $PSScriptRoot '..\src\DqixDesktop\Graphics\DqixTextureEvidence.cs') -ReferencedAssemblies System.Drawing
$texturesByArea = @{}
foreach ($areaCode in @($document.areaCodes)) {
    $textureMap = @{}
    foreach ($record in @($manifest | Where-Object {
        $_.Source -match ('^data\\map\\' + [regex]::Escape([string]$areaCode) + '[^\\>.]*\.(?:ambl|amdj|mse) > ')
    })) {
        $path = if ([IO.Path]::IsPathRooted([string]$record.Path)) { [string]$record.Path } else { Join-Path $build $record.Path }
        if (!(Test-Path -LiteralPath $path -PathType Leaf) -or $record.Extension.ToLowerInvariant() -notin @('.nsbmd','.nsbtx')) { continue }
        try {
            $resource = [DqixTextureEvidence]::Read($path)
            $sourceParts = @(([string]$record.Source -split ' > ') | Where-Object { $_ })
            $memberName = if ($sourceParts.Count -gt 1) { [string]$sourceParts[$sourceParts.Count - 2] } else { [string]$sourceParts[0] }
            foreach ($texture in $resource.Textures) {
                $name = [DqixTextureEvidence]::ReadTrimmedName($texture.NameBytes)
                if (!$name) { continue }
                if (!$textureMap.ContainsKey($name)) { $textureMap[$name] = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase) }
                [void]$textureMap[$name].Add($memberName)
            }
        } catch { }
    }
    $texturesByArea[[string]$areaCode] = $textureMap
}
$membersByArea = @{}
foreach ($areaCode in @($document.areaCodes)) {
    $memberFiles = @($manifest | Where-Object {
        $_.Source -match '^data\\map\\([A-Z0-9]{3})[^\\>.]*\.(?:ambl|amdj|mse) > ' -and $Matches[1] -ieq [string]$areaCode
    } | ForEach-Object {
        $path = if ([IO.Path]::IsPathRooted([string]$_.Path)) { [string]$_.Path } else { Join-Path $build $_.Path }
        if (Test-Path -LiteralPath $path -PathType Leaf) { Get-Item -LiteralPath $path }
    } | Sort-Object FullName -Unique)
    $members = [Collections.Generic.List[object]]::new()
    for ($i = 0; $i -lt $memberFiles.Count; $i++) {
        $members.Add([ordered]@{
            inputName = ('{0:D5}_{1}' -f ($i + 1), $memberFiles[$i].Name)
            fullPath = $memberFiles[$i].FullName
        })
    }
    $membersByArea[[string]$areaCode] = $members.ToArray()
}
$rows = foreach ($context in @($document.contexts)) {
    $pixelDifferences = @($context.parity.pixelComparisons | Where-Object { !$_.equal })
    $textureMap = $texturesByArea[[string]$context.area]
    $memberCounts = @{}
    $unmappedMissing = [Collections.Generic.List[string]]::new()
    foreach ($missingName in @($context.parity.missingFromNative)) {
        $stem = [IO.Path]::GetFileNameWithoutExtension([string]$missingName)
        if ($textureMap.ContainsKey($stem)) {
            foreach ($memberName in $textureMap[$stem]) {
                if (!$memberCounts.ContainsKey($memberName)) { $memberCounts[$memberName] = 0 }
                $memberCounts[$memberName]++
            }
        } else { $unmappedMissing.Add([string]$missingName) }
    }
    $memberRows = @($memberCounts.Keys | Sort-Object { -$memberCounts[$_] }, { $_ } | ForEach-Object {
        [ordered]@{ memberName = [string]$_; missingPngNameMatches = [int]$memberCounts[$_] }
    })
    [ordered]@{
        area = [string]$context.area
        sourceFiles = @($context.sourceFiles)
        apiculaPngs = [int]$context.apicula.pngCount
        nativePngs = [int]$context.native.pngCount
        matchedPngs = [int]$context.parity.matched
        missingFromNative = @($context.parity.missingFromNative)
        extraInNative = @($context.parity.extraInNative)
        pixelDifferentPngs = $pixelDifferences.Count
        firstMissingPngNames = @($context.parity.missingFromNative | Select-Object -First 8)
        missingPngNamesWithoutNativeTextureRecord = @($unmappedMissing)
        sourceMembersMatchingMissingNames = @($memberRows)
        firstExtraPngNames = @($context.parity.extraInNative | Select-Object -First 8)
        pixelDifferences = @($pixelDifferences | ForEach-Object {
            [ordered]@{ name = [string]$_.name; differingPixels = [int]$_.differentPixels; dimensions = [string]$_.dimensions }
        })
        unresolvedReferences = @($context.native.unresolvedReferences)
        firstUnresolvedReferences = @($context.native.unresolvedReferences | Select-Object -First 8)
        parseErrors = @($context.native.parseErrors)
        firstParseErrors = @($context.native.parseErrors | Select-Object -First 4)
        firstParseMemberSources = @($context.native.parseErrors | Select-Object -First 4 | ForEach-Object {
            $match = [regex]::Match([string]$_, '^(\d{5}_[^:]+):')
            if ($match.Success) {
                $member = @($membersByArea[[string]$context.area] | Where-Object { $_.inputName -ceq $match.Groups[1].Value } | Select-Object -First 1)
                if ($member.Count -gt 0) { $member[0].fullPath } else { 'unresolved input alias: ' + $match.Groups[1].Value }
            } else { [string]$_ }
        })
        error = [string]$context.error
    }
}
$result = [ordered]@{
    source = $source
    contexts = [int]$document.contextCount
    exactContexts = [int]$document.nativePixelEqualContexts
    differentContexts = [int]$document.nativePixelDifferentContexts
    apiculaMilliseconds = [long]$document.apiculaTotalMilliseconds
    nativeMilliseconds = [long]$document.nativeTotalMilliseconds
    peakTempBytesObserved = [long]$document.peakTempBytesObserved
    areas = @($rows)
}
if ($OutputJson) {
    $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $OutputJson -Encoding UTF8
} else {
    $result | ConvertTo-Json -Depth 8
}
$table = [Collections.Generic.List[string]]::new()
$table.Add('area,apicula_pngs,native_pngs,differing_pngs,member_name,member_name_matches,first_missing_names,unresolved_refs,parse_errors,classification')
foreach ($area in @($rows | Where-Object { $_.missingFromNative.Count -gt 0 -or $_.extraInNative.Count -gt 0 -or $_.pixelDifferentPngs -gt 0 })) {
    $differenceCount = @($area.missingFromNative).Count + @($area.extraInNative).Count + [int]$area.pixelDifferentPngs
    $classification = if (@($area.parseErrors).Count -gt 0) {
        'native parse rejection plus unresolved texture/palette references'
    } elseif ([int]$area.unresolvedReferences.Count -gt 0) {
        'native unresolved texture/palette binding; matched PNG pixels are equal'
    } else {
        'Apicula --more-textures emitted names absent from native; matched PNG pixels are equal'
    }
    $names = (@($area.firstMissingPngNames | Select-Object -First 3) -join '|')
    $unresolved = (@($area.firstUnresolvedReferences | Select-Object -First 2) -join '|')
    $member = if (@($area.sourceMembersMatchingMissingNames).Count -gt 0) { $area.sourceMembersMatchingMissingNames[0].memberName } else { '(no matching native texture record; likely --more-textures extra)' }
    $memberCount = if (@($area.sourceMembersMatchingMissingNames).Count -gt 0) { $area.sourceMembersMatchingMissingNames[0].missingPngNameMatches } else { 0 }
    $table.Add(('{0},{1},{2},{3},"{4}",{5},"{6}",{7},{8},{9}' -f $area.area,$area.apiculaPngs,$area.nativePngs,$differenceCount,$member,$memberCount,$names,$area.unresolvedReferences.Count,$area.parseErrors.Count,$classification))
}
if ($TablePath) { $table | Set-Content -LiteralPath $TablePath -Encoding UTF8 }
$table
