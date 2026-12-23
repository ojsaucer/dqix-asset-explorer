[CmdletBinding()]
param()
$ErrorActionPreference='Stop'
$stub=Join-Path $env:TEMP ('DqixResolverStub-'+[Guid]::NewGuid().ToString('N')+'.cs')
'using System.Collections.Generic; public sealed class DqixModelContext { public string Id,SourceSHA256; } public sealed class DqixModelIndex { public readonly List<DqixModelContext> Contexts=new List<DqixModelContext>(); }'|Set-Content $stub -Encoding ASCII
try { Add-Type -Path @((Join-Path $PSScriptRoot '..\src\DqixDesktop\Player\DqixEquipmentInventoryModel.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\Player\DqixPlayerModelContextResolver.cs'),$stub) -ReferencedAssemblies @('System.Core') } finally { Remove-Item $stub -Force -ErrorAction SilentlyContinue }
$index=[DqixModelIndex]::new();$context=[DqixModelContext]::new();$context.SourceSHA256='abc';$context.Id='ctx1';$index.Contexts.Add($context)
$resolver=[DqixPlayerModelContextResolver]::new($index);$row=[DqixEquipmentInventoryRow]@{RowId='r';SourceHash='abc'}
$match=$resolver.Resolve($row);if($null -eq $match -or $match.Id -ne 'ctx1'){throw 'hash resolver did not match'}
$miss=$resolver.Resolve([DqixEquipmentInventoryRow]@{RowId='r2';SourceHash='different'});if($null -ne $miss){throw 'hash resolver accepted mismatch'}
Write-Host 'Player model context resolver test passed.'
