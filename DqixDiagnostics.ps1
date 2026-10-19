<#
.SYNOPSIS
Diagnostics helpers for startup/preparation failures (Wave 1 R1).
#>
function Redact-DqixText {
    param([string]$Text)
    if ([string]::IsNullOrEmpty($Text)) { return $Text }
    $t = [regex]::Replace($Text, '[A-Za-z]:\\[^\r\n"]*', '<path>')
    $t = [regex]::Replace($t, '\\Users\\[^\\]+', '\<user>', [System.Text.RegularExpressions.RegexOptions]::IgnoreCase)
    return $t
}

function Get-DqixDiagnosticLogDirectory {
    param([Parameter(Mandatory)][string]$PortableRoot)
    $dir = Join-Path $PortableRoot 'diagnostics'
    if (!(Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
    return $dir
}

function Write-DqixDiagnostic {
    param(
        [Parameter(Mandatory)][string]$PortableRoot,
        [Parameter(Mandatory)][string]$Stage,
        [Parameter(Mandatory)][string]$Message,
        [string[]]$Nested
    )
    $dir = Get-DqixDiagnosticLogDirectory -PortableRoot $PortableRoot
    $id = [Guid]::NewGuid().ToString()
    $ts = (Get-Date).ToUniversalTime().ToString('o')
    $record = [ordered]@{
        errorId = $id
        stage = $Stage
        timestamp = $ts
        message = $Message
        nested = @()
        logPath = "diagnostics/diagnostic-$id.json"
        redactedSummary = Redact-DqixText "$Stage`: $Message"
    }
    foreach ($n in $Nested) {
        $record.nested += [ordered]@{ stage = 'nested'; message = Redact-DqixText $n; detail = '' }
    }
    $path = Join-Path $dir "diagnostic-$id.json"
    $record | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $path -Encoding UTF8
    return $record
}

function Invoke-DqixDependencyCheck {
    param([string]$PortableRoot)
    $errors = @()
    if (-not (Get-Command powershell -ErrorAction SilentlyContinue)) { $errors += 'powershell not found' }
    # Apicula is expected under portable root or app dir; report if missing but do not throw.
    return $errors
}

function Get-DqixDiagnosticLogPath {
    param([Parameter(Mandatory)][string]$PortableRoot,[Parameter(Mandatory)][string]$ErrorId)
    return (Join-Path $PortableRoot "diagnostics\diagnostic-$ErrorId.json")
}

function Export-DqixDiagnosticReport {
    param([Parameter(Mandatory)][string]$PortableRoot,[Parameter(Mandatory)][string]$ErrorId)
    $path = Get-DqixDiagnosticLogPath -PortableRoot $PortableRoot -ErrorId $ErrorId
    if (!(Test-Path -LiteralPath $path)) { throw "Diagnostic not found: $path" }
    $raw = Get-Content -LiteralPath $path -Raw
    $obj = $raw | ConvertFrom-Json
    # Allowlisted redacted export.
    return [ordered]@{
        errorId = $obj.errorId
        stage = $obj.stage
        timestamp = $obj.timestamp
        redactedSummary = Redact-DqixText $obj.redactedSummary
        logPath = $obj.logPath
    } | ConvertTo-Json -Depth 4
}

function Get-DqixDiagnosticSummary {
    param([Parameter(Mandatory)][string]$PortableRoot,[Parameter(Mandatory)][string]$ErrorId)
    $path = Get-DqixDiagnosticLogPath -PortableRoot $PortableRoot -ErrorId $ErrorId
    if (!(Test-Path -LiteralPath $path)) { throw "Diagnostic not found: $path" }
    $obj = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
    return "Stage: $($obj.stage)`nErrorId: $($obj.errorId)`nSummary: $(Redact-DqixText $obj.redactedSummary)`nLog: $($obj.logPath)"
}

function Show-DqixFallbackMessage {
    param([string]$LogPath)
    Write-Host "DQIX startup failed. See log: $LogPath" -ForegroundColor Red
}