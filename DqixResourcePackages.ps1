# ROM-scoped resource package pins. Discovery comes from the checkpoint, never
# from a directory scan or a seal authored by the package being authenticated.
. "$PSScriptRoot\DqixWorkspace.ps1"
function New-DqixResourcePackageBinding {
    param([string]$DataWorkspace,[string]$RomSHA256,[Threading.CancellationToken]$CancellationToken=[Threading.CancellationToken]::None)
    $root=Get-DqixLocalPath $DataWorkspace
    $packages=@();$fingerprint=$null
    foreach($spec in @(@('fonts','FONT_MASK_LIBRARY'),@('symbols','SYMBOL_LIBRARY_ROM'))){
        $CancellationToken.ThrowIfCancellationRequested()
        $receiptName='stage-'+$spec[0]+'.json'
        $receiptPath=Get-DqixLocalPath (Join-Path $root $receiptName)
        $receipt=Get-Content -LiteralPath $receiptPath -Raw -Encoding UTF8|ConvertFrom-Json
        if(!$fingerprint){$fingerprint=$receipt.Fingerprint}
        if($receipt.Fingerprint -cne $fingerprint){throw 'Resource stages have different application fingerprints.'}
        $packages+= [pscustomobject]@{Kind=$spec[0];Directory=$spec[1];ManifestSHA256=(Get-FileHash -LiteralPath (Get-DqixLocalPath (Join-Path $root ($spec[1]+'\manifest.json'))) -Algorithm SHA256).Hash;
            Receipt=$receiptName;ReceiptSHA256=[DqixPreparationFiles]::ReceiptPin($receiptPath,$CancellationToken)}
    }
    $extractionPath=Get-DqixLocalPath (Join-Path $root 'stage-extraction.json')
    $binding=[pscustomobject]@{SchemaVersion=1;Kind='dqix-rom-resource-packages';RomSHA256=$RomSHA256;Fingerprint=$fingerprint;Packages=$packages;
        ExtractionReceiptSHA256=[DqixPreparationFiles]::ReceiptPin($extractionPath,$CancellationToken)}
    Confirm-DqixResourcePackages $root $RomSHA256 $binding $CancellationToken
    return $binding
}
function Confirm-DqixResourcePackages {
    param([string]$DataWorkspace,[string]$RomSHA256,$Binding,[Threading.CancellationToken]$CancellationToken=[Threading.CancellationToken]::None)
    $root=Get-DqixLocalPath $DataWorkspace
    if($RomSHA256 -notmatch '^[a-fA-F0-9]{64}$' -or $null-eq $Binding -or $Binding.SchemaVersion-ne 1 -or $Binding.Kind-cne 'dqix-rom-resource-packages' -or
        $Binding.RomSHA256-cne $RomSHA256 -or $Binding.Fingerprint -notmatch '^[a-fA-F0-9]{64}$' -or @($Binding.Packages).Count-ne 2){throw 'Invalid ROM resource package binding.'}
    $seen=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $extractionPath=Get-DqixLocalPath (Join-Path $root 'stage-extraction.json')
    if($Binding.ExtractionReceiptSHA256 -notmatch '^[a-fA-F0-9]{64}$' -or ![DqixPreparationFiles]::ReceiptPinMatches($extractionPath,$Binding.ExtractionReceiptSHA256,$CancellationToken)){throw 'Extraction receipt differs from resource checkpoint pin.'}
    $extraction=Get-Content -LiteralPath $extractionPath -Raw -Encoding UTF8|ConvertFrom-Json
    if($extraction.SchemaVersion-ne 1 -or $extraction.Stage-cne 'extraction' -or $extraction.RomSHA256-cne $RomSHA256 -or
        [string]$extraction.Fingerprint -notmatch '^[a-fA-F0-9]{64}$'){throw 'Resource extraction receipt identity differs.'}
    $resourceReceipts=@()
    $stageKeysPresent=(@($extraction.PSObject.Properties.Name) -contains 'StageKey') -or (@($extraction.PSObject.Properties.Name) -contains 'UpstreamKeys')
    foreach($kind in @('fonts','symbols')){
        $receipt=Get-Content -LiteralPath (Get-DqixLocalPath (Join-Path $root ('stage-'+$kind+'.json'))) -Raw -Encoding UTF8|ConvertFrom-Json
        if((@($receipt.PSObject.Properties.Name) -contains 'StageKey') -or (@($receipt.PSObject.Properties.Name) -contains 'UpstreamKeys')){$stageKeysPresent=$true}
        $resourceReceipts+=[pscustomobject]@{Kind=$kind;Receipt=$receipt}
    }
    if($stageKeysPresent){
        $extractionStageKey=[string]$extraction.StageKey
        if($extractionStageKey -notmatch '^[a-fA-F0-9]{64}$'){throw 'Resource extraction receipt stage key is invalid.'}
        foreach($item in $resourceReceipts){
            $receipt=$item.Receipt
            if((@($receipt.PSObject.Properties.Name) -contains 'StageKey') -and ([string]$receipt.StageKey -notmatch '^[a-fA-F0-9]{64}$')){throw 'Resource extraction receipt stage key differs from the resource stages.'}
            $upstreamKey=$null
            if((@($receipt.PSObject.Properties.Name) -contains 'UpstreamKeys') -and $null -ne $receipt.UpstreamKeys -and (@($receipt.UpstreamKeys.PSObject.Properties.Name) -contains 'extraction')){$upstreamKey=[string]$receipt.UpstreamKeys.extraction}
            if($null -eq $upstreamKey -or $upstreamKey -notmatch '^[a-fA-F0-9]{64}$' -or $upstreamKey -cne $extractionStageKey){throw 'Resource extraction receipt stage key differs from the resource stages.'}
        }
    }elseif($extraction.Fingerprint -cne $Binding.Fingerprint){throw 'Resource extraction receipt identity differs.'}
    $originals=[Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach($file in $extraction.Files){
        $CancellationToken.ThrowIfCancellationRequested()
        if(!(Test-DqixSafeRelativePath $file.Path) -or !$file.Path.StartsWith('UNPACKED\',[StringComparison]::Ordinal) -or $file.SHA256 -notmatch '^[a-fA-F0-9]{64}$' -or $originals.ContainsKey($file.Path)){throw 'Invalid/duplicate extraction source record.'}
        $originals.Add($file.Path,$file.SHA256)
    }
    foreach($package in $Binding.Packages){
        $CancellationToken.ThrowIfCancellationRequested()
        $directory=switch -CaseSensitive ($package.Kind){'fonts'{'FONT_MASK_LIBRARY'} 'symbols'{'SYMBOL_LIBRARY_ROM'} default{throw 'Unknown resource package kind.'}}
        if(!$seen.Add($package.Kind) -or $package.Directory-cne $directory -or $package.Receipt-cne ('stage-'+$package.Kind+'.json') -or
            $package.ManifestSHA256 -notmatch '^[a-fA-F0-9]{64}$' -or $package.ReceiptSHA256 -notmatch '^[a-fA-F0-9]{64}$'){throw 'Invalid resource package identity/pin.'}
        $receiptPath=Get-DqixLocalPath (Join-Path $root $package.Receipt)
        if(![DqixPreparationFiles]::ReceiptPinMatches($receiptPath,$package.ReceiptSHA256,$CancellationToken)){throw 'Resource stage receipt hash changed.'}
        $receipt=Get-Content -LiteralPath $receiptPath -Raw -Encoding UTF8|ConvertFrom-Json
        if($receipt.SchemaVersion-ne 1 -or $receipt.Stage-cne $package.Kind -or $receipt.RomSHA256-cne $RomSHA256 -or $receipt.Fingerprint-cne $Binding.Fingerprint -or @($receipt.Files).Count-eq 0){throw 'Resource stage receipt identity differs from checkpoint.'}
        $target=Get-DqixLocalPath (Join-Path $root $directory)
        if(Test-Path -LiteralPath (Join-Path $target 'INCOMPLETE.txt')){throw 'Resource package is incomplete.'}
        [DqixPreparationFiles]::Verify($target,$root,[string[]]@($receipt.Files|ForEach-Object {$_.Path}),[string[]]@($receipt.Files|ForEach-Object {$_.SHA256}),$CancellationToken)
        $manifestPath=Get-DqixLocalPath (Join-Path $target 'manifest.json')
        if([DqixPreparationFiles]::Hash($manifestPath,$CancellationToken)-ine $package.ManifestSHA256){throw 'Resource manifest differs from checkpoint pin.'}
        $manifest=Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8|ConvertFrom-Json
        if(@($manifest.Sources).Count-eq 0){throw 'Resource package has no bound sources.'}
        foreach($source in $manifest.Sources){
            $CancellationToken.ThrowIfCancellationRequested()
            if(!(Test-DqixSafeRelativePath $source.Path) -or $source.SHA256 -notmatch '^[a-fA-F0-9]{64}$'){throw 'Unsafe resource source path/hash.'}
            $sourcePath=Resolve-DqixSafeRelativePath $root $source.Path 'Resource source'
            if($source.Path.StartsWith('UNPACKED\',[StringComparison]::Ordinal) -and (!$originals.ContainsKey($source.Path) -or $originals[$source.Path]-ine $source.SHA256)){throw 'Resource source differs from original ROM extraction receipt.'}
            if([DqixPreparationFiles]::Hash($sourcePath,$CancellationToken)-ine $source.SHA256){throw 'ROM resource source hash changed.'}
        }
        if(![DqixPreparationFiles]::ReceiptPinMatches($receiptPath,$package.ReceiptSHA256,$CancellationToken) -or [DqixPreparationFiles]::Hash($manifestPath,$CancellationToken)-ine $package.ManifestSHA256){throw 'Resource binding changed during verification.'}
    }
    if(![DqixPreparationFiles]::ReceiptPinMatches($extractionPath,$Binding.ExtractionReceiptSHA256,$CancellationToken)){throw 'Extraction receipt changed during resource verification.'}
}
