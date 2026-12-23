[CmdletBinding()]
param(
    [string]$Build = (Join-Path $env:TEMP 'v1-acceptance\ws-a2\a5bbe96f69256d97\b-0cf8eb52468f'),
    [string]$WorkspaceRoot = (Join-Path $env:TEMP 'v1-acceptance\ws-a2\a5bbe96f69256d97')
)
# Proves the Movies page lists movies from the build catalog, not from a folder walk.
#
#   1. the six retail movies appear from the catalog with the frames, rate and duration the family
#      record states;
#   2. the page's rows are exactly the catalog's rows: a row on the page that the catalog does not hold
#      fails, and a catalog row missing from the page fails;
#   3. the sources that list movies hold no file enumeration, so the walk cannot come back unseen.
#
# A catalog row whose file is missing is a named difference, and a .mods file that no row names is never
# listed; both are checked on a small fixture in TEMP, never on the real workspace. Nothing here writes
# to the accepted workspace, unpacks a ROM or copies ROM data into the repository.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
Set-Location $root
$DqixCompileExtras = @('src\DqixDesktop\Shell\MovieListing.cs')
. .\scripts\CompileAll2.ps1 | Out-Null

$checks = 0; $failed = 0
function Check($name, $ok, $detail) {
    $script:checks++
    if ($ok) { Write-Host ("PASS " + $name) }
    else { $script:failed++; Write-Host ("FAIL " + $name + ": " + $detail) }
}

if (-not (Test-Path -LiteralPath $Build)) {
    Write-Host ("NOT RUN: the accepted clean reference build is not on this machine: " + $Build)
    Write-Host 'Pass -Build <prepared build folder> to run these checks.'
    exit 2
}

# The family record: id, file name, frames, rate. The duration a row shows is frames/rate, so the check
# computes it from these two numbers and allows one millisecond for the row's rounding.
$expected = [ordered]@{
    'a006407' = @('TD_nouhin_DS_form.mods', 1196, '12')
    'a006408' = @('to_be_conteinued_A.mods', 285, '15')
    'a006409' = @('to_be_conteinued_B.mods', 285, '15')
    'a006410' = @('xenlon_DR_henshu_DS.mods', 2310, '12')
    'a006411' = @('xenlon_OP_A.mods', 1960, '12')
    'a006412' = @('xenlon_OP_B.mods', 1960, '12')
}

$token = [Threading.CancellationToken]::None
$listing = [Dqix.Working.MovieListing]::Read($Build, 2000, $token)
Check 'the page reads the build catalog of the accepted reference' ($null -ne $listing.Catalog -and $listing.Catalog -like '*\TEXTURE_EXPORT\files.csv') ("catalog " + $listing.Catalog)
Write-Host ("Catalog: " + $listing.Catalog)
Check 'the page lists six movies from the catalog' ($listing.Movies.Count -eq 6) ("count " + $listing.Movies.Count)
Check 'the page names no difference on the accepted reference' ($listing.Differences.Count -eq 0) ($listing.Differences -join ' | ')

$pattern = '^(?<id>\S+)\s{2}(?<name>\S+)\s{2}(?<frames>\d+) f\s{2}(?<fps>[\d.]+) fps\s{2}(?<duration>[\d:.]+)\s{2}'
foreach ($id in $expected.Keys) {
    $row = @($listing.Rows | Where-Object { $_.StartsWith($id + '  ', [StringComparison]::Ordinal) })
    Check ("the page has one row for " + $id) ($row.Count -eq 1) ("rows " + $row.Count)
    if ($row.Count -eq 1) {
        $match = [regex]::Match($row[0], $pattern)
        $rowSeconds = 0.0
        if ($match.Success) {
            $rowSeconds = ([TimeSpan]::ParseExact($match.Groups['duration'].Value, 'hh\:mm\:ss\.fff', [Globalization.CultureInfo]::InvariantCulture)).TotalSeconds
        }
        $wantSeconds = ([double]$expected[$id][1]) / ([double]$expected[$id][2])
        $ok = $match.Success -and $match.Groups['name'].Value -ceq $expected[$id][0] -and
            [int]$match.Groups['frames'].Value -eq $expected[$id][1] -and
            $match.Groups['fps'].Value -ceq $expected[$id][2] -and
            [math]::Abs($rowSeconds - $wantSeconds) -le 0.002
        Check ("the row for " + $id + " keeps name, frames, rate and duration") $ok $row[0]
    }
}
Check 'the page totals the family as the record does' ($listing.Frames -eq 7996 -and [math]::Abs($listing.Seconds - 656.833333) -lt 0.001) ("frames " + $listing.Frames + ", seconds " + $listing.SecondsText)

