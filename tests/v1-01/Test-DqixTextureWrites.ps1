# INF texture write containment. The application's own texture writers run on a real library PNG:
# a thumbnail, a derivative copy, a derivative thumbnail, and the selection export. Every path it
# prints must be under the workspace, and the private TEMP, LOCALAPPDATA, current directory and
# install folder must stay unchanged. A junction destination must be refused before a byte is written.
#
#   powershell.exe -NoProfile -ExecutionPolicy Bypass -File tests\v1-01\Test-DqixTextureWrites.ps1
param(
    [string]$Workspace = 'C:\Users\johnn\Desktop\dqix-ws-nops2\a5bbe96f69256d97\b-7cba6c682658',
    [string]$App = (Join-Path (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)) 'src\DqixDesktop\bin\Release\net10.0-windows\DQIXAssetExplorer.dll'),
    [string]$Dotnet = (Join-Path $env:LOCALAPPDATA 'dotnet10\dotnet.exe')
)
$ErrorActionPreference = 'Stop'
if (-not (Test-Path $Dotnet)) { $Dotnet = 'dotnet' }
if (-not (Test-Path $App)) { throw "Build the application first: $App" }
if (-not (Test-Path $Workspace)) { throw "The prepared workspace is missing: $Workspace" }
Add-Type -AssemblyName System.Drawing

