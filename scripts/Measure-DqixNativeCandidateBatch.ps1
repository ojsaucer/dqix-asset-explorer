[CmdletBinding()]
param(
    [Parameter(Mandatory=$true)][string]$Workspace,
    [Parameter(Mandatory=$true)][string]$ApiculaPath,
    [Parameter(Mandatory=$true)][string]$OutputJson,
    [ValidateRange(200,2000)][int]$ContextCount = 200,
    [string]$ContextNamesPath = '',
    [string[]]$AreaCodes = @(),
    [ValidateRange(100,500)][int]$TempBudgetMb = 500,
    [string]$TempRoot = (Join-Path ([IO.Path]::GetTempPath()) ('dqix-native-candidate-batch-' + [Guid]::NewGuid().ToString('N')))
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (!(Test-Path -LiteralPath $Workspace -PathType Container)) { throw "Workspace does not exist: $Workspace" }
if (!(Test-Path -LiteralPath $ApiculaPath -PathType Leaf)) { throw "Apicula does not exist: $ApiculaPath" }
$assetsRoot = Join-Path $Workspace 'TEXTURE_EXPORT\assets'
if (!(Test-Path -LiteralPath $assetsRoot -PathType Container)) { throw "Workspace has no TEXTURE_EXPORT/assets: $assetsRoot" }
Add-Type -AssemblyName System.Drawing
Add-Type -Path (Join-Path $PSScriptRoot '..\src\DqixDesktop\Graphics\DqixTextureEvidence.cs') -ReferencedAssemblies System.Drawing
Add-Type -Path (Join-Path $PSScriptRoot '..\src\DqixDesktop\Preparation\DqixNativeNitroPatternReader.cs')
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
public sealed class DqixPixelComparison
{
    public bool Equal;
    public string Dimensions;
    public int DifferentPixels;
}
public static class DqixPixelCompare
{
    public static DqixPixelComparison Compare(string leftPath, string rightPath)
    {
        using (Bitmap left = new Bitmap(leftPath))
        using (Bitmap right = new Bitmap(rightPath))
        {
            if (left.Width != right.Width || left.Height != right.Height)
                return new DqixPixelComparison { Equal = false, Dimensions = left.Width + "x" + left.Height + " vs " + right.Width + "x" + right.Height };
            Rectangle rect = new Rectangle(0, 0, left.Width, left.Height);
            BitmapData a = left.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            BitmapData b = right.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            int different = 0;
            try
            {
                byte[] ar = new byte[left.Width * 4], br = new byte[right.Width * 4];
                for (int y = 0; y < left.Height; y++)
                {
                    Marshal.Copy(IntPtr.Add(a.Scan0, y * a.Stride), ar, 0, ar.Length);
                    Marshal.Copy(IntPtr.Add(b.Scan0, y * b.Stride), br, 0, br.Length);
                    for (int x = 0; x < ar.Length; x += 4)
                        if (ar[x] != br[x] || ar[x + 1] != br[x + 1] || ar[x + 2] != br[x + 2] || ar[x + 3] != br[x + 3]) different++;
                }
            }
            finally { left.UnlockBits(a); right.UnlockBits(b); }
            return new DqixPixelComparison { Equal = different == 0, Dimensions = left.Width + "x" + left.Height, DifferentPixels = different };
        }
    }
}
'@

function Hash-File([string]$Path) {
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}
function Read-Context([IO.FileInfo[]]$Files) {
    $textures = [Collections.Generic.List[object]]::new()
    $palettes = [Collections.Generic.List[object]]::new()
    $refs = [Collections.Generic.List[object]]::new()
    $errors = [Collections.Generic.List[string]]::new()
    $modelCount = 0
    $patternCount = 0
    $bindingCount = 0
    foreach ($file in $Files) {
      try {
        $ext = $file.Extension.ToLowerInvariant()
        if ($ext -in '.nsbmd','.nsbtx') {
            $res = [DqixTextureEvidence]::Read($file.FullName)
            foreach ($texture in $res.Textures) { $textures.Add([pscustomobject]@{Data=$texture;Source=$file.FullName}) }
            foreach ($palette in $res.Palettes) { $palettes.Add([pscustomobject]@{Data=$palette;Source=$file.FullName}) }
            if ($ext -eq '.nsbmd') {
                $modelCount++
                foreach ($binding in [DqixTextureEvidence]::ReadStaticMaterialBindings($file.FullName)) {
                    if ($binding.Reason) { continue }
                    $tn = [DqixTextureEvidence]::ReadTrimmedName($binding.TextureNameBytes)
                    $pn = [DqixTextureEvidence]::ReadTrimmedName($binding.PaletteNameBytes)
                    if (!$tn) { continue }
                    $refs.Add([pscustomobject]@{Texture=$tn;Palette=$pn;Kind='static';Material=$binding.MaterialIndex;Source=$file.FullName})
                    $bindingCount++
                }
            }
        } elseif ($ext -eq '.nsbtp') {
            $patterns = @([Dqix.Preparation.DqixNativeNitroPatternReader]::Read([IO.File]::ReadAllBytes($file.FullName)))
            foreach ($pattern in $patterns) {
                $patternCount++
                $refs.Add([pscustomobject]@{Texture=$pattern.Texture;Palette=$pattern.Palette;Kind='pattern';Material=$pattern.Material;Source=$file.FullName})
            }
        }
      } catch { $errors.Add($file.Name + ': ' + $_.Exception.Message) }
    }
    return [pscustomobject]@{Files=$Files;Textures=$textures;Palettes=$palettes;References=$refs;ModelCount=$modelCount;PatternCount=$patternCount;BindingCount=$bindingCount;Errors=$errors}
}
function Save-NativeTextures($Context, [string]$Out) {
    [IO.Directory]::CreateDirectory($Out) | Out-Null
    $emitted = @{}
    $emittedResources = @{}
    $unresolved = [Collections.Generic.List[string]]::new()
    foreach ($reference in $Context.References) {
        $ts = @($Context.Textures | Where-Object { [DqixTextureEvidence]::ReadTrimmedName($_.Data.NameBytes) -ceq $reference.Texture })
        $ps = @($Context.Palettes | Where-Object { [DqixTextureEvidence]::ReadTrimmedName($_.Data.NameBytes) -ceq $reference.Palette })
        $localTextures=@($ts|Where-Object {$_.Source -ceq $reference.Source})
        $localPalettes=@($ps|Where-Object {$_.Source -ceq $reference.Source})
        if($localTextures.Count -gt 0){$ts=$localTextures}
        if($localPalettes.Count -gt 0){$ps=$localPalettes}
        if ($ts.Count -ne 1) { $unresolved.Add("texture $($reference.Texture): $($ts.Count) matches"); continue }
        $texture = $ts[0].Data
        $palette = $null
        if ($texture.Format -ne 7) {
            if ($ps.Count -ne 1) { $unresolved.Add("palette $($reference.Palette): $($ps.Count) matches"); continue }
            $palette = $ps[0].Data
        }
        $resourceKey = $ts[0].Source + '|' + $texture.EntryIndex + '|' + $texture.DataOffset + '|' + $(if ($palette) { $ps[0].Source + '|' + $palette.EntryIndex + '|' + $palette.DataOffset } else { 'direct' })
        if ($emittedResources.ContainsKey($resourceKey)) { continue }
        $name = $reference.Texture + '.png'; $collision=1
        while ($emitted.ContainsKey($name)) { $name=$reference.Texture + $collision + '.png'; $collision++ }
        $bitmap = [DqixTextureEvidence]::Decode($texture,$palette)
        try { $bitmap.Save((Join-Path $Out $name),[Drawing.Imaging.ImageFormat]::Png) }
        finally { $bitmap.Dispose() }
        $emitted[$name] = $true
        $emittedResources[$resourceKey] = $true
    }
    foreach ($entry in $Context.Textures) {
        if ($entry.Data.Format -ne 7) { continue }
        $textureName=[DqixTextureEvidence]::ReadTrimmedName($entry.Data.NameBytes)
        $resourceKey = $entry.Source + '|' + $entry.Data.EntryIndex + '|' + $entry.Data.DataOffset + '|direct'
        if ($emittedResources.ContainsKey($resourceKey)) { continue }
        $name = $textureName + '.png'; $collision=1
        while ($emitted.ContainsKey($name)) { $name=$textureName + $collision + '.png'; $collision++ }
        $bitmap = [DqixTextureEvidence]::Decode($entry.Data,$null)
        try { $bitmap.Save((Join-Path $Out $name),[Drawing.Imaging.ImageFormat]::Png) }
        finally { $bitmap.Dispose() }
        $emitted[$name] = $true
        $emittedResources[$resourceKey] = $true
    }
    return $unresolved.ToArray()
}
function Get-PngFiles([string]$Directory) {
    @(Get-ChildItem -LiteralPath $Directory -File -Filter '*.png' -ErrorAction SilentlyContinue | Sort-Object Name | ForEach-Object {
        [ordered]@{name=$_.Name;bytes=$_.Length;sha256=(Hash-File $_.FullName)}
    })
}
function Compare-Png([string]$A,[string]$B) {
    $compare=[DqixPixelCompare]::Compare($A,$B)
    return [pscustomobject]@{equal=$compare.Equal;dimensions=$compare.Dimensions;differentPixels=$compare.DifferentPixels}
}
function Get-DirectoryBytes([string]$Path) {
    if (!(Test-Path -LiteralPath $Path -PathType Container)) { return [long]0 }
    $total=[long]0
    foreach($file in (Get-ChildItem -LiteralPath $Path -File -Recurse -ErrorAction SilentlyContinue)) { $total += [long]$file.Length }
    return $total
}
function Assert-TempBudget([string]$Path,[long]$ReserveBytes=0) {
    $used=Get-DirectoryBytes $Path
    if ($used -gt $script:peakTempBytes) { $script:peakTempBytes=$used }
    $budget=[long]$TempBudgetMb*1MB
    if ($used + $ReserveBytes -gt $budget) { throw "Temporary batch budget exceeded: used=$used reserve=$ReserveBytes budget=$budget path=$Path" }
    $drive=Get-PSDrive -Name ([IO.Path]::GetPathRoot($Path).TrimEnd('\').Substring(0,1))
    if ($drive.Free -lt $budget) { throw "Free-space guard failed before batch copy: free=$($drive.Free) budget=$budget drive=$($drive.Name):" }
}

# Scan the actual exported source groups and classify their native contents. The source workspace
# is read-only; each selected group is copied into the caller-owned temporary root before conversion.
$manifestPath=Join-Path $Workspace 'TEXTURE_EXPORT\files.csv'
if (!(Test-Path -LiteralPath $manifestPath -PathType Leaf)) { throw "Workspace has no texture export manifest: $manifestPath" }
$manifestRows=@(Import-Csv -LiteralPath $manifestPath | Where-Object {
    $_.Status -eq 'nitro-input' -and $_.Parent -and $_.Signature -in @('BMD0','BTX0','BTP0') -and
        $_.Extension.ToLowerInvariant() -in @('.nsbmd','.nsbtx','.nsbtp')
})
$areaSet=[Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach($areaCode in $AreaCodes){
    $code=([string]$areaCode).Trim()
    if($code -notmatch '^[A-Z0-9]{3}$'){throw "Area code must be exactly three ASCII letters/digits: $code"}
    if(!$areaSet.Add($code)){throw "Area code is repeated: $code"}
}
if($areaSet.Count -gt 0 -and ![String]::IsNullOrWhiteSpace($ContextNamesPath)){throw 'Use either AreaCodes or ContextNamesPath, not both.'}
$requestedContextNames=@()
if (![String]::IsNullOrWhiteSpace($ContextNamesPath)) {
    $requestedDocument=Get-Content -LiteralPath $ContextNamesPath -Raw | ConvertFrom-Json
    $requestedContextNames=@($requestedDocument)
    if ($requestedContextNames.Count -eq 1 -and $requestedContextNames[0] -is [Array]) { $requestedContextNames=@($requestedContextNames[0]) }
    $requestedContextNames=@($requestedContextNames | ForEach-Object { if ($null -ne $_.PSObject.Properties['context']) { [string]$_.PSObject.Properties['context'].Value } else { [string]$_ } })
}
$patternParents=@($manifestRows | Where-Object Signature -eq 'BTP0' | Select-Object -ExpandProperty Parent -Unique | Sort-Object | Select-Object -First 30)
$modelParents=@($manifestRows | Where-Object Signature -eq 'BMD0' | Select-Object -ExpandProperty Parent -Unique | Sort-Object | Select-Object -First 600)
$scanNames=[Collections.Generic.List[string]]::new()
$scanSeen=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
if ($requestedContextNames.Count -ge $ContextCount) { $candidateScanNames=$requestedContextNames }
else { $candidateScanNames=@($patternParents)+@($modelParents) }
foreach($name in $candidateScanNames){if($scanSeen.Add($name)){$scanNames.Add($name)}}
$scan=[Collections.Generic.List[object]]::new()
$rowsByParent=@{}
foreach($row in $manifestRows) {
    if (!$rowsByParent.ContainsKey($row.Parent)) { $rowsByParent[$row.Parent]=[Collections.Generic.List[object]]::new() }
    $rowsByParent[$row.Parent].Add($row)
}
if($areaSet.Count -gt 0){
    foreach($area in @($AreaCodes | Sort-Object -Unique)){
        $areaRows=@($manifestRows | Where-Object {
            $_.Source -match '^data\\map\\([A-Z0-9]{3})[^\\>.]*\.(?:ambl|amdj|mse) > ' -and $Matches[1] -ieq $area
        })
        $files=@($areaRows | ForEach-Object {
            $path=Join-Path $Workspace $_.Path
            if(Test-Path -LiteralPath $path -PathType Leaf){
                $actual=Get-Item -LiteralPath $path
                $expectedExt=switch($_.Signature){'BMD0'{'.nsbmd'} 'BTX0'{'.nsbtx'} 'BTP0'{'.nsbtp'} default{''}}
                if($actual.Extension.ToLowerInvariant() -eq $expectedExt -and $_.Extension.ToLowerInvariant() -eq $expectedExt){$actual}
            }
        } | Sort-Object FullName -Unique)
        if($files.Count -eq 0){throw "Area $area has no on-disk Nitro model/bank/pattern files in TEXTURE_EXPORT/files.csv."}
        $contextName='area-'+$area
        try{
            $context=Read-Context $files
            $untextured=($context.ModelCount -gt 0 -and $context.Textures.Count -eq 0)
            $byPalette=@($context.References|Where-Object {$_.Kind -eq 'static' -and $_.Palette}|Group-Object Palette)
            $sharedPalette=@($byPalette|Where-Object {$_.Count -ge 2}).Count -gt 0
            $scan.Add([pscustomobject]@{Name=$contextName;Area=$area;Files=$files;ModelCount=$context.ModelCount;TextureCount=$context.Textures.Count;PaletteCount=$context.Palettes.Count;BindingCount=$context.BindingCount;PatternCount=$context.PatternCount;Untextured=$untextured;SharedPalette=$sharedPalette;MultiMaterial=$context.BindingCount -gt 1;ParseErrors=@($context.Errors)})
        }catch{throw "Area $area scan failed: $($_.Exception.Message)"}
    }
}else{
foreach($name in $scanNames) {
    $files=@($rowsByParent[$name] | ForEach-Object {
        $path=Join-Path $Workspace $_.Path
        if (Test-Path -LiteralPath $path -PathType Leaf) {
            $actual=Get-Item -LiteralPath $path
            $expectedExt=switch($_.Signature){'BMD0'{'.nsbmd'} 'BTX0'{'.nsbtx'} 'BTP0'{'.nsbtp'} default{''}}
            if ($actual.Extension.ToLowerInvariant() -eq $expectedExt -and $_.Extension.ToLowerInvariant() -eq $expectedExt) { $actual }
        }
    } | Sort-Object FullName -Unique)
    if ($files.Count -eq 0) { continue }
    try {
        $context=Read-Context $files
        if ($context.ModelCount -eq 0 -and $context.PatternCount -eq 0) { continue }
        $untextured=($context.ModelCount -gt 0 -and $context.Textures.Count -eq 0)
        $byPalette=@($context.References | Where-Object {$_.Kind -eq 'static' -and $_.Palette} | Group-Object Palette)
        $sharedPalette=@($byPalette | Where-Object {$_.Count -ge 2}).Count -gt 0
        $scan.Add([pscustomobject]@{Name=$name;Files=$files;ModelCount=$context.ModelCount;TextureCount=$context.Textures.Count;PaletteCount=$context.Palettes.Count;BindingCount=$context.BindingCount;PatternCount=$context.PatternCount;Untextured=$untextured;SharedPalette=$sharedPalette;MultiMaterial=$context.BindingCount -gt 1})
    } catch { $scan.Add([pscustomobject]@{Name=$name;Files=$files;ScanError=$_.Exception.Message;ModelCount=0;TextureCount=0;PaletteCount=0;BindingCount=0;PatternCount=0;Untextured=$false;SharedPalette=$false;MultiMaterial=$false}) }
}
}
$selected=[Collections.Generic.List[object]]::new()
$selectionSubstitutions=@()
if($areaSet.Count -gt 0){
    foreach($item in $scan){$selected.Add($item)}
}else{
$seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach($category in @('PatternCount','Untextured','SharedPalette','MultiMaterial')) {
    $pool=@($scan | Where-Object { $_.$category -gt 0 } | Sort-Object Name)
    if($category -ne 'PatternCount'){$pool=@($scan | Where-Object { $_.$category } | Sort-Object Name)}
    foreach($item in ($pool | Select-Object -First 20)) {
        if($seen.Add($item.Name)){$selected.Add($item)}
    }
}
foreach($item in ($scan | Where-Object {$_.TextureCount -gt 0} | Sort-Object Name)) {
    if($selected.Count -ge $ContextCount){break}
    if($seen.Add($item.Name)){$selected.Add($item)}
}
foreach($item in ($scan | Sort-Object Name)) {
    if($selected.Count -ge $ContextCount){break}
    if($seen.Add($item.Name)){$selected.Add($item)}
}
if($selected.Count -lt $ContextCount){throw "Only $($selected.Count) candidate contexts available; requested $ContextCount."}
if (![String]::IsNullOrWhiteSpace($ContextNamesPath)) {
    $requested=$requestedContextNames
    if ($requested.Count -eq 0) { throw "Context list is empty: $ContextNamesPath" }
    $scanByName=@{}; foreach($candidate in $scan){$scanByName[$candidate.Name]=$candidate}
    $chosen=[Collections.Generic.List[object]]::new(); $chosenNames=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    # A context-pool file may list more candidates than the requested batch size.
    # Keep the requested sample bounded; otherwise every eligible pool entry is
    # selected and the run silently grows beyond ContextCount.
    foreach($entry in ($requested | Select-Object -First $ContextCount)) {
        $name=[string]$entry
        if ($null -ne $entry.PSObject.Properties['context']) { $name=[string]$entry.PSObject.Properties['context'].Value }
        if ($scanByName.ContainsKey($name) -and $chosenNames.Add($name)) { $chosen.Add($scanByName[$name]) }
        else { $selectionSubstitutions += [ordered]@{rejected=$name;reason='not eligible under corrected on-disk Nitro extension/signature filter'} }
    }
    foreach($candidate in $selected) { if($chosen.Count -ge $ContextCount){break}; if($chosenNames.Add($candidate.Name)){$chosen.Add($candidate)} }
    if($chosen.Count -lt $ContextCount){throw "Only $($chosen.Count) reusable or replacement contexts found; requested $ContextCount."}
    $selected=$chosen
}
}
$patternSelected=@($selected | Where-Object {$_.PatternCount -gt 0}).Count
if($areaSet.Count -eq 0 -and $patternSelected -lt 10){throw "Selection contains only $patternSelected pattern-animation contexts; need at least 10."}
[IO.Directory]::CreateDirectory($TempRoot) | Out-Null
$script:peakTempBytes=0
Assert-TempBudget $TempRoot
$rows=[Collections.Generic.List[object]]::new()
foreach($item in $selected) {
    $contextName=$item.Name
    $run=Join-Path $TempRoot $contextName
    $input=Join-Path $run 'input'; $apOut=Join-Path $run 'apicula'; $nativeOut=Join-Path $run 'native'
    $inputBytes=[long]0; foreach($file in $item.Files){$inputBytes += [long]$file.Length}
    Assert-TempBudget $TempRoot $inputBytes
    [IO.Directory]::CreateDirectory($input) | Out-Null
    $copyIndex=0
    foreach($file in $item.Files){
        $copyIndex++
        $leaf=if($areaSet.Count -gt 0){'{0:D5}_{1}' -f $copyIndex,$file.Name}else{$file.Name}
        Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $input $leaf)
        Assert-TempBudget $TempRoot
    }
    $localFiles=@(Get-ChildItem -LiteralPath $input -File)
    $nativeStart=[DateTime]::UtcNow
    $nativeClock=[Diagnostics.Stopwatch]::StartNew()
    $context=Read-Context $localFiles
    $unresolved=@(@($context.Errors)+@(Save-NativeTextures $context $nativeOut))
    $nativeClock.Stop(); $nativeEnd=[DateTime]::UtcNow
    $apStart=[DateTime]::UtcNow
    $apClock=[Diagnostics.Stopwatch]::StartNew()
    $stdout=Join-Path $run 'apicula.stdout.txt'; $stderr=Join-Path $run 'apicula.stderr.txt'
    $proc=Start-Process -FilePath $ApiculaPath -ArgumentList @('convert',('"' + $input + '"'),'--more-textures','-o',('"' + $apOut + '"')) -NoNewWindow -PassThru -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    while (!$proc.HasExited) { Start-Sleep -Milliseconds 100; $proc.Refresh(); Assert-TempBudget $TempRoot }
    $proc.WaitForExit()
    $proc.Refresh()
    $apClock.Stop(); $apEnd=[DateTime]::UtcNow
    $aFiles=@(Get-PngFiles $apOut); $nFiles=@(Get-PngFiles $nativeOut)
    $aNames=@($aFiles|ForEach-Object {$_.name}); $nNames=@($nFiles|ForEach-Object {$_.name})
    $matched=@(foreach($name in $aNames){if($nNames -ccontains $name){$name}})
    $different=@(foreach($name in $matched){$cmp=Compare-Png (Join-Path $apOut $name) (Join-Path $nativeOut $name); [ordered]@{name=$name;equal=$cmp.equal;dimensions=$cmp.dimensions;differentPixels=$cmp.differentPixels}})
    $missing=@($aNames|Where-Object {$nNames -cnotcontains $_})
    $extra=@($nNames|Where-Object {$aNames -cnotcontains $_})
    # Start-Process with redirected streams returns null ExitCode on this host. Exact file-set
    # and decoded-pixel comparison is the parity criterion; process completion remains recorded.
    $allEqual=($proc.HasExited -and $missing.Count -eq 0 -and $extra.Count -eq 0 -and @($different|Where-Object {!$_.equal}).Count -eq 0 -and $unresolved.Count -eq 0)
    $rows.Add([ordered]@{
        context=$contextName;area=$item.Area;sourceFiles=@($item.Files|ForEach-Object {$_.Name});features=@{textured=($item.TextureCount -gt 0);untextured=[bool]$item.Untextured;sharedPalette=[bool]$item.SharedPalette;multiMaterial=[bool]$item.MultiMaterial;patternAnimation=($item.PatternCount -gt 0);patternReferences=$item.PatternCount}
        apicula=[ordered]@{startUtc=$apStart.ToString('o');endUtc=$apEnd.ToString('o');milliseconds=$apClock.ElapsedMilliseconds;exitCode=$proc.ExitCode;processExited=$proc.HasExited;pngCount=$aFiles.Count;pngs=$aFiles}
        native=[ordered]@{startUtc=$nativeStart.ToString('o');endUtc=$nativeEnd.ToString('o');milliseconds=$nativeClock.ElapsedMilliseconds;exitCode=0;pngCount=$nFiles.Count;pngs=$nFiles;unresolvedReferences=$unresolved;parseErrors=@($context.Errors)}
        parity=[ordered]@{equal=$allEqual;matched=@($different).Count;missingFromNative=$missing;extraInNative=$extra;pixelComparisons=$different}
        error=if($missing.Count -gt 0 -or $extra.Count -gt 0 -or @($different|Where-Object {!$_.equal}).Count -gt 0 -or $unresolved.Count -gt 0){[IO.File]::ReadAllText($stderr)}else{''}
    })
    Assert-TempBudget $TempRoot
    Remove-Item -LiteralPath $run -Recurse -Force
}
$apiculaTotal=0; $nativeTotal=0
foreach($row in $rows){$apiculaTotal += [int]$row.apicula.milliseconds; $nativeTotal += [int]$row.native.milliseconds}
$result=[ordered]@{
    schemaVersion=1;date=(Get-Date).ToUniversalTime().ToString('o');romRegion='USA';sourceWorkspace=(Split-Path -Parent $Workspace);tempBudgetMb=$TempBudgetMb;peakTempBytesObserved=$script:peakTempBytes;contextCount=$rows.Count;selectionMode=$(if($areaSet.Count -gt 0){'area-grouped'}else{'resource-context'});areaCodes=@($AreaCodes);selectionSubstitutions=@($selectionSubstitutions)
    texturedContexts=@($rows|Where-Object {$_.features.textured}).Count;untexturedContexts=@($rows|Where-Object {$_.features.untextured}).Count;sharedPaletteContexts=@($rows|Where-Object {$_.features.sharedPalette}).Count;multiMaterialContexts=@($rows|Where-Object {$_.features.multiMaterial}).Count;patternAnimationContexts=@($rows|Where-Object {$_.features.patternAnimation}).Count
    nativePixelEqualContexts=@($rows|Where-Object {$_.parity.equal}).Count;nativePixelDifferentContexts=@($rows|Where-Object {!$_.parity.equal}).Count
    apiculaTotalMilliseconds=$apiculaTotal
    nativeTotalMilliseconds=$nativeTotal
    failureContexts=@($rows|Where-Object {!$_.parity.equal}|ForEach-Object {$_.context})
    contexts=$rows
}
$result | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath $OutputJson -Encoding UTF8
Write-Output "Batch complete: contexts=$($rows.Count), pattern=$patternSelected, equal=$($result.nativePixelEqualContexts), different=$($result.nativePixelDifferentContexts), ApiculaMs=$($result.apiculaTotalMilliseconds), NativeMs=$($result.nativeTotalMilliseconds)"
