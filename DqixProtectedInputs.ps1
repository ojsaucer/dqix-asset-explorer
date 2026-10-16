Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'

# Receipt keys are workspace-relative only after a canonical containment check.
# External local inputs keep their complete absolute path, never a sliced suffix.
function ConvertTo-DqixProtectedInputKey([string]$Workspace,[string]$AbsolutePath) {
    if($AbsolutePath -notmatch '^[A-Za-z]:\\' -or $AbsolutePath.Contains('/')){
        throw 'Protected input must have an absolute local Windows path.'
    }
    $root=[IO.Path]::GetFullPath($Workspace).TrimEnd('\')
    $path=[IO.Path]::GetFullPath($AbsolutePath)
    if($path.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase)){
        return $path.Substring($root.Length+1)
    }
    return $path
}

function Resolve-DqixProtectedInputPath([string]$Workspace,[string]$Key) {
    $root=[IO.Path]::GetFullPath($Workspace).TrimEnd('\')
    if([string]::IsNullOrWhiteSpace($Key) -or $Key.Contains('/')){
        throw 'Invalid serialized protected input key.'
    }
    if([IO.Path]::IsPathRooted($Key)){
        if($Key -notmatch '^[A-Za-z]:\\'){throw 'External protected input must be an absolute local Windows path.'}
        $path=[IO.Path]::GetFullPath($Key)
        if($path -ine $Key){throw 'External protected input key must be canonical.'}
        return $path
    }
    if($Key.Contains(':')){throw 'Invalid relative protected input key.'}
    foreach($part in $Key.Split('\')){
        if($part -eq '' -or $part -eq '.' -or $part -eq '..' -or $part.TrimEnd(' ','.') -cne $part){
            throw 'Invalid relative protected input component.'
        }
    }
    $path=[IO.Path]::GetFullPath((Join-Path $root $Key))
    if(!$path.StartsWith($root+'\',[StringComparison]::OrdinalIgnoreCase)){
        throw 'Relative protected input escapes workspace.'
    }
    return $path
}

function ConvertTo-DqixProtectedInputMap([string]$Workspace,[Collections.IDictionary]$AbsoluteInputs) {
    $result=@{}
    foreach($absolute in $AbsoluteInputs.Keys){
        $key=ConvertTo-DqixProtectedInputKey $Workspace $absolute
        if($result.ContainsKey($key)){throw 'Serialized protected input keys collide.'}
        $result[$key]=$AbsoluteInputs[$absolute]
    }
    return $result
}

function Confirm-DqixSerializedProtectedInputs([string]$Workspace,[Collections.IDictionary]$SerializedInputs,[Collections.IDictionary]$ExpectedAbsoluteInputs) {
    if($SerializedInputs.Count -ne $ExpectedAbsoluteInputs.Count){throw 'Serialized protected input count differs.'}
    $seen=@{};$external=0;$local=0
    foreach($key in $SerializedInputs.Keys){
        $path=Resolve-DqixProtectedInputPath $Workspace $key
        if(!$ExpectedAbsoluteInputs.Contains($path) -or $seen.ContainsKey($path)){
            throw "Serialized protected input cannot map to the original input: $key"
        }
        $expected=$ExpectedAbsoluteInputs[$path]
        $pin=$SerializedInputs[$key]
        if($pin -notmatch '^[0-9a-fA-F]{64}$' -or $pin -ine $expected){
            throw "Serialized protected input fingerprint differs: $key"
        }
        if((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ine $pin){
            throw "Serialized protected input bytes differ: $key"
        }
        $seen[$path]=$true
        if([IO.Path]::IsPathRooted($key)){$external++}else{$local++}
    }
    [pscustomobject]@{Count=$seen.Count;WorkspaceRelative=$local;ExternalAbsolute=$external;Status='verified-serialized-paths-and-hashes'}
}
