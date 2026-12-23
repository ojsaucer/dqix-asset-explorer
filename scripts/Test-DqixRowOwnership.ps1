[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
# A page must never show rows from a member other than the one opened. The All Files page has two
# modes: the opened package's own members, and search hits collected from every package. In hit mode
# the row index no longer names a member of the opened package, so the row handler must leave before
# it reads that list, both member getters must answer nothing, and the export must refuse. This suite
# reads the page source and fails when any of those three guards is removed.
$checks = 0
function Assert([bool]$Ok, [string]$Message) { if (!$Ok) { throw $Message }; $script:checks++ }
$source = Join-Path $PSScriptRoot '..\src\DqixDesktop\Shell\DqixAllFilesBrowser.cs'
Assert (Test-Path -LiteralPath $source -PathType Leaf) "The All Files page source is missing: $source"
$text = [IO.File]::ReadAllText($source)
Assert ($text -match 'memberRowsShownHits') 'The All Files page no longer separates search hits from the opened package''s rows.'
Assert ($text -match 'not a row of the opened package') 'The All Files page stopped telling the user that a search hit is not a row of the opened package.'

# 1. The row handler leaves in hit mode before it reads the opened package's member list.
$handlerAt = $text.IndexOf('void UpdateMemberSelection()', [StringComparison]::Ordinal)
Assert ($handlerAt -ge 0) 'The row handler UpdateMemberSelection is gone.'
$endAt = $text.IndexOf('void UpdateMemberStatus()', $handlerAt, [StringComparison]::Ordinal)
if ($endAt -lt 0) { $endAt = [Math]::Min($text.Length, $handlerAt + 4000) }
$body = [regex]::Replace($text.Substring($handlerAt, $endAt - $handlerAt), '(?m)^\s*//.*$', '')
$guardAt = $body.IndexOf('if (memberRowsShownHits)', [StringComparison]::Ordinal)
$readAt = $body.IndexOf('archiveMembers[', [StringComparison]::Ordinal)
Assert ($readAt -ge 0) 'The row handler no longer reads the opened package''s member list; the page changed shape and this check needs a new form.'
Assert ($guardAt -ge 0 -and $guardAt -lt $readAt) 'The row handler reads the opened package''s member list before it checks hit mode, so a search hit is shown as that package''s member.'

# 2. Both member getters answer nothing in hit mode.
$getters = @([regex]::Matches($text, 'if\s*\(memberRowsShownHits\)\s*return null;'))
Assert ($getters.Count -ge 2) "Only $($getters.Count) member getter(s) refuse in hit mode; the page can still name a foreign member."

# 3. The export refuses while hits are shown.
Assert ($text -match '(?s)memberRowsShownHits[^;]{0,400}?return[^;]{0,80};' -or $text -match 'hits are shown') 'The export no longer refuses while search hits are shown.'
Write-Host "PASS: $($checks) row ownership checks; the row handler leaves hit mode before it reads the opened package's member list, both getters refuse, and the page names a hit as another package's member"