$run = Join-Path (Join-Path $env:TEMP 'v1-01') ('tex-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
$privateTemp = Join-Path $run 'systmp'
$privateLocal = Join-Path $run 'localappdata'
$cwd = Join-Path $run 'cwd'
$out = Join-Path $Workspace 'Diagnostics\texture-write-proof'
$link = Join-Path $Workspace ('Diagnostics\junction-' + [Guid]::NewGuid().ToString('N').Substring(0, 6))
$target = Join-Path $run 'target'
foreach ($folder in @($run, $privateTemp, $privateLocal, $cwd, $target)) { New-Item -ItemType Directory -Force -Path $folder | Out-Null }
if (Test-Path -LiteralPath $out) { [IO.Directory]::Delete($out, $true) }

$script:checks = 0
function Assert([string]$Name, [bool]$Ok, [string]$Detail) {
    if (-not $Ok) { throw "FAIL: $Name $Detail" }
    $script:checks++
    Write-Host "PASS: $Name"
}
function Tree([string]$Root) {
    $map = @{}
    if (-not (Test-Path $Root)) { return $map }
    foreach ($file in Get-ChildItem -LiteralPath $Root -Recurse -File -Force -ErrorAction SilentlyContinue) {
        $map[$file.FullName] = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash + ':' + $file.Length
    }
    return $map
}
function RunProbe([string[]]$Arguments, [string]$Log) {
    $err = $Log + '.err.txt'
    $process = Start-Process -FilePath $Dotnet -ArgumentList $Arguments -WorkingDirectory $cwd `
        -Wait -PassThru -NoNewWindow -RedirectStandardOutput $Log -RedirectStandardError $err
    $text = (Get-Content -LiteralPath $Log -Raw -ErrorAction SilentlyContinue) + (Get-Content -LiteralPath $err -Raw -ErrorAction SilentlyContinue)
    return @{ Code = $process.ExitCode; Text = $text }
}

$install = Split-Path -Parent (Resolve-Path $App)
$installBefore = Tree $install
$appDataBefore = @(Get-ChildItem $env:APPDATA -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.Name } | Sort-Object)
$profileBefore = @(Get-ChildItem $env:USERPROFILE -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.Name } | Sort-Object)

$oldTemp = $env:TEMP; $oldTmp = $env:TMP; $oldLocal = $env:LOCALAPPDATA
$env:TEMP = $privateTemp; $env:TMP = $privateTemp; $env:LOCALAPPDATA = $privateLocal
$probe = $null
try {
    $probe = RunProbe @($App, '-TextureWriteProbe', $out, '-Workspace', $Workspace) (Join-Path $run 'texture.txt')
} finally {
    $env:TEMP = $oldTemp; $env:TMP = $oldTmp; $env:LOCALAPPDATA = $oldLocal
}
Write-Host $probe.Text
Assert 'the texture write probe exits 0' ($probe.Code -eq 0) ("exit " + $probe.Code + ": " + $probe.Text)
$source = [regex]::Match($probe.Text, 'source: (.+)').Groups[1].Value.Trim()
Assert 'the probe named its library source' ($source.Length -gt 0 -and (Test-Path -LiteralPath $source)) $source
$written = @([regex]::Matches($probe.Text, '(?m)^wrote: (.+)$') | ForEach-Object { $_.Groups[1].Value.Trim() })
Assert 'the probe wrote a thumbnail, a derivative and a derivative thumbnail' ($written.Count -eq 3) ($written -join ',')
foreach ($path in $written) {
    Assert ('the write is under the workspace: ' + (Split-Path -Leaf $path)) ($path.StartsWith($Workspace, [StringComparison]::OrdinalIgnoreCase)) $path
    Assert ('the write exists: ' + (Split-Path -Leaf $path)) (Test-Path -LiteralPath $path) $path
}
$original = [System.Drawing.Image]::FromFile($source)
$thumbnail = [System.Drawing.Image]::FromFile($written[0])
try { Assert 'the thumbnail is smaller than its source' ($thumbnail.Width -lt $original.Width -or $thumbnail.Height -lt $original.Height) ($thumbnail.Width.ToString() + 'x' + $thumbnail.Height.ToString()) }
finally { $thumbnail.Dispose(); $original.Dispose() }
$derived = Get-FileHash -LiteralPath $written[1] -Algorithm SHA256
$sourceHash = Get-FileHash -LiteralPath $source -Algorithm SHA256
Assert 'the derivative keeps the source bytes' ($derived.Hash -eq $sourceHash.Hash) 'hash differs'
Assert 'the probe reports its export or names why it skipped' ($probe.Text -match 'exported: [0-9]+ asset|export skipped') 'no export line'

# A junction inside the workspace must not carry a thumbnail out of it.
New-Item -ItemType Junction -Path $link -Target $target -ErrorAction Stop | Out-Null
$linked = RunProbe @($App, '-TextureWriteProbe', (Join-Path $link 'thumb.png'), '-Junction', '-Workspace', $Workspace) (Join-Path $run 'junction.txt')
Assert 'a junction destination is refused' ($linked.Code -eq 0 -and $linked.Text -match 'refused') ("exit " + $linked.Code + ": " + $linked.Text)
Assert 'the junction target stays empty' ((Get-ChildItem $target -Recurse -File -ErrorAction SilentlyContinue).Count -eq 0) 'a file appeared'
[IO.Directory]::Delete($link)

Assert 'the private TEMP folder stayed empty' ((Tree $privateTemp).Count -eq 0) 'files in TEMP'
Assert 'the private LOCALAPPDATA folder stayed empty' ((Tree $privateLocal).Count -eq 0) 'files in LOCALAPPDATA'
Assert 'the current directory stayed empty' ((Tree $cwd).Count -eq 0) ((Tree $cwd).Keys -join ',')
$installAfter = Tree $install
$changed = @($installAfter.Keys | Where-Object { -not $installBefore.ContainsKey($_) -or $installAfter[$_] -ne $installBefore[$_] })
Assert 'the install folder did not change' ($changed.Count -eq 0) ($changed -join ',')
$appDataAfter = @(Get-ChildItem $env:APPDATA -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.Name } | Sort-Object)
$profileAfter = @(Get-ChildItem $env:USERPROFILE -Force -ErrorAction SilentlyContinue | ForEach-Object { $_.Name } | Sort-Object)
Assert 'no new folder appeared in APPDATA' ((@($appDataAfter | Where-Object { $appDataBefore -notcontains $_ })).Count -eq 0) 'new folder'
Assert 'no new folder appeared in the user profile' ((@($profileAfter | Where-Object { $profileBefore -notcontains $_ })).Count -eq 0) 'new folder'

# Remove what this proof wrote, except the evidence log under TEMP.
[IO.Directory]::Delete($out, $true)
Get-ChildItem (Join-Path $Workspace 'Exports') -Directory -Filter 'texture-probe-*' -ErrorAction SilentlyContinue | ForEach-Object { [IO.Directory]::Delete($_.FullName, $true) }
Write-Host ''
Write-Host ("PASS: {0} texture write checks. Evidence: {1}" -f $script:checks, $run)
exit 0
