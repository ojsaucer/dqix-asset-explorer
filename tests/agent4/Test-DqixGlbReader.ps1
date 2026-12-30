<# .SYNOPSIS
Independent GLB (binary glTF 2.0) reader and report checker.

.DESCRIPTION
Opens one .glb file with its own GLB and glTF reader. It does not load the exporter or
any Dqix source. It reports node, mesh, triangle, material and texture counts; whether
each image is embedded and readable; and the animation count with each clip length.
A malformed file fails and names the header, chunk, JSON, buffer, mesh, image or
animation part that is wrong.

With no -Path, runs a self-contained fixture self-test and malformed-input checks.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $false)][string]$Path = ''
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$script:GlbSelfChecks = 0

function Stop-GlbCheck {
    param([string]$Message)
    throw ('GLB ERROR: ' + $Message)
}

function Test-GlbProp {
    param($Object, [string]$Name)
    if ($null -eq $Object) { return $false }
    return ($null -ne $Object.PSObject.Properties[$Name])
}

function Get-GlbProp {
    param($Object, [string]$Name)
    if ($null -eq $Object) { return $null }
    $property = $Object.PSObject.Properties[$Name]
    if ($null -eq $property) { return $null }
    return $property.Value
}

function Get-GlbArray {
    param($Object, [string]$Name)
    $value = Get-GlbProp $Object $Name
    if ($null -eq $value) { return @() }
    return @($value)
}

function Get-GlbInt {
    param($Object, [string]$Name, [string]$Part, [int]$Default = 0, [switch]$Required)
    if (!(Test-GlbProp $Object $Name)) {
        if ($Required) { Stop-GlbCheck ("$Part has no $Name.") }
        return $Default
    }
    $value = Get-GlbProp $Object $Name
    if ($null -eq $value) {
        if ($Required) { Stop-GlbCheck ("$Part has no $Name.") }
        return $Default
    }
    try { return [int]$value } catch { Stop-GlbCheck ("$Part $Name is not an integer: '$value'.") }
}

function Read-GlbU32 {
    param([byte[]]$Bytes, [int]$Offset, [string]$Part)
    if ($Offset -lt 0 -or ($Offset + 4) -gt $Bytes.Length) { Stop-GlbCheck ("$Part is truncated at byte $Offset.") }
    return [int64][BitConverter]::ToUInt32($Bytes, $Offset)
}

function Read-GlbBE32 {
    param([byte[]]$Bytes, [int]$Offset, [string]$Part)
    if ($Offset -lt 0 -or ($Offset + 4) -gt $Bytes.Length) { Stop-GlbCheck ("$Part is truncated at byte $Offset.") }
    return ([int64]$Bytes[$Offset] * 16777216) + ([int64]$Bytes[$Offset + 1] * 65536) + ([int64]$Bytes[$Offset + 2] * 256) + [int64]$Bytes[$Offset + 3]
}

function Get-GlbImageKind {
    param([byte[]]$Bytes, [string]$Where)
    if ($null -eq $Bytes -or $Bytes.Length -lt 8) {
        Stop-GlbCheck ("$Where has too few bytes to be a readable image: " + $(if ($null -eq $Bytes) { 0 } else { $Bytes.Length }) + '.')
    }
    $pngSignature = @(0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A)
    $isPng = $true
    for ($i = 0; $i -lt 8; $i++) { if ($Bytes[$i] -ne $pngSignature[$i]) { $isPng = $false; break } }
    if ($isPng) {
        [int64]$offset = 8
        $width = 0
        $height = 0
        $seenIhdr = $false
        $seenIdat = $false
        $seenIend = $false
        while ($offset -lt $Bytes.Length) {
            if (($offset + 12) -gt $Bytes.Length) { Stop-GlbCheck ("$Where PNG chunk header at byte $offset is truncated.") }
            $chunkLength = Read-GlbBE32 $Bytes ([int]$offset) ("$Where PNG chunk length")
            $chunkType = [Text.Encoding]::ASCII.GetString($Bytes, ([int]$offset + 4), 4)
            if (($offset + 12 + $chunkLength) -gt $Bytes.Length) {
                Stop-GlbCheck ("$Where PNG chunk $chunkType at byte $offset claims $chunkLength data bytes past the end of the image.")
            }
            if (!$seenIhdr) {
                if ($chunkType -cne 'IHDR' -or $chunkLength -ne 13) { Stop-GlbCheck ("$Where PNG first chunk is $chunkType with length $chunkLength; expected IHDR with length 13.") }
                $width = Read-GlbBE32 $Bytes ([int]$offset + 8) ("$Where PNG IHDR width")
                $height = Read-GlbBE32 $Bytes ([int]$offset + 12) ("$Where PNG IHDR height")
                if ($width -le 0 -or $height -le 0 -or $width -gt 65535 -or $height -gt 65535) {
                    Stop-GlbCheck ("$Where PNG IHDR has an invalid size ${width}x${height}.")
                }
                $seenIhdr = $true
            } elseif ($chunkType -ceq 'IDAT') {
                $seenIdat = $true
            } elseif ($chunkType -ceq 'IEND') {
                if ($chunkLength -ne 0) { Stop-GlbCheck ("$Where PNG IEND chunk has length $chunkLength, expected 0.") }
                $offset += 12 + $chunkLength
                $seenIend = $true
                break
            }
            $offset += 12 + $chunkLength
        }
        if (!$seenIhdr) { Stop-GlbCheck ("$Where PNG has no IHDR chunk.") }
        if (!$seenIdat) { Stop-GlbCheck ("$Where PNG has no IDAT chunk.") }
        if (!$seenIend) { Stop-GlbCheck ("$Where PNG has no IEND chunk.") }
        if ($offset -ne $Bytes.Length) { Stop-GlbCheck ("$Where PNG has $($Bytes.Length - $offset) trailing byte(s) after IEND.") }
        return ('png ' + $width + 'x' + $height)
    }
    if ($Bytes.Length -ge 4 -and $Bytes[0] -eq 0xFF -and $Bytes[1] -eq 0xD8 -and $Bytes[$Bytes.Length - 2] -eq 0xFF -and $Bytes[$Bytes.Length - 1] -eq 0xD9) {
        return 'jpeg'
    }
    Stop-GlbCheck ("$Where is not a readable image: expected PNG signature 89 50 4E 47 0D 0A 1A 0A or JPEG SOI/EOI.")
}