# The page and the catalog hold the same ids, in both directions.
$catalogRows = [DqixMovieCensus]::Read($listing.Catalog)
$catalogIds = @($catalogRows | ForEach-Object { $_.Id })
$pageIds = @($listing.Movies | ForEach-Object { $_.Id })
Check 'no catalog movie is missing from the page' (@(Compare-Object $catalogIds $pageIds).Count -eq 0) ("catalog " + ($catalogIds -join ',') + "; page " + ($pageIds -join ','))
Check 'no page row names a movie the catalog does not hold' (@(Compare-Object $pageIds $catalogIds).Count -eq 0) ("page " + ($pageIds -join ',') + "; catalog " + ($catalogIds -join ','))

# A workspace root is answered without a file walk, by looking two folders down.
$fromRoot = [Dqix.Working.MovieListing]::Read($WorkspaceRoot, 2000, $token)
Check 'a workspace root finds its own build catalog' ($fromRoot.Catalog -eq $listing.Catalog -and $fromRoot.Movies.Count -eq 6) ("catalog " + $fromRoot.Catalog)

$fixture = Join-Path ([IO.Path]::GetTempPath()) ('dqix-movie-catalog-' + [guid]::NewGuid().ToString('N'))
try {
    [IO.Directory]::CreateDirectory((Join-Path $fixture 'TEXTURE_EXPORT')) | Out-Null
    [IO.Directory]::CreateDirectory((Join-Path $fixture 'UNPACKED\data\data\movie')) | Out-Null
    $missing = Join-Path $fixture 'UNPACKED\data\data\movie\notthere.mods'
    $csv = "Id,Source,Path,Signature,Extension,Bytes,SHA256`r`n" + "a009999,data\movie\notthere.mods," + $missing + ",MODSN3,.mods,1234," + ('0' * 64) + "`r`n"
    [IO.File]::WriteAllText((Join-Path $fixture 'TEXTURE_EXPORT\files.csv'), $csv)
    # A .mods file that no row names, made of synthetic bytes. It is not ROM data.
    [IO.File]::WriteAllBytes((Join-Path $fixture 'UNPACKED\data\data\movie\stray.mods'), [Text.Encoding]::ASCII.GetBytes('MODSN3' + (' ' * 64)))
    $fixtureListing = [Dqix.Working.MovieListing]::Read($fixture, 2000, $token)
    Check 'a catalog row whose file is missing is a named difference' ($fixtureListing.Movies.Count -eq 0 -and @($fixtureListing.Differences | Where-Object { $_ -like 'catalog row a009999 *' -and $_ -like '*cannot supply it*' }).Count -eq 1) ($fixtureListing.Differences -join ' | ')
    Check 'a .mods file that no catalog row names is not listed' ($fixtureListing.Rows.Count -eq 0 -and @($fixtureListing.Rows | Where-Object { $_ -like '*stray.mods*' }).Count -eq 0) ($fixtureListing.Rows -join ' | ')
}
finally { Remove-Item -LiteralPath $fixture -Recurse -Force -ErrorAction SilentlyContinue }

$empty = Join-Path ([IO.Path]::GetTempPath()) ('dqix-movie-nocatalog-' + [guid]::NewGuid().ToString('N'))
try {
    [IO.Directory]::CreateDirectory($empty) | Out-Null
    $none = [Dqix.Working.MovieListing]::Read($empty, 2000, $token)
    Check 'a workspace with no catalog names what it looked for' ($null -eq $none.Catalog -and @($none.Differences | Where-Object { $_ -like 'no build catalog*TEXTURE_EXPORT*' }).Count -eq 1) ($none.Differences -join ' | ')
}
finally { Remove-Item -LiteralPath $empty -Recurse -Force -ErrorAction SilentlyContinue }

# The walk cannot come back unseen: the sources that list movies hold no file enumeration.
foreach ($name in @('src\DqixDesktop\Shell\MoviesPage.cs', 'src\DqixDesktop\Shell\MovieListing.cs', 'DqixMovieResource.cs')) {
    $text = [IO.File]::ReadAllText((Join-Path $root $name))
    Check ("no file enumeration in " + $name) ($text -notmatch 'Directory\.(GetFiles|EnumerateFiles)') $name
}
Check 'the page reads its rows through MovieListing' ([IO.File]::ReadAllText((Join-Path $root 'src\DqixDesktop\Shell\MoviesPage.cs')).Contains('MovieListing.Read(root, MaxMovies, token)')) 'MoviesPage does not call MovieListing.Read'
Check 'the movie proof holds no .mods folder scan' (-not [IO.File]::ReadAllText((Join-Path $root 'src\DqixDesktop\Program.cs')).Contains('Directory.GetFiles(workspace, "*.mods"')) 'Program.cs still scans the workspace for *.mods'

Write-Host ("Result: " + $(if ($failed -eq 0) { 'PASS' } else { 'FAIL' }) + " - " + $checks + " check(s), " + $failed + " failed")
exit $(if ($failed -eq 0) { 0 } else { 1 })
