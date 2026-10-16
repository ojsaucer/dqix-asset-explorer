[CmdletBinding()]
param([string]$CheckpointPath)
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
if(!$CheckpointPath){$CheckpointPath=Join-Path $PSScriptRoot 'TEXTURE_LIBRARY_V2.work\obg-recovery-20261013\integration-v3\checkpoint\viewer-checkpoint.json'}
$run=Join-Path $PSScriptRoot ('TEST_STARTUP\parity_'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($run)
$env:TEMP=Join-Path $run 'compiler-work';$env:TMP=$env:TEMP;[void][IO.Directory]::CreateDirectory($env:TEMP)
$loaded=& "$PSScriptRoot\Initialize-DqixViewerStartup.ps1" -CheckpointPath $CheckpointPath -CacheDirectory (Join-Path $PSScriptRoot 'VIEWER_USER_DATA\startup-cache') -ProgressState ([hashtable]::Synchronized(@{Phase='';Notice=''})) -CancellationToken ([Threading.CancellationToken]::None)
$code=@'
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Management.Automation;
using System.Reflection;
using System.Text;
using System.Threading;
public static class ExpandedStartupParity
{
    public static Dictionary<string,object> Compare(object catalog,string root)
    {
        Type loader=catalog.GetType().Assembly.GetType("DqixViewerStartup");
        MethodInfo parse=loader.GetMethod("Csv");
        string[] projection=(string[])loader.GetField("Projection",BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
        long rows=0,cells=0,compactCells=0;
        var tables=new List<object>();
        foreach(string name in new string[]{"assets.csv","occurrences.csv","obg-sources.csv"})
        {
            object table=catalog.GetType().GetMethod("Table").Invoke(catalog,new object[]{name});
            var records=(IList)table.GetType().GetField("Rows").GetValue(table);
            string[] headers=(string[])table.GetType().GetField("Headers").GetValue(table);
            var indexes=new Dictionary<string,int>(StringComparer.Ordinal);
            for(int i=0;i<headers.Length;i++)indexes.Add(headers[i],i);
            long tableCells=0;
            using(var file=new FileStream(Path.Combine(root,name),FileMode.Open,FileAccess.Read,FileShare.Read))
            using(var reader=new StreamReader(file,new UTF8Encoding(false,true),true,65536))
            {
                var iterator=((IEnumerable)parse.Invoke(null,new object[]{reader,CancellationToken.None})).GetEnumerator();
                try{
                    if(!iterator.MoveNext())throw new Exception("No source header");
                    string[] sourceHeader=(string[])iterator.Current;
                    if(sourceHeader.Length!=headers.Length)throw new Exception("Header width differs");
                    for(int i=0;i<headers.Length;i++)if(sourceHeader[i]!=headers[i])throw new Exception("Header order/value differs");
                    MethodInfo resolve=null;FieldInfo compact=null;
                    for(int r=0;r<records.Count;r++)
                    {
                        if(!iterator.MoveNext())throw new Exception("Source row missing");
                        string[] expected=(string[])iterator.Current;
                        if(resolve==null){resolve=records[r].GetType().GetMethod("Resolve");compact=records[r].GetType().GetField("Compact",BindingFlags.Instance|BindingFlags.NonPublic);}
                        var actual=(PSObject)resolve.Invoke(records[r],null);
                        int c=0;
                        foreach(PSPropertyInfo p in actual.Properties)
                        {
                            if(c>=headers.Length||p.Name!=headers[c]||(string)p.Value!=expected[c])throw new Exception("Full original column order/value differs: "+name+" row "+r+" column "+c);
                            c++;cells++;tableCells++;
                        }
                        if(c!=headers.Length)throw new Exception("Full row lost columns");
                        string[] projected=(string[])compact.GetValue(records[r]);
                        for(int i=0;i<projection.Length;i++)
                        {
                            int index;string value=indexes.TryGetValue(projection[i],out index)?expected[index]:"";
                            if(projected[i]!=value)throw new Exception("Compact field differs: "+projection[i]);
                            compactCells++;
                        }
                        rows++;
                    }
                    if(iterator.MoveNext())throw new Exception("Source has extra rows");
                }finally{((IDisposable)iterator).Dispose();}
            }
            tables.Add(new{Table=name,Rows=records.Count,Columns=headers.Length,ExactCells=tableCells});
        }
        return new Dictionary<string,object>{{"Rows",rows},{"ExactFullCells",cells},{"ExactCompactCells",compactCells},{"Tables",tables}};
    }
}
'@
Add-Type -TypeDefinition $code -ReferencedAssemblies @('System.Core',[Management.Automation.PSObject].Assembly.Location)
try{
    $watch=[Diagnostics.Stopwatch]::StartNew()
    $result=[ExpandedStartupParity]::Compare($loaded.Library.Catalog,$loaded.ManifestDirectory)
    $loaded.Library.Catalog.VerifyInputs([Threading.CancellationToken]::None)
    $result.Add('Status','passed');$result.Add('ElapsedSeconds',$watch.Elapsed.TotalSeconds);$result.Add('CacheFingerprint',$loaded.Fingerprint)
    $result.Add('Method','Streaming actual strict CSV rows vs complete PSObject property order/values and every compact projection. No whole-file Import-Csv; synthetic quoted/newline/empty convention independently checked by Import-Csv in isolated proof.')
    $result|ConvertTo-Json -Depth 8|Set-Content "$run\summary.json" -Encoding UTF8
    Write-Output ($result|ConvertTo-Json -Compress -Depth 5)
}finally{$loaded.Library.Catalog.Dispose()}
