[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
# Never block on an interactive confirmation when this suite runs from a console.
$ConfirmPreference='None'
$checks=0
function Assert([bool]$Ok,[string]$Message){if(!$Ok){throw "FAIL: $Message"};$script:checks++}
$cleanup=Join-Path $PSScriptRoot 'Clear-DqixPreparationBuilds.ps1'
Assert (Test-Path -LiteralPath $cleanup -PathType Leaf) 'Cleanup command is missing.'
# Jay's own workspace is never inspected or modified here: every case runs against
# a synthetic data root under the system temp directory.
$fixtures=New-Object 'System.Collections.Generic.List[string]'
function New-Fixture {
    $root=Join-Path $env:TEMP ('dqix-cleanup-'+[guid]::NewGuid().ToString('N'))
    $scope=Join-Path $root '0123456789abcdef'
    foreach($name in @('b-aaaaaaaaaaaa','b-bbbbbbbbbbbb')){
        $build=Join-Path $scope $name
        [void][IO.Directory]::CreateDirectory((Join-Path $build 'UNPACKED'))
        [IO.File]::WriteAllText((Join-Path $build 'stage-extraction.json'),'{}')
        [IO.File]::WriteAllText((Join-Path $build 'UNPACKED\payload.bin'),'bytes')
    }
    [IO.File]::WriteAllText((Join-Path $scope 'b-aaaaaaaaaaaa\INCOMPLETE.txt'),'interrupted')
    # The pointer selects b-bbbbbbbbbbbb, so that build must be refused.
    $pointer=[ordered]@{SchemaVersion=2;Kind='dqix-prepared-workspace';RomSHA256=('a'*64);Fingerprint=('b'*64)
        DataWorkspaceRelative='b-bbbbbbbbbbbb';CheckpointRelative='checkpoint\viewer-checkpoint.json';CheckpointSHA256=('c'*64)}
    [IO.File]::WriteAllText((Join-Path $scope 'prepared-workspace.json'),($pointer|ConvertTo-Json))
    $fixtures.Add($root)
    return [pscustomobject]@{Root=$root;Scope=$scope}
}
function Run([string]$Root,[string[]]$Arguments) {
    # Run the cleanup script in this process. A fresh powershell.exe per case cost
    # about 2-3 s each; the script throws on refusal and returns output on success.
    $code=0
    $lines=New-Object 'System.Collections.Generic.List[string]'
    $parameters=@{}
    $argumentList=@($Arguments)
    for($index=0;$index -lt $argumentList.Count;$index++){
        $token=[string]$argumentList[$index]
        if($token -notmatch '^-([A-Za-z0-9_]+)$'){ throw "Invalid cleanup argument: $token" }
        $name=$Matches[1]
        if(($index+1) -lt $argumentList.Count -and ([string]$argumentList[$index+1]) -notmatch '^-'){
            $index++
            $parameters[$name]=[string]$argumentList[$index]
        } else { $parameters[$name]=$true }
    }
    try {
        $result=& $cleanup -Workspace $Root @parameters
        foreach($line in @($result)){ if($null -ne $line){ $lines.Add([string]$line) } }
    } catch {
        $code=1
        $message=$_.Exception.Message
        if(!$message){$message=($_ | Out-String)}
        $lines.Add([string]$message)
    }
    return [pscustomobject]@{Code=$code;Text=($lines -join "`n")}
}
function PathOf($Fixture,[string]$Name){ return Join-Path $Fixture.Scope $Name }
function IsDeleted($Fixture,[string]$Name){ return !(Test-Path -LiteralPath (PathOf $Fixture $Name)) }

# 1. Read-only listing, no flags.
Write-Host 'section: listing'
$f=New-Fixture
$r=Run $f.Root @()
Assert ($r.Code -eq 0) "Listing exited $($r.Code): $($r.Text)"
Assert ($r.Text -match 'b-aaaaaaaaaaaa' -and $r.Text -match 'b-bbbbbbbbbbbb') 'Listing did not report both builds.'
Assert ($r.Text -match '"Status":"listed"') 'Listing did not report listed entries.'
Assert ($r.Text -match '"Build":"b-bbbbbbbbbbbb"[^\n]*"Active":true') 'Listing did not mark the active build.'
Assert ($r.Text -match '"Build":"b-aaaaaaaaaaaa"[^\n]*"Active":false') 'Listing marked an inactive build as active.'
Assert ($r.Text -match '"Incomplete":true') 'Listing did not flag the interrupted build.'
Assert ((Test-Path -LiteralPath (PathOf $f 'b-aaaaaaaaaaaa')) -and (Test-Path -LiteralPath (PathOf $f 'b-bbbbbbbbbbbb'))) 'Listing modified the workspace.'
Assert (Test-Path -LiteralPath (Join-Path $f.Scope 'prepared-workspace.json') -PathType Leaf) 'Listing removed the pointer.'

# 2. Every refusal path: no flags, half a confirmation, wrong target.
$cases=@(
    @{Name='no flags at all';Args=@('-Build','b-aaaaaaaaaaaa')},
    @{Name='opt-in without build';Args=@('-EnableCleanup')},
    @{Name='opt-in and build without confirmation';Args=@('-EnableCleanup','-Build','b-aaaaaaaaaaaa')},
    @{Name='confirmation that differs';Args=@('-EnableCleanup','-Build','b-aaaaaaaaaaaa','-ConfirmBuild','b-bbbbbbbbbbbb')},
    @{Name='confirmation with different case';Args=@('-EnableCleanup','-Build','b-aaaaaaaaaaaa','-ConfirmBuild','B-AAAAAAAAAAAA')},
    @{Name='active build';Args=@('-EnableCleanup','-Build','b-bbbbbbbbbbbb','-ConfirmBuild','b-bbbbbbbbbbbb')},
    @{Name='traversal';Args=@('-EnableCleanup','-Build','..','-ConfirmBuild','..')},
    @{Name='nested traversal';Args=@('-EnableCleanup','-Build','..\..\windows','-ConfirmBuild','..\..\windows')},
    @{Name='absolute path';Args=@('-EnableCleanup','-Build','C:\Windows','-ConfirmBuild','C:\Windows')},
    @{Name='non-hex name';Args=@('-EnableCleanup','-Build','b-ZZZZZZZZZZZZ','-ConfirmBuild','b-ZZZZZZZZZZZZ')},
    @{Name='short hex name';Args=@('-EnableCleanup','-Build','b-1234','-ConfirmBuild','b-1234')},
    @{Name='scope name instead of a build';Args=@('-EnableCleanup','-Build','0123456789abcdef','-ConfirmBuild','0123456789abcdef')},
    @{Name='build that does not exist';Args=@('-EnableCleanup','-Build','b-ffffffffffff','-ConfirmBuild','b-ffffffffffff')}
)
Write-Host 'section: refusals'
foreach($case in $cases){
    Write-Host ('case: ' + $case.Name)
    $before=@(Get-ChildItem -LiteralPath $f.Scope -Force | Sort-Object Name | ForEach-Object { $_.Name })
    $out=Run $f.Root $case.Args
    Assert ($out.Code -ne 0) "$($case.Name) was not refused."
    Assert ($out.Text -match 'Refusing:') "$($case.Name) refused without a Refusing: explanation ($($out.Text))."
    $after=@(Get-ChildItem -LiteralPath $f.Scope -Force | Sort-Object Name | ForEach-Object { $_.Name })
    Assert (($before -join '|') -ceq ($after -join '|')) "$($case.Name) touched the workspace."
}

# 3. A build that is not a direct child of a ROM scope is not addressable.
Write-Host 'section: stray build'
$stray=Join-Path $f.Root 'b-cccccccccccc'
[void][IO.Directory]::CreateDirectory($stray)
[IO.File]::WriteAllText((Join-Path $stray 'stage-extraction.json'),'{}')
$out=Run $f.Root @('-EnableCleanup','-Build','b-cccccccccccc','-ConfirmBuild','b-cccccccccccc')
Assert ($out.Code -ne 0 -and $out.Text -match 'Refusing:') 'A build outside any ROM scope was not refused.'
Assert (Test-Path -LiteralPath $stray) 'A build outside any ROM scope was removed.'
$out=Run $f.Root @()
Assert ($out.Text -notmatch 'b-cccccccccccc') 'Listing exposed a build that is outside a ROM scope.'

# 4. A reparse point inside the build blocks removal.
Write-Host 'section: reparse inside build'
$linkBuild=PathOf $f 'b-aaaaaaaaaaaa'
$outside=Join-Path $env:TEMP ('dqix-cleanup-outside-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($outside)
[IO.File]::WriteAllText((Join-Path $outside 'keep.txt'),'must survive')
$null=New-Item -ItemType Junction -Path (Join-Path $linkBuild 'UNPACKED\link') -Target $outside
$out=Run $f.Root @('-EnableCleanup','-Build','b-aaaaaaaaaaaa','-ConfirmBuild','b-aaaaaaaaaaaa')
Assert ($out.Code -ne 0 -and $out.Text -match 'reparse point') 'A build containing a junction was not refused.'
Assert ((Test-Path -LiteralPath (Join-Path $outside 'keep.txt')) -and (Test-Path -LiteralPath $linkBuild)) 'A refused removal changed bytes.'
# Delete the link itself. Remove-Item asks whether to delete the link's children,
# which blocks forever when the suite has no console to answer on.
[IO.Directory]::Delete((Join-Path $linkBuild 'UNPACKED\link'), $false)

# 5. A scope that is itself a junction is refused even when the name matches.
Write-Host 'section: junctioned scope'
$linkedScopeRoot=Join-Path $env:TEMP ('dqix-cleanup-linked-'+[guid]::NewGuid().ToString('N'))
$linkedScope=Join-Path $linkedScopeRoot 'scope'
$targetDir=Join-Path $linkedScope 'b-eeeeeeeeeeee'
[void][IO.Directory]::CreateDirectory($targetDir)
[IO.File]::WriteAllText((Join-Path $targetDir 'stage-extraction.json'),'{}')
$root2=Join-Path $env:TEMP ('dqix-cleanup-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($root2)
$null=New-Item -ItemType Junction -Path (Join-Path $root2 'fedcba9876543210') -Target $linkedScope
$fixtures.Add($root2);$fixtures.Add($linkedScopeRoot);$fixtures.Add($outside)
$out=Run $root2 @('-EnableCleanup','-Build','b-eeeeeeeeeeee','-ConfirmBuild','b-eeeeeeeeeeee')
Assert ($out.Code -ne 0) 'A build reached through a junctioned scope was not refused.'
Assert ($out.Text -match 'reparse point|Refusing:') 'A junctioned scope was refused without a reason.'
Assert (Test-Path -LiteralPath $targetDir) 'A junctioned scope lost its build.'

# 6. The confirmed build is removed and nothing else is.
Write-Host 'section: confirmed removal'
$f2=New-Fixture
$before=@(Get-ChildItem -LiteralPath $f2.Scope -Force | Sort-Object Name | ForEach-Object { $_.Name })
$pointerBefore=Get-Content -LiteralPath (Join-Path $f2.Scope 'prepared-workspace.json') -Raw
$out=Run $f2.Root @('-EnableCleanup','-Build','b-aaaaaaaaaaaa','-ConfirmBuild','b-aaaaaaaaaaaa')
Assert ($out.Code -eq 0) "Confirmed removal failed ($($out.Text))."
Assert ($out.Text -match '"Status":"removed"') 'Confirmed removal did not report its result.'
Assert (IsDeleted $f2 'b-aaaaaaaaaaaa') 'Confirmed build still exists.'
Assert (Test-Path -LiteralPath (PathOf $f2 'b-bbbbbbbbbbbb') -PathType Container) 'Sibling build was removed.'
Assert (Test-Path -LiteralPath (Join-Path (PathOf $f2 'b-bbbbbbbbbbbb') 'UNPACKED\payload.bin') -PathType Leaf) 'Sibling build lost a file.'
Assert (Test-Path -LiteralPath $f2.Scope -PathType Container) 'ROM scope was removed.'
Assert (Test-Path -LiteralPath (Join-Path $f2.Scope 'prepared-workspace.json') -PathType Leaf) 'Pointer was removed.'
Assert ((Get-Content -LiteralPath (Join-Path $f2.Scope 'prepared-workspace.json') -Raw) -ceq $pointerBefore) 'Pointer contents changed.'
$after=@(Get-ChildItem -LiteralPath $f2.Scope -Force | Sort-Object Name | ForEach-Object { $_.Name })
Assert ((($after -join '|')) -ceq (($before | Where-Object { $_ -cne 'b-aaaaaaaaaaaa' }) -join '|')) 'Removal changed sibling entries.'

# 7. After removal the inventory is accurate and the active build is still refused.
Write-Host 'section: post-removal'
$out=Run $f2.Root @()
Assert ($out.Code -eq 0 -and $out.Text -match 'b-bbbbbbbbbbbb' -and $out.Text -notmatch 'b-aaaaaaaaaaaa') 'Post-removal listing is wrong.'
$out=Run $f2.Root @('-EnableCleanup','-Build','b-bbbbbbbbbbbb','-ConfirmBuild','b-bbbbbbbbbbbb')
Assert ($out.Code -ne 0 -and $out.Text -match 'selected by prepared-workspace.json') 'Removed-then-active build was not refused.'
Assert (Test-Path -LiteralPath (PathOf $f2 'b-bbbbbbbbbbbb') -PathType Container) 'Active build was removed.'

# 8. Nothing invokes it automatically.
Write-Host 'section: static'
# The registry names this file because every release file must be classified;
# that is a declaration, not a caller. Anything else mentioning it is a violation.
$declared=@('Clear-DqixPreparationBuilds.ps1','Test-DqixPreparationCleanup.ps1','DqixPreparationStages.ps1')
$callers=@(Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.ps1' -File | Where-Object {
    $declared -notcontains $_.Name } |
    Where-Object { (Get-Content -LiteralPath $_.FullName -Raw) -match 'Clear-DqixPreparationBuilds' } |
    ForEach-Object { $_.Name })
Assert ($callers.Count -eq 0) "Cleanup is referenced by scripts that could run it automatically: $($callers -join ', ')"
$source=Get-Content -LiteralPath $cleanup -Raw
Assert ($source -match 'if \(!\(Test-Path -LiteralPath \$data -PathType Container\)\)') 'Cleanup does not refuse a missing data workspace.'
Assert ($source -notmatch 'Get-ChildItem.*-Recurse.*\|\s*Remove-Item') 'Cleanup deletes through an unguarded recursive remove.'

Write-Output "PASS: $checks preparation cleanup guard and refusal checks. Synthetic fixtures retained: $($fixtures[0])"
