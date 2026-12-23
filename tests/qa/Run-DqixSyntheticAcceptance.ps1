# QA-05: run the committed synthetic dataset through the real program.
#
# The dataset under tests/qa/synthetic holds no Dragon Quest IX content. It is a quad model, a
# one-colour texture bank, a still clip, a package that carries those files, and a two-word text
# table. This runner gives them to the same decode and export paths the window uses, so these
# checks work with no ROM and no prepared workspace, and finish in seconds.
#
# It supplements real-ROM acceptance and never replaces it: it cannot prove a game asset, a map, a
# sequence, a movie, the GUI, or the artifact itself.
#
# One line:
#   powershell -NoProfile -STA -ExecutionPolicy Bypass -File tests/qa/Run-DqixSyntheticAcceptance.ps1 -Exe <build>\DQIXAssetExplorer.exe
#
# -SkipManaged checks leaves out the two exports that have no command-line switch (OBJ and text),
# which run in this process from the same sources. Everything else runs the given executable.
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [string]$Dataset,
    [string]$Receipt,
    [switch]$SkipManaged
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ([String]::IsNullOrEmpty($Dataset)) { $Dataset = Join-Path $PSScriptRoot 'synthetic' }
$Dataset = [IO.Path]::GetFullPath($Dataset)
$Exe = [IO.Path]::GetFullPath($Exe)
if (!(Test-Path -LiteralPath $Exe)) { throw "No executable at $Exe" }
if (!(Test-Path -LiteralPath $Dataset)) { throw "No dataset at $Dataset; build it with New-DqixSyntheticDataset.ps1." }

$log = [Collections.Generic.List[string]]::new()
$checks = 0
$failed = 0
function Say([string]$Line) { Write-Output $Line; $log.Add($Line) }
function Check([string]$Name, [bool]$Value, [string]$Fact) {
    $script:checks++
    if ($Value) {
        Say "PASS $Name :: $Fact"
    } else {
        $script:failed++
        Say "FAIL $Name :: $Fact"
    }
}