function Read-GlbAccessorFloats {
    param([byte[]]$Bin, $Accessor, [string]$Part)
    if ($Accessor.ComponentType -ne 5126 -or $Accessor.Type -cne 'SCALAR') {
        Stop-GlbCheck ("$Part accessor is not FLOAT SCALAR.")
    }
    $base = $Accessor.View.Offset + $Accessor.Offset
    $values = New-Object System.Collections.Generic.List[double]
    for ($i = 0; $i -lt $Accessor.Count; $i++) {
        $position = $base + ($i * $Accessor.Stride)
        if (($position + 4) -gt $Bin.Length) { Stop-GlbCheck ("$Part data at element $i runs past the BIN chunk at byte $position.") }
        $value = [double][BitConverter]::ToSingle($Bin, $position)
        if ([double]::IsNaN($value) -or [double]::IsInfinity($value)) { Stop-GlbCheck ("$Part has a non-finite value at element $i.") }
        [void]$values.Add($value)
    }
    return $values.ToArray()
}

function Read-DqixGlbBytes {
    param(
        [byte[]]$Bytes,
        [string]$Label = 'GLB',
        [string]$BaseDirectory = ''
    )
    if ($null -eq $Bytes -or $Bytes.Length -lt 12) {
        Stop-GlbCheck ("$Label header is shorter than 12 bytes" + $(if ($null -eq $Bytes) { ' (no bytes).' } else { " (got $($Bytes.Length))." }))
    }
    $magic = [Text.Encoding]::ASCII.GetString($Bytes, 0, 4)
    if ($magic -cne 'glTF') { Stop-GlbCheck ("$Label header magic is '$magic', expected 'glTF'.") }
    $version = Read-GlbU32 $Bytes 4 ("$Label header version")
    if ($version -ne 2) { Stop-GlbCheck ("$Label header version is $version, expected 2.") }
    $declaredLength = Read-GlbU32 $Bytes 8 ("$Label header declared length")
    if ($declaredLength -ne $Bytes.Length) {
        Stop-GlbCheck ("$Label header declared length $declaredLength does not match file length $($Bytes.Length).")
    }

    $offset = 12
    $chunkIndex = 0
    $jsonBytes = $null
    $binBytes = $null
    while ($offset -lt $Bytes.Length) {
        if (($offset + 8) -gt $Bytes.Length) { Stop-GlbCheck ("$Label chunk $chunkIndex header at byte $offset is truncated.") }
        $chunkLength = [int](Read-GlbU32 $Bytes $offset ("$Label chunk $chunkIndex length"))
        $chunkType = Read-GlbU32 $Bytes ($offset + 4) ("$Label chunk $chunkIndex type")
        if (($chunkLength % 4) -ne 0) { Stop-GlbCheck ("$Label chunk $chunkIndex length $chunkLength is not a multiple of 4.") }
        if (($offset + 8 + $chunkLength) -gt $Bytes.Length) {
            Stop-GlbCheck ("$Label chunk $chunkIndex length $chunkLength runs past file end (chunk starts at byte $offset, file length $($Bytes.Length)).")
        }
        if ($chunkIndex -eq 0) {
            if ($chunkType -ne 0x4E4F534A) { Stop-GlbCheck ("$Label chunk 0 type is 0x$($chunkType.ToString('X8')), expected JSON (0x4E4F534A).") }
            if ($chunkLength -eq 0) { Stop-GlbCheck ("$Label JSON chunk 0 is empty.") }
            $jsonBytes = New-Object byte[] $chunkLength
            [Array]::Copy($Bytes, $offset + 8, $jsonBytes, 0, $chunkLength)
        } elseif ($chunkType -eq 0x004E4942) {
            if ($null -ne $binBytes) { Stop-GlbCheck ("$Label has more than one BIN chunk (chunk $chunkIndex).") }
            $binBytes = New-Object byte[] $chunkLength
            [Array]::Copy($Bytes, $offset + 8, $binBytes, 0, $chunkLength)
        } else {
            Stop-GlbCheck ("$Label chunk $chunkIndex has unexpected type 0x$($chunkType.ToString('X8')); expected JSON at chunk 0 and BIN at chunk 1.")
        }
        $offset += 8 + $chunkLength
        $chunkIndex++
    }
    if ($null -eq $jsonBytes) { Stop-GlbCheck ("$Label has no JSON chunk.") }

    $jsonText = [Text.Encoding]::UTF8.GetString($jsonBytes)
    try { $json = $jsonText | ConvertFrom-Json } catch { Stop-GlbCheck ("$Label JSON chunk is not valid JSON: " + $_.Exception.Message) }
    if ($null -eq $json) { Stop-GlbCheck ("$Label JSON chunk is empty.") }
    $asset = Get-GlbProp $json 'asset'
    if ($null -eq $asset) { Stop-GlbCheck ("$Label JSON has no asset object.") }
    $assetVersion = [string](Get-GlbProp $asset 'version')
    if ($assetVersion -cne '2.0') { Stop-GlbCheck ("$Label JSON asset.version is '$assetVersion', expected '2.0'.") }
    $generator = [string](Get-GlbProp $asset 'generator')

    $buffers = @(Get-GlbArray $json 'buffers')
    if ($buffers.Count -eq 0) { Stop-GlbCheck ("$Label JSON has no buffers.") }
    if ($buffers.Count -gt 1) { Stop-GlbCheck ("$Label JSON has $($buffers.Count) buffers; a GLB reader expects one embedded buffer.") }
    $buffer = $buffers[0]
    if ($null -eq $buffer) { Stop-GlbCheck ("$Label buffer 0 is null.") }
    if (Test-GlbProp $buffer 'uri') { Stop-GlbCheck ("$Label buffer 0 has a uri; GLB requires the BIN chunk.") }
    $bufferByteLength = Get-GlbInt $buffer 'byteLength' ("$Label buffer 0") 0 -Required
    if ($bufferByteLength -le 0) { Stop-GlbCheck ("$Label buffer 0 byteLength must be positive; got $bufferByteLength.") }
    if ($null -eq $binBytes) { Stop-GlbCheck ("$Label has buffer 0 but no BIN chunk.") }
    if ($binBytes.Length -lt $bufferByteLength) {
        Stop-GlbCheck ("$Label BIN chunk length $($binBytes.Length) is shorter than buffer 0 byteLength $bufferByteLength.")
    }

    $bufferViews = @(Get-GlbArray $json 'bufferViews')
    $viewInfo = New-Object System.Collections.ArrayList
    for ($i = 0; $i -lt $bufferViews.Count; $i++) {
        $view = $bufferViews[$i]
        if ($null -eq $view) { Stop-GlbCheck ("$Label bufferView $i is null.") }
        $viewBuffer = Get-GlbInt $view 'buffer' ("$Label bufferView $i") 0 -Required
        if ($viewBuffer -ne 0) { Stop-GlbCheck ("$Label bufferView $i references buffer $viewBuffer; expected buffer 0.") }
        $viewOffset = Get-GlbInt $view 'byteOffset' ("$Label bufferView $i") 0
        $viewLength = Get-GlbInt $view 'byteLength' ("$Label bufferView $i") 0 -Required
        if ($viewOffset -lt 0) { Stop-GlbCheck ("$Label bufferView $i byteOffset $viewOffset is negative.") }
        if ($viewLength -lt 0) { Stop-GlbCheck ("$Label bufferView $i byteLength $viewLength is negative.") }
        if (($viewOffset + $viewLength) -gt $bufferByteLength -or ($viewOffset + $viewLength) -gt $binBytes.Length) {
            Stop-GlbCheck ("$Label bufferView $i range offset $viewOffset length $viewLength exceeds buffer 0 byteLength $bufferByteLength or BIN chunk length $($binBytes.Length).")
        }
        $viewStride = Get-GlbInt $view 'byteStride' ("$Label bufferView $i") 0
        if ($viewStride -lt 0) { Stop-GlbCheck ("$Label bufferView $i byteStride $viewStride is negative.") }
        [void]$viewInfo.Add([pscustomobject]@{ Offset = $viewOffset; Length = $viewLength; Stride = $viewStride })
    }

    $accessorTypeCounts = @{ SCALAR = 1; VEC2 = 2; VEC3 = 3; VEC4 = 4; MAT2 = 4; MAT3 = 9; MAT4 = 16 }
    $componentSizes = @{ 5120 = 1; 5121 = 1; 5122 = 2; 5123 = 2; 5125 = 4; 5126 = 4 }
    $accessors = @(Get-GlbArray $json 'accessors')
    $accessorInfo = New-Object System.Collections.ArrayList
    for ($i = 0; $i -lt $accessors.Count; $i++) {
        $accessor = $accessors[$i]
        if ($null -eq $accessor) { Stop-GlbCheck ("$Label accessor $i is null.") }
        $viewIndex = Get-GlbInt $accessor 'bufferView' ("$Label accessor $i") -1 -Required
        if ($viewIndex -lt 0 -or $viewIndex -ge $viewInfo.Count) { Stop-GlbCheck ("$Label accessor $i references missing bufferView $viewIndex.") }
        $componentType = Get-GlbInt $accessor 'componentType' ("$Label accessor $i") 0 -Required
        if (!$componentSizes.ContainsKey($componentType)) { Stop-GlbCheck ("$Label accessor $i has unsupported componentType $componentType.") }
        $accessorType = [string](Get-GlbProp $accessor 'type')
        if (!$accessorTypeCounts.ContainsKey($accessorType)) { Stop-GlbCheck ("$Label accessor $i has unknown type '$accessorType'.") }
        $count = Get-GlbInt $accessor 'count' ("$Label accessor $i") 0 -Required
        if ($count -lt 1) { Stop-GlbCheck ("$Label accessor $i count must be positive; got $count.") }
        $accessorOffset = Get-GlbInt $accessor 'byteOffset' ("$Label accessor $i") 0
        if ($accessorOffset -lt 0) { Stop-GlbCheck ("$Label accessor $i byteOffset $accessorOffset is negative.") }
        $view = $viewInfo[$viewIndex]
        $elementSize = [int]$componentSizes[$componentType] * [int]$accessorTypeCounts[$accessorType]
        $stride = if ($view.Stride -gt 0) { $view.Stride } else { $elementSize }
        if ($stride -lt $elementSize) { Stop-GlbCheck ("$Label bufferView $viewIndex byteStride $stride is smaller than accessor $i element size $elementSize.") }
        $needed = $accessorOffset + (($count - 1) * $stride) + $elementSize
        if ($needed -gt $view.Length) {
            Stop-GlbCheck ("$Label accessor $i needs $needed bytes but bufferView $viewIndex has length $($view.Length).")
        }
        [void]$accessorInfo.Add([pscustomobject]@{
            Index = $i
            View = $view
            ViewIndex = $viewIndex
            Offset = $accessorOffset
            ComponentType = $componentType
            Type = $accessorType
            Count = $count
            ComponentCount = [int]$accessorTypeCounts[$accessorType]
            ElementSize = $elementSize
            Stride = $stride
        })
    }

    $nodes = @(Get-GlbArray $json 'nodes')
    $meshes = @(Get-GlbArray $json 'meshes')
    $materials = @(Get-GlbArray $json 'materials')
    $textures = @(Get-GlbArray $json 'textures')
    $images = @(Get-GlbArray $json 'images')
    $animations = @(Get-GlbArray $json 'animations')

    for ($i = 0; $i -lt $nodes.Count; $i++) {
        $node = $nodes[$i]
        if ($null -eq $node) { Stop-GlbCheck ("$Label node $i is null.") }
        if (Test-GlbProp $node 'mesh') {
            $meshIndex = Get-GlbInt $node 'mesh' ("$Label node $i") -1
            if ($meshIndex -lt 0 -or $meshIndex -ge $meshes.Count) { Stop-GlbCheck ("$Label node $i references missing mesh $meshIndex.") }
        }
        $children = @(Get-GlbArray $node 'children')
        foreach ($childRaw in $children) {
            $childIndex = -1
            try { $childIndex = [int]$childRaw } catch { Stop-GlbCheck ("$Label node $i has a non-integer child index '$childRaw'.") }
            if ($childIndex -lt 0 -or $childIndex -ge $nodes.Count) { Stop-GlbCheck ("$Label node $i references missing child node $childIndex.") }
        }
    }
    $scenes = @(Get-GlbArray $json 'scenes')
    for ($i = 0; $i -lt $scenes.Count; $i++) {
        $scene = $scenes[$i]
        if ($null -eq $scene) { Stop-GlbCheck ("$Label scene $i is null.") }
        foreach ($nodeRaw in @(Get-GlbArray $scene 'nodes')) {
            $nodeIndex = -1
            try { $nodeIndex = [int]$nodeRaw } catch { Stop-GlbCheck ("$Label scene $i has a non-integer node index '$nodeRaw'.") }
            if ($nodeIndex -lt 0 -or $nodeIndex -ge $nodes.Count) { Stop-GlbCheck ("$Label scene $i references missing node $nodeIndex.") }
        }
    }

    for ($i = 0; $i -lt $textures.Count; $i++) {
        $texture = $textures[$i]
        if ($null -eq $texture) { Stop-GlbCheck ("$Label texture $i is null.") }
        if (Test-GlbProp $texture 'source') {
            $sourceIndex = Get-GlbInt $texture 'source' ("$Label texture $i") -1
            if ($sourceIndex -lt 0 -or $sourceIndex -ge $images.Count) { Stop-GlbCheck ("$Label texture $i references missing image $sourceIndex.") }
        }
    }
    for ($i = 0; $i -lt $materials.Count; $i++) {
        $material = $materials[$i]
        if ($null -eq $material) { Stop-GlbCheck ("$Label material $i is null.") }
        foreach ($holderName in @('pbrMetallicRoughness', 'normalTexture', 'occlusionTexture', 'emissiveTexture')) {
            $holder = Get-GlbProp $material $holderName
            if ($null -eq $holder) { continue }
            foreach ($slotName in @('baseColorTexture', 'metallicRoughnessTexture', 'index')) {
                if ($holderName -ne 'pbrMetallicRoughness' -and $slotName -ne 'index') { continue }
                $slot = if ($holderName -eq 'pbrMetallicRoughness') { Get-GlbProp $holder $slotName } else { $holder }
                if ($null -eq $slot -or $slotName -eq 'index' -and $holderName -eq 'pbrMetallicRoughness') { continue }
                $textureIndex = if ($slotName -eq 'index') { Get-GlbInt $slot 'index' ("$Label material $i $holderName") -1 } else { Get-GlbInt $slot 'index' ("$Label material $i $holderName $slotName") -1 }
                if ($textureIndex -lt 0 -or $textureIndex -ge $textures.Count) {
                    Stop-GlbCheck ("$Label material $i $holderName references missing texture $textureIndex.")
                }
            }
        }
    }

    $triangleCount = 0
    for ($meshIndex = 0; $meshIndex -lt $meshes.Count; $meshIndex++) {
        $mesh = $meshes[$meshIndex]
        if ($null -eq $mesh) { Stop-GlbCheck ("$Label mesh $meshIndex is null.") }
        $primitives = @(Get-GlbArray $mesh 'primitives')
        if ($primitives.Count -eq 0) { Stop-GlbCheck ("$Label mesh $meshIndex has no primitives.") }
        for ($primitiveIndex = 0; $primitiveIndex -lt $primitives.Count; $primitiveIndex++) {
            $primitive = $primitives[$primitiveIndex]
            $where = "$Label mesh $meshIndex primitive $primitiveIndex"
            if ($null -eq $primitive) { Stop-GlbCheck ("$where is null.") }
            $attributes = Get-GlbProp $primitive 'attributes'
            if ($null -eq $attributes) { Stop-GlbCheck ("$where has no attributes.") }
            $positionIndex = Get-GlbInt $attributes 'POSITION' ("$where attributes") -1 -Required
            if ($positionIndex -lt 0 -or $positionIndex -ge $accessorInfo.Count) { Stop-GlbCheck ("$where POSITION accessor $positionIndex is missing or out of range.") }
            $positionAccessor = $accessorInfo[$positionIndex]
            if ($positionAccessor.ComponentType -ne 5126 -or $positionAccessor.Type -cne 'VEC3') {
                Stop-GlbCheck ("$where POSITION accessor $positionIndex is not FLOAT VEC3.")
            }
            $mode = Get-GlbInt $primitive 'mode' ("$where") 4
            if ($mode -lt 0 -or $mode -gt 6) { Stop-GlbCheck ("$where has invalid primitive mode $mode.") }
            $elementCount = $positionAccessor.Count
            if (Test-GlbProp $primitive 'indices') {
                $indicesIndex = Get-GlbInt $primitive 'indices' ("$where") -1
                if ($indicesIndex -lt 0 -or $indicesIndex -ge $accessorInfo.Count) { Stop-GlbCheck ("$where indices accessor $indicesIndex is missing or out of range.") }
                $indicesAccessor = $accessorInfo[$indicesIndex]
                if ($indicesAccessor.Type -cne 'SCALAR' -or @(5121, 5123, 5125) -notcontains $indicesAccessor.ComponentType) {
                    Stop-GlbCheck ("$where indices accessor $indicesIndex is not an unsigned SCALAR.")
                }
                $elementCount = $indicesAccessor.Count
            }
            if ($mode -eq 4) {
                if (($elementCount % 3) -ne 0) { Stop-GlbCheck ("$where TRIANGLES element count $elementCount is not a multiple of 3.") }
                $triangleCount += [int]($elementCount / 3)
            } elseif ($mode -eq 5 -or $mode -eq 6) {
                if ($elementCount -ge 3) { $triangleCount += $elementCount - 2 }
            }
            if (Test-GlbProp $primitive 'material') {
                $materialIndex = Get-GlbInt $primitive 'material' ("$where") -1
                if ($materialIndex -lt 0 -or $materialIndex -ge $materials.Count) { Stop-GlbCheck ("$where references missing material $materialIndex.") }
            }
        }
    }

    $imageReports = New-Object System.Collections.ArrayList
    $embeddedImages = 0
    $readableImages = 0
    for ($i = 0; $i -lt $images.Count; $i++) {
        $image = $images[$i]
        if ($null -eq $image) { Stop-GlbCheck ("$Label image $i is null.") }
        if (Test-GlbProp $image 'bufferView') {
            $viewIndex = Get-GlbInt $image 'bufferView' ("$Label image $i") -1 -Required
            if ($viewIndex -lt 0 -or $viewIndex -ge $viewInfo.Count) { Stop-GlbCheck ("$Label image $i references missing bufferView $viewIndex.") }
            $view = $viewInfo[$viewIndex]
            $imageBytes = New-Object byte[] $view.Length
            [Array]::Copy($binBytes, $view.Offset, $imageBytes, 0, $view.Length)
            $mimeType = [string](Get-GlbProp $image 'mimeType')
            $kind = Get-GlbImageKind $imageBytes ("$Label image $i")
            if ($mimeType -and (($mimeType -ceq 'image/png' -and $kind -notlike 'png *') -or ($mimeType -ceq 'image/jpeg' -and $kind -cne 'jpeg'))) {
                Stop-GlbCheck ("$Label image $i mimeType is '$mimeType' but its bytes are '$kind'.")
            }
            $embeddedImages++
            $readableImages++
            [void]$imageReports.Add([pscustomobject]@{
                Index = $i; Embedded = $true; Readable = $true; Kind = $kind; Mime = $mimeType; Bytes = $imageBytes.Length; Uri = ''
            })
        } else {
            $uri = [string](Get-GlbProp $image 'uri')
            if ([string]::IsNullOrWhiteSpace($uri)) { Stop-GlbCheck ("$Label image $i has no bufferView and no uri.") }
            if ($uri.StartsWith('data:', [StringComparison]::OrdinalIgnoreCase)) {
                $comma = $uri.IndexOf(',')
                if ($comma -lt 0 -or $uri.Substring(0, $comma) -notmatch ';base64$') { Stop-GlbCheck ("$Label image $i data uri is not base64.") }
                try { $imageBytes = [Convert]::FromBase64String($uri.Substring($comma + 1)) } catch { Stop-GlbCheck ("$Label image $i data uri is not valid base64.") }
            } else {
                if ([string]::IsNullOrWhiteSpace($BaseDirectory)) { Stop-GlbCheck ("$Label image $i has external uri '$uri' and no base directory.") }
                $decodedUri = [Uri]::UnescapeDataString($uri)
                $candidate = if ([IO.Path]::IsPathRooted($decodedUri)) { $decodedUri } else { Join-Path $BaseDirectory $decodedUri }
                if (!(Test-Path -LiteralPath $candidate -PathType Leaf)) { Stop-GlbCheck ("$Label image $i external uri '$uri' is missing at '$candidate'.") }
                $imageBytes = [IO.File]::ReadAllBytes($candidate)
            }
            $mimeType = [string](Get-GlbProp $image 'mimeType')
            $kind = Get-GlbImageKind $imageBytes ("$Label image $i")
            $readableImages++
            [void]$imageReports.Add([pscustomobject]@{
                Index = $i; Embedded = $false; Readable = $true; Kind = $kind; Mime = $mimeType; Bytes = $imageBytes.Length; Uri = $uri
            })
        }
    }

    $animationReports = New-Object System.Collections.ArrayList
    for ($i = 0; $i -lt $animations.Count; $i++) {
        $animation = $animations[$i]
        if ($null -eq $animation) { Stop-GlbCheck ("$Label animation $i is null.") }
        $name = [string](Get-GlbProp $animation 'name')
        $samplers = @(Get-GlbArray $animation 'samplers')
        $channels = @(Get-GlbArray $animation 'channels')
        if ($samplers.Count -eq 0) { Stop-GlbCheck ("$Label animation $i has no samplers.") }
        if ($channels.Count -eq 0) { Stop-GlbCheck ("$Label animation $i has no channels.") }
        [double]$maxTime = [double]::NegativeInfinity
        for ($samplerIndex = 0; $samplerIndex -lt $samplers.Count; $samplerIndex++) {
            $sampler = $samplers[$samplerIndex]
            $where = "$Label animation $i sampler $samplerIndex"
            if ($null -eq $sampler) { Stop-GlbCheck ("$where is null.") }
            $inputIndex = Get-GlbInt $sampler 'input' ("$where") -1 -Required
            if ($inputIndex -lt 0 -or $inputIndex -ge $accessorInfo.Count) { Stop-GlbCheck ("$where input accessor $inputIndex is missing or out of range.") }
            $outputIndex = Get-GlbInt $sampler 'output' ("$where") -1 -Required
            if ($outputIndex -lt 0 -or $outputIndex -ge $accessorInfo.Count) { Stop-GlbCheck ("$where output accessor $outputIndex is missing or out of range.") }
            $inputAccessor = $accessorInfo[$inputIndex]
            $outputAccessor = $accessorInfo[$outputIndex]
            if ($inputAccessor.ComponentType -ne 5126 -or $inputAccessor.Type -cne 'SCALAR') { Stop-GlbCheck ("$where input accessor $inputIndex is not FLOAT SCALAR.") }
            if ($outputAccessor.Count -ne $inputAccessor.Count) { Stop-GlbCheck ("$where output accessor $outputIndex count $($outputAccessor.Count) does not match input accessor $inputIndex count $($inputAccessor.Count).") }
            $times = @(Read-GlbAccessorFloats $binBytes $inputAccessor ("$where input"))
            if ($times.Count -eq 0) { Stop-GlbCheck ("$where input accessor $inputIndex has no keyframes.") }
            foreach ($time in $times) {
                if ($time -lt 0) { Stop-GlbCheck ("$where input accessor $inputIndex has negative time $time.") }
                if ($time -gt $maxTime) { $maxTime = $time }
            }
        }
        for ($channelIndex = 0; $channelIndex -lt $channels.Count; $channelIndex++) {
            $channel = $channels[$channelIndex]
            $where = "$Label animation $i channel $channelIndex"
            if ($null -eq $channel) { Stop-GlbCheck ("$where is null.") }
            $samplerIndex = Get-GlbInt $channel 'sampler' ("$where") -1 -Required
            if ($samplerIndex -lt 0 -or $samplerIndex -ge $samplers.Count) { Stop-GlbCheck ("$where references missing sampler $samplerIndex.") }
            $target = Get-GlbProp $channel 'target'
            if ($null -eq $target) { Stop-GlbCheck ("$where has no target.") }
            if (Test-GlbProp $target 'node') {
                $nodeIndex = Get-GlbInt $target 'node' ("$where target") -1
                if ($nodeIndex -lt 0 -or $nodeIndex -ge $nodes.Count) { Stop-GlbCheck ("$where target references missing node $nodeIndex.") }
            }
            $path = [string](Get-GlbProp $target 'path')
            if ([string]::IsNullOrWhiteSpace($path)) { Stop-GlbCheck ("$where target has no path.") }
        }
        $length = if ([double]::IsNegativeInfinity($maxTime)) { 0.0 } else { $maxTime }
        [void]$animationReports.Add([pscustomobject]@{
            Index = $i
            Name = $name
            Length = [double]$length
            Channels = $channels.Count
            Samplers = $samplers.Count
        })
    }

    return [pscustomobject]@{
        Label = $Label
        Size = $Bytes.Length
        Generator = $generator
        Nodes = $nodes.Count
        Meshes = $meshes.Count
        Triangles = $triangleCount
        Materials = $materials.Count
        Textures = $textures.Count
        Images = @($imageReports.ToArray())
        EmbeddedImages = $embeddedImages
        ReadableImages = $readableImages
        Animations = @($animationReports.ToArray())
    }
}

