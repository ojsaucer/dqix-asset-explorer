<#
.SYNOPSIS
Synthetic shared browsing shell model test (Wave 3 U1).
#>
[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'DqixBrowserShellModel.ps1')

$checks=0
function Assert([bool]$Ok,[string]$Message){ if(!$Ok){ throw "FAIL: $Message" }; $script:checks++ }

$model=[DqixBrowserShellModel]::Create()
Assert ($model.IsExploreMode) 'default not explore'
$model.Query='foo'
$model.SelectedIdentity='id1'
$model.SetMode('Research')
Assert ($model.IsResearchMode) 'mode not research'
Assert ($model.Query -eq 'foo') 'query not preserved'
Assert ($model.SelectedIdentity -eq 'id1') 'selection not preserved'
Assert ($model.ShowTechnicalFields) 'technical not shown in research'
$model.SetMode('Explore')
Assert (-not $model.ShowTechnicalFields) 'technical shown in explore'
Assert ($model.IsFieldVisible('DisplayName')) 'display hidden'
Assert (-not $model.IsFieldVisible('Address')) 'address visible in explore'

# generation guard
$g1=$model.BeginBackgroundOperation()
Assert ($model.AcceptResult($g1)) 'current gen rejected'
$model.NextGeneration()
Assert (-not $model.AcceptResult($g1)) 'stale gen accepted'
Assert ($model.RejectStale($g1)) 'stale not rejected'

# status
$model.SetLoading(); Assert $model.IsLoading 'loading not set'
$model.SetEmpty(); Assert $model.IsEmpty 'empty not set'
$model.SetError('boom'); Assert ($model.HasError -and $model.LastError -eq 'boom') 'error not set'
$model.SetUnavailable('nope'); Assert $model.IsUnavailable 'unavailable not set'
$model.SetReady(); Assert $model.IsReady 'ready not set'

# previews
$model.PauseInactivePreviews(); Assert $model.PreviewsPaused 'not paused'
$model.ResumePreviews(); Assert (-not $model.PreviewsPaused) 'not resumed'

# truncate
Assert ([DqixBrowserShellModel]::TruncateLabel('abcdefghij',5) -eq 'ab...') 'truncate wrong'
Assert ([DqixBrowserShellModel]::TruncateLabel('abc',10) -eq 'abc') 'truncate short wrong'

# entry
$entry=[DqixBrowserEntry]::new()
$entry.Id='e1'; $entry.DisplayLabel='Label'; $entry.Capabilities=@('TimedPreview')
Assert ($entry.StableId -eq 'e1') 'stable id wrong'
Assert ($entry.CapabilityFlags -band [DqixBrowserCapability]::TimedPreview) 'capability not set'

Write-Host "PASS: $checks checks"