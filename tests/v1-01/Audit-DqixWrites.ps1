# Inventory application-managed writes in the compiled C# set, with the destination expression.
# Scans the files DqixDesktop.csproj compiles: root *.cs minus the PowerShell-bound six and Test-*.cs,
# plus src/DqixDesktop/{,Preparation,Workspace,Shell}/*.cs.
# Prints CSV: file,line,kind,call,destination,class
#   class is one of: system-temp, appdata, beside-exe, workspace, cache, caller-path, source-input
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$exclude = @('DqixModelResources.cs','DqixTextureCatalog.cs','DqixTextureExport.cs','DqixTextureViewer.cs','DqixViewerStartup.cs','DqixResearchStore.cs')
$files = New-Object System.Collections.ArrayList
Get-ChildItem -LiteralPath $root -Filter *.cs -File | Where-Object { $exclude -notcontains $_.Name -and $_.Name -notlike 'Test-*' } | ForEach-Object { [void]$files.Add($_.FullName) }
$srcRoot = Join-Path $root 'src/DqixDesktop'
if (Test-Path -LiteralPath $srcRoot) {
    Get-ChildItem -LiteralPath $srcRoot -Recurse -Filter *.cs -File | Where-Object { $_.FullName -notmatch '[\\/](bin|obj)[\\/]' -and $exclude -notcontains $_.Name -and $_.Name -notlike 'Test-*' } | ForEach-Object { [void]$files.Add($_.FullName) }
}

$rules = @(
    @{ Kind = 'temp-path'; Pattern = 'Path\.GetTempPath|GetTempFileName' },
    @{ Kind = 'appdata';   Pattern = 'LocalApplicationData|ApplicationData|SpecialFolder' },
    @{ Kind = 'cwd';       Pattern = 'GetCurrentDirectory' },
    @{ Kind = 'write';     Pattern = 'File\.(WriteAllText|WriteAllBytes|WriteAllLines|AppendAllText|AppendAllLines|Create|Copy|Move|Delete)\b' },
    @{ Kind = 'dir';       Pattern = 'Directory\.(CreateDirectory|Delete|Move)\b' },
    @{ Kind = 'stream';    Pattern = 'new (System\.IO\.)?(FileStream|StreamWriter)\(' },
    @{ Kind = 'process';   Pattern = 'Process\.Start|ProcessStartInfo|process\.Start\(\)' },
    @{ Kind = 'basedir';   Pattern = 'BaseDirectory|ExecutablePath|Application\.StartupPath' }
)

function FirstArgument([string]$line, [string]$pattern) {
    $match = [regex]::Match($line, $pattern)
    if (-not $match.Success) { return '' }
    $open = $line.IndexOf('(', $match.Index)
    if ($open -lt 0) { return '' }
    $depth = 0
    $text = ''
    for ($i = $open; $i -lt $line.Length; $i++) {
        $ch = $line[$i]
        if ($ch -eq '(') { $depth++; if ($depth -eq 1) { continue } }
        if ($ch -eq ')') { $depth--; if ($depth -eq 0) { break } }
        if ($ch -eq ',' -and $depth -eq 1) { break }
        $text += $ch
    }
    return $text.Trim()
}

function Classify([string]$destination, [string]$kind) {
    if ($kind -eq 'temp-path') { return 'system-temp' }
    if ($kind -eq 'appdata') { return 'appdata' }
    if ($kind -eq 'basedir') { return 'beside-exe' }
    if ($kind -eq 'cwd') { return 'beside-exe' }
    if ($destination -match 'GetTempPath|GetTempFileName') { return 'system-temp' }
    if ($destination -match 'LocalApplicationData|ApplicationData|SpecialFolder') { return 'appdata' }
    if ($destination -match 'BaseDirectory|ExecutablePath|Application\.StartupPath|codeRoot|codeDirectory|CodeDirectory') { return 'beside-exe' }
    if ($destination -match '[Cc]ache') { return 'cache' }
    if ($destination -match 'workspace|Workspace|scope|Scope|build|Build|root|Root|generation|basket|\.partial') { return 'workspace' }
    return 'caller-path'
}

'file,line,kind,call,destination,class'
$counts = @{}
foreach ($path in $files) {
    $rel = $path.Substring($root.Length + 1).Replace('\', '/')
    $number = 0
    foreach ($line in [System.IO.File]::ReadAllLines($path)) {
        $number++
        $trim = $line.Trim()
        if ($trim.StartsWith('//')) { continue }
        foreach ($rule in $rules) {
            if ($line -notmatch $rule.Pattern) { continue }
            $call = $rule.Kind
            $destination = ''
            if ($rule.Kind -eq 'write' -or $rule.Kind -eq 'dir' -or $rule.Kind -eq 'stream') {
                $destination = FirstArgument $line $rule.Pattern
            } elseif ($rule.Kind -eq 'basedir') {
                $destination = 'AppContext.BaseDirectory'
            } elseif ($rule.Kind -eq 'temp-path') {
                $destination = 'Path.GetTempPath()'
            } elseif ($rule.Kind -eq 'appdata') {
                $destination = 'Environment.GetFolderPath(SpecialFolder)'
            }
            $class = Classify $destination $rule.Kind
            $quote = { param($s) '"' + ($s -replace '"', "'") + '"' }
            $row = '{0},{1},{2},{3},{4}' -f $rel, $number, $rule.Kind, (& $quote $destination), (& $quote $class)
            $row
            if ($counts.ContainsKey($class)) { $counts[$class]++ } else { $counts[$class] = 1 }
            break
        }
    }
}
[Console]::Error.WriteLine('files {0}' -f $files.Count)
foreach ($key in ($counts.Keys | Sort-Object)) { [Console]::Error.WriteLine($key + ' ' + $counts[$key]) }