function Write-DqixGlbReport {
    param($Report)
    Write-Output ('GLB: ' + $Report.Label)
    Write-Output ('SIZE: ' + $Report.Size + ' bytes')
    Write-Output ('GENERATOR: ' + $(if ([string]::IsNullOrWhiteSpace($Report.Generator)) { '(none)' } else { $Report.Generator }))
    Write-Output ('NODES: ' + $Report.Nodes)
    Write-Output ('MESHES: ' + $Report.Meshes)
    Write-Output ('TRIANGLES: ' + $Report.Triangles)
    Write-Output ('MATERIALS: ' + $Report.Materials)
    Write-Output ('TEXTURES: ' + $Report.Textures)
    $imageList = @($Report.Images)
    Write-Output ('IMAGES: count=' + $imageList.Count + ' embedded=' + $Report.EmbeddedImages + ' readable=' + $Report.ReadableImages)
    foreach ($image in $imageList) {
        $embeddedText = if ($image.Embedded) { 'true' } else { 'false' }
        $readableText = if ($image.Readable) { 'true' } else { 'false' }
        $line = 'IMAGE[' + $image.Index + ']: embedded=' + $embeddedText + ' readable=' + $readableText + ' kind=' + $image.Kind + ' bytes=' + $image.Bytes
        if ($image.Mime) { $line += ' mime=' + $image.Mime }
        if ($image.Uri) { $line += ' uri=' + $image.Uri }
        Write-Output $line
    }
    $animationList = @($Report.Animations)
    Write-Output ('ANIMATIONS: ' + $animationList.Count)
    foreach ($animation in $animationList) {
        $lengthText = [string]::Format([Globalization.CultureInfo]::InvariantCulture, '{0:0.######}', $animation.Length)
        $nameText = if ([string]::IsNullOrWhiteSpace($animation.Name)) { '(unnamed)' } else { $animation.Name }
        Write-Output ('ANIMATION[' + $animation.Index + ']: name=' + $nameText + ' length=' + $lengthText + 's channels=' + $animation.Channels + ' samplers=' + $animation.Samplers)
    }
}