$run = Join-Path ([IO.Path]::GetTempPath()) ('dqix-synthetic-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
function Invoke-Exe {
    param([string[]]$Arguments)
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = $Exe
    $info.Arguments = ($Arguments | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) -join ' '
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $process = [System.Diagnostics.Process]::Start($info)
    $out = $process.StandardOutput.ReadToEndAsync()
    $err = $process.StandardError.ReadToEndAsync()
    if (-not $process.WaitForExit(180000)) {
        try { $process.Kill() } catch { }
        return @{ Exit = 'timeout'; Out = $out.Result; Err = $err.Result }
    }
    return @{ Exit = $process.ExitCode; Out = $out.Result; Err = $err.Result }
}
function Get-Sha([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($Path))) -replace '-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}

try {
    $file = Get-Item -LiteralPath $Exe
    $exeSha = Get-Sha $Exe
    Say "EXE: $Exe"
    Say "EXE SIZE: $($file.Length) bytes"
    Say "EXE SHA256: $exeSha"
    Say "DATASET: $Dataset"

    # 1. The dataset matches its own record, and it really is made of synthetic files.
    $manifest = Get-Content -LiteralPath (Join-Path $Dataset 'MANIFEST.json') -Raw | ConvertFrom-Json
    $drift = @()
    $total = 0
    foreach ($entry in $manifest.files) {
        $path = Join-Path $Dataset $entry.path
        if (!(Test-Path -LiteralPath $path)) { $drift += "missing $($entry.path)"; continue }
        $bytes = (Get-Item -LiteralPath $path).Length
        $total += $bytes
        if ($bytes -ne $entry.bytes -or (Get-Sha $path) -ne $entry.sha256) { $drift += "changed $($entry.path)" }
    }
    Check 'dataset matches its manifest' ($drift.Count -eq 0 -and $manifest.containsGameData -eq $false) ("$($manifest.files.Count) files, $total bytes" + $(if ($drift.Count) { '; ' + ($drift -join ', ') } else { '' }))
    Say "DATASET BYTES: $(([IO.File]::ReadAllBytes((Join-Path $Dataset 'pack.narc'))).Length) in pack.narc"

    # 2. The model and its sibling bank decode through the reader the window uses.
    if (!$SkipManaged) {
        # The app sources are compiled by the project's own script at the repository root.
        if ($null -eq ('DqixNsbmd' -as [type])) { . (Join-Path $PSScriptRoot '..\..\scripts\CompileAll2.ps1') }
        $model = [DqixNsbmd]::ReadWithTextures((Join-Path $Dataset 'unit.nsbmd'))
        # The shape holds a triangle list: six indices for the quad's two triangles.
        Check 'the model decodes to one node, one shape and two triangles' `
            ($model.Nodes.Count -eq 1 -and $model.Shapes.Count -eq 1 -and $model.Shapes[0].Triangles.Count -eq 6 -and $model.VertexCount -eq 4) `
            ("nodes=$($model.Nodes.Count) shapes=$($model.Shapes.Count) indices=$($model.Shapes[0].Triangles.Count) vertices=$($model.VertexCount)")
        Check 'the sibling bank binds the named texture' `
            ($model.Materials[0].TextureName -ceq 'unit' -and $model.Textures.Count -eq 1 -and $model.Textures[0].Width -gt 0) `
            ("texture=$($model.Materials[0].TextureName) bank=$($model.Textures.Count) width=$($model.Textures[0].Width) height=$($model.Textures[0].Height)")
        $clip = [DqixNsbca]::Read([IO.File]::ReadAllBytes((Join-Path $Dataset 'unit.nsbca')), 'unit.nsbca')
        Check 'the clip decodes with a known frame count and one track' `
            ($clip.Count -eq 1 -and $clip[0].Frames -eq 4 -and $clip[0].Tracks.Count -eq 1) `
            ("clips=$($clip.Count) frames=$($clip[0].Frames) tracks=$($clip[0].Tracks.Count)")

        # 3. OBJ export: the same geometry written for a 3D editor.
        $objDir = Join-Path $run 'obj'
        $summary = [DqixNsbmdExport]::Export((Join-Path $Dataset 'unit.nsbmd'), $objDir)
        $objText = [IO.File]::ReadAllText((Join-Path $objDir 'unit.obj'))
        $vertexLines = @($objText -split "`n" | Where-Object { $_ -match '^v ' }).Count
        $faceLines = @($objText -split "`n" | Where-Object { $_ -match '^f ' }).Count
        Check 'OBJ export writes the quad, its material library and a skeleton' `
            ($vertexLines -eq 4 -and $faceLines -eq 2 -and $objText.Contains('mtllib unit.mtl') -and (Test-Path -LiteralPath (Join-Path $objDir 'unit.skeleton.json'))) `
            ("vertices=$vertexLines faces=$faceLines summary=$($summary.Trim())")

        # 4. Text export: the two invented strings as text, JSON and CSV.
        $textDir = Join-Path $run 'text'
        $textSummary = [DqixTextActions]::Export((Join-Path $Dataset 'strings.bin'), $textDir)
        $textDocument = Get-Content -LiteralPath (Join-Path $textDir 'strings.json') -Raw | ConvertFrom-Json
        $textRows = @($textDocument.strings)
        $textTable = [DqixTextTable]::Read([IO.File]::ReadAllBytes((Join-Path $Dataset 'strings.bin')), 'strings.bin')
        [IO.File]::WriteAllText((Join-Path $run 'records.csv'), [DqixTextRecords]::Csv($textTable), (New-Object Text.UTF8Encoding($false)))
        $csv = [IO.File]::ReadAllLines((Join-Path $run 'records.csv'))
        Check 'text export writes the strings as text, JSON and CSV' `
            ($textTable.Strings.Count -eq 2 -and $textTable.Strings[0] -ceq 'Hello' -and $textRows.Count -eq 2 -and $textRows[1].text -ceq 'World' -and $csv.Count -eq 3 -and $csv[0].StartsWith('table,recordIndex')) `
            ("$($textSummary.Trim()) strings=$($textTable.Strings.Count) jsonRows=$($textRows.Count) csvRows=$($csv.Count - 1)")
    }

    # 5. glTF export through the executable: the model, its clip and the decoded texture.
    $gltfDir = Join-Path $run 'gltf'
    $gltf = Invoke-Exe @('-Gltf', (Join-Path $Dataset 'unit.nsbmd'), '-Clip', (Join-Path $Dataset 'unit.nsbca'), '-Out', $gltfDir)
    $summaryLine = ($gltf.Out -split "`r?`n" | Where-Object { $_ -match '^glTF 2\.0:' } | Select-Object -First 1)
    Check 'glTF export exits 0 and names what it wrote' ($gltf.Exit -eq 0 -and $summaryLine) "exit=$($gltf.Exit) $summaryLine"
    $gltfPath = Join-Path $gltfDir 'unit.gltf'
    $pngPath = Join-Path $gltfDir 'images\unit.png'
    $gltfBytes = if (Test-Path -LiteralPath $gltfPath) { (Get-Item -LiteralPath $gltfPath).Length } else { 0 }
    Check 'the export writes the glTF, its buffer and the texture PNG' `
        ((Test-Path -LiteralPath $gltfPath) -and (Test-Path -LiteralPath (Join-Path $gltfDir 'unit.bin')) -and (Test-Path -LiteralPath $pngPath)) `
        ("gltf=$gltfBytes bytes")
    if (Test-Path -LiteralPath $gltfPath) {
        $json = Get-Content -LiteralPath $gltfPath -Raw | ConvertFrom-Json
        $p = @($json.meshes)[0].primitives[0]
        $hasMaterial = $null -ne $p.PSObject.Properties['material']
        Check 'the glTF parses and carries one mesh of two triangles with a texture' `
            ($json.asset.version -eq '2.0' -and @($json.meshes).Count -eq 1 -and $json.accessors[$p.indices].count -eq 6 -and $hasMaterial -and @($json.images).Count -eq 1) `
            ("meshes=$(@($json.meshes).Count) indices=$($json.accessors[$p.indices].count) images=$(@($json.images).Count) materials=$(@($json.materials).Count)")
        $animationCount = if ($null -ne $json.PSObject.Properties['animations']) { @($json.animations).Count } else { 0 }
        Check 'the glTF animation came from the clip' ($animationCount -eq 1) "animations=$animationCount"
        $bom = [IO.File]::ReadAllBytes($gltfPath)[0..2]
        Check 'the glTF has no byte order mark' (!($bom[0] -eq 0xEF -and $bom[1] -eq 0xBB -and $bom[2] -eq 0xBF)) ("first bytes=" + (($bom | ForEach-Object { $_.ToString('x2') }) -join ''))
    }
    if (Test-Path -LiteralPath $pngPath) {
        Add-Type -AssemblyName System.Drawing
        $image = [Drawing.Bitmap]::FromFile($pngPath)
        try {
            $pixel = $image.GetPixel(2, 2)
            # The reader expands 15-bit colour by shifting 5 bits by 3: 16 becomes 128.
            $expected = 128
            Check 'the PNG decodes to the palette colour, not a blank image' `
                ($image.Width -ge 4 -and [Math]::Abs($pixel.R - $expected) -le 1 -and [Math]::Abs($pixel.G - $expected) -le 1 -and [Math]::Abs($pixel.B - $expected) -le 1) `
                ("size=$($image.Width)x$($image.Height) pixel=$($pixel.R),$($pixel.G),$($pixel.B) expected=$expected,$expected,$expected")
        } finally { $image.Dispose() }
    }

    # 6. A package: the same model, bank, clip and text inside a NARC.
    $probe = Invoke-Exe @('-ArchiveProbe', (Join-Path $Dataset 'pack.narc'))
    $probeText = $probe.Out
    $memberLines = @($probeText -split "`r?`n" | Where-Object { $_ -match '^member ' }).Count
    Check 'the package lists its four named members' `
        ($probe.Exit -eq 0 -and $probeText -match 'kind: NARC' -and $probeText -match 'named: 4' -and $memberLines -eq 4) `
        ("exit=$($probe.Exit) members=$memberLines " + (($probeText -split "`r?`n" | Where-Object { $_ -match '^(kind|named|members):' }) -join ' '))
    $memberPath = Join-Path $run 'member.nsbmd'
    $member = Invoke-Exe @('-ArchiveMember', (Join-Path $Dataset 'pack.narc'), '-Index', '0', '-Out', $memberPath)
    Check 'the extracted member is the model byte for byte' `
        ($member.Exit -eq 0 -and (Test-Path -LiteralPath $memberPath) -and (Get-Sha $memberPath) -eq $manifest.files[0].sha256) `
        ("exit=$($member.Exit) sha=$((Get-Sha $memberPath).Substring(0, 16)) expected=$($manifest.files[0].sha256.Substring(0, 16))")

    # 7. A damaged copy is refused by name and writes no destination (QA-21 / F-07 shape).
    $bad = Join-Path $run 'damaged.nsbmd'
    $bytes = [IO.File]::ReadAllBytes((Join-Path $Dataset 'unit.nsbmd'))
    for ($i = 32; $i -lt 48; $i++) { $bytes[$i] = 0xDE }
    [IO.File]::WriteAllBytes($bad, $bytes)
    $badOut = Join-Path $run 'damaged-out'
    $damaged = Invoke-Exe @('-Gltf', $bad, '-Out', $badOut)
    $badText = $damaged.Err + $damaged.Out
    Check 'a damaged model is refused by name and leaves no destination' `
        ($damaged.Exit -ne 0 -and !(Test-Path -LiteralPath $badOut) -and $badText -match 'MDL0|InvalidData|not a|declares') `
        ("exit=$($damaged.Exit) destination=$(Test-Path -LiteralPath $badOut) " + (($badText -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -First 1)))

    # 8. A used destination is refused with one sentence (QA-23 part b).
    $reuse = Invoke-Exe @('-Gltf', (Join-Path $Dataset 'unit.nsbmd'), '-Out', $gltfDir)
    $reuseText = $reuse.Err + $reuse.Out
    Check 'a second export into a used folder is refused' ($reuse.Exit -ne 0 -and $reuseText -match 'already holds files') `
        ("exit=$($reuse.Exit) " + (($reuseText -split "`r?`n" | Where-Object { $_.Trim() } | Select-Object -First 1)))

    if ($failed -eq 0) {
        Say "SYNTHETIC ACCEPTANCE: PASS ($checks checks)"
    } else {
        Say "SYNTHETIC ACCEPTANCE: FAIL ($failed of $checks checks)"
    }
    if (![String]::IsNullOrEmpty($Receipt)) {
        $header = @(
            "Synthetic acceptance, QA-05, $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')",
            "EXE: $Exe",
            "EXE SHA256: $exeSha",
            "DATASET: $Dataset",
            ''
        )
        [IO.File]::WriteAllLines([IO.Path]::GetFullPath($Receipt), ($header + $log), (New-Object Text.UTF8Encoding($false)))
        Say "RECEIPT: $([IO.Path]::GetFullPath($Receipt))"
    }
    if ($failed -ne 0) { exit 1 }
} finally {
    Remove-Item -LiteralPath $run -Recurse -Force -ErrorAction SilentlyContinue
}