function Assert-GlbSelf {
    param([bool]$Condition, [string]$Message)
    if (!$Condition) { throw ('GLB SELF-TEST FAIL: ' + $Message) }
    $script:GlbSelfChecks++
}

function Test-GlbMalformed {
    param([string]$Name, [byte[]]$Bytes, [string]$Needle)
    $message = $null
    try { [void](Read-DqixGlbBytes -Bytes $Bytes -Label $Name) } catch { $message = $_.Exception.Message }
    if ($null -eq $message) { throw ('GLB SELF-TEST FAIL: malformed ' + $Name + ' was accepted.') }
    if ($message.IndexOf($Needle, [StringComparison]::OrdinalIgnoreCase) -lt 0) {
        throw ('GLB SELF-TEST FAIL: malformed ' + $Name + ' error did not name "' + $Needle + '": ' + $message)
    }
    $script:GlbSelfChecks++
}

function Invoke-GlbReaderSelfTest {
    $script:GlbSelfChecks = 0
    $fixtureBase64 = @'
Z2xURgIAAABwBQAAsAQAAEpTT057ImFzc2V0Ijp7InZlcnNpb24iOiIyLjAiLCJnZW5lcmF0b3IiOiJEcWl4R2xiUmVhZGVyIHNlbGYtdGVzdCBmaXh0dXJlIn0sInNjZW5lIjowLCJzY2VuZXMiOlt7Im5vZGVzIjpbMF19XSwibm9kZXMiOlt7Im5hbWUiOiJyb290IiwiY2hpbGRyZW4iOlsxXX0seyJuYW1lIjoibWVzaE5vZGUiLCJtZXNoIjowfV0sIm1lc2hlcyI6W3sibmFtZSI6InRyaWFuZ2xlIiwicHJpbWl0aXZlcyI6W3siYXR0cmlidXRlcyI6eyJQT1NJVElPTiI6MH0sImluZGljZXMiOjEsIm1hdGVyaWFsIjowLCJtb2RlIjo0fV19XSwibWF0ZXJpYWxzIjpbeyJuYW1lIjoibWF0IiwicGJyTWV0YWxsaWNSb3VnaG5lc3MiOnsiYmFzZUNvbG9yVGV4dHVyZSI6eyJpbmRleCI6MH19fV0sInRleHR1cmVzIjpbeyJzb3VyY2UiOjB9XSwiaW1hZ2VzIjpbeyJtaW1lVHlwZSI6ImltYWdlL3BuZyIsImJ1ZmZlclZpZXciOjJ9XSwiYW5pbWF0aW9ucyI6W3sibmFtZSI6ImNsaXAiLCJzYW1wbGVycyI6W3siaW5wdXQiOjIsIm91dHB1dCI6MywiaW50ZXJwb2xhdGlvbiI6IkxJTkVBUiJ9XSwiY2hhbm5lbHMiOlt7InNhbXBsZXIiOjAsInRhcmdldCI6eyJub2RlIjoxLCJwYXRoIjoidHJhbnNsYXRpb24ifX1dfV0sImFjY2Vzc29ycyI6W3siYnVmZmVyVmlldyI6MCwiY29tcG9uZW50VHlwZSI6NTEyNiwiY291bnQiOjMsInR5cGUiOiJWRUMzIiwibWluIjpbMCwwLDBdLCJtYXgiOlsxLDEsMF19LHsiYnVmZmVyVmlldyI6MSwiY29tcG9uZW50VHlwZSI6NTEyMywiY291bnQiOjMsInR5cGUiOiJTQ0FMQVIifSx7ImJ1ZmZlclZpZXciOjMsImNvbXBvbmVudFR5cGUiOjUxMjYsImNvdW50IjozLCJ0eXBlIjoiU0NBTEFSIiwibWluIjpbMF0sIm1heCI6WzEuMjVdfSx7ImJ1ZmZlclZpZXciOjQsImNvbXBvbmVudFR5cGUiOjUxMjYsImNvdW50IjozLCJ0eXBlIjoiVkVDMyJ9XSwiYnVmZmVyVmlld3MiOlt7ImJ1ZmZlciI6MCwiYnl0ZU9mZnNldCI6MCwiYnl0ZUxlbmd0aCI6MzZ9LHsiYnVmZmVyIjowLCJieXRlT2Zmc2V0IjozNiwiYnl0ZUxlbmd0aCI6Nn0seyJidWZmZXIiOjAsImJ5dGVPZmZzZXQiOjQ0LCJieXRlTGVuZ3RoIjo3MH0seyJidWZmZXIiOjAsImJ5dGVPZmZzZXQiOjExNiwiYnl0ZUxlbmd0aCI6MTJ9LHsiYnVmZmVyIjowLCJieXRlT2Zmc2V0IjoxMjgsImJ5dGVMZW5ndGgiOjM2fV0sImJ1ZmZlcnMiOlt7ImJ5dGVMZW5ndGgiOjE2NH1dfSCkAAAAQklOAAAAAAAAAAAAAAAAAAAAgD8AAAAAAAAAAAAAAAAAAIA/AAAAAAAAAQACAAAAiVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGP4z8DwHwAFAAH/iZk9HQAAAABJRU5ErkJgggAAAAAAAAAAAD8AAKA/AAAAAAAAAAAAAAAAzczMPQAAAAAAAAAAzcxMPgAAAAAAAAAA
'@
    $fixture = [Convert]::FromBase64String(($fixtureBase64 -replace '\s+', ''))
    $report = Read-DqixGlbBytes -Bytes $fixture -Label 'self-test fixture'
    Write-DqixGlbReport $report
    Assert-GlbSelf ($report.Nodes -eq 2) 'fixture node count is 2'
    Assert-GlbSelf ($report.Meshes -eq 1) 'fixture mesh count is 1'
    Assert-GlbSelf ($report.Triangles -eq 1) 'fixture triangle count is 1'
    Assert-GlbSelf ($report.Materials -eq 1) 'fixture material count is 1'
    Assert-GlbSelf ($report.Textures -eq 1) 'fixture texture count is 1'
    Assert-GlbSelf (@($report.Images).Count -eq 1 -and $report.EmbeddedImages -eq 1 -and $report.ReadableImages -eq 1) 'fixture has one embedded readable image'
    Assert-GlbSelf (@($report.Animations).Count -eq 1 -and [Math]::Abs($report.Animations[0].Length - 1.25) -lt 0.000001) 'fixture has one 1.25 second animation'

    $badMagic = [byte[]]$fixture.Clone()
    $badMagic[0] = [byte][char]'X'
    Test-GlbMalformed 'bad-magic.glb' $badMagic 'magic'

    $badLength = [byte[]]$fixture.Clone()
    [Buffer]::BlockCopy([BitConverter]::GetBytes([uint32]($fixture.Length - 4)), 0, $badLength, 8, 4)
    Test-GlbMalformed 'bad-length.glb' $badLength 'declared length'

    $badChunk = [byte[]]$fixture.Clone()
    [Buffer]::BlockCopy([BitConverter]::GetBytes([uint32]0x7FFFFFF0), 0, $badChunk, 12, 4)
    Test-GlbMalformed 'bad-chunk.glb' $badChunk 'chunk 0'

    $badImage = [byte[]]$fixture.Clone()
    $pngAt = -1
    $signature = @(0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A)
    for ($i = 0; $i -le $badImage.Length - 8; $i++) {
        $match = $true
        for ($j = 0; $j -lt 8; $j++) { if ($badImage[$i + $j] -ne $signature[$j]) { $match = $false; break } }
        if ($match) { $pngAt = $i; break }
    }
    if ($pngAt -lt 0) { throw 'GLB SELF-TEST FAIL: PNG signature not found in fixture.' }
    $badImage[$pngAt] = 0
    Test-GlbMalformed 'bad-image.glb' $badImage 'image 0'

    Write-Output ('PASS: GLB reader self-test: ' + $script:GlbSelfChecks + ' checks, fixture nodes=2 meshes=1 triangles=1 images=1 animations=1 clip=1.25s.')
}

try {
    if ([string]::IsNullOrWhiteSpace($Path)) {
        Invoke-GlbReaderSelfTest
        exit 0
    }
    if (!(Test-Path -LiteralPath $Path -PathType Leaf)) { Stop-GlbCheck ("file not found: " + $Path) }
    $resolved = (Resolve-Path -LiteralPath $Path).Path
    $bytes = [IO.File]::ReadAllBytes($resolved)
    $report = Read-DqixGlbBytes -Bytes $bytes -Label $resolved -BaseDirectory (Split-Path -Parent $resolved)
    Write-DqixGlbReport $report
    Write-Output ('PASS: GLB reader accepted ' + $resolved)
    exit 0
} catch {
    Write-Output ('FAIL: ' + $_.Exception.Message)
    exit 1
}
