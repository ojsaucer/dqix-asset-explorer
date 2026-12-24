<#
.SYNOPSIS
Bounded strict-CSV, byte-bound cache, cancellation, concurrency and path regressions.
#>
[CmdletBinding()]
param()
Set-StrictMode -Version Latest
$ErrorActionPreference='Stop'
. "$PSScriptRoot\DqixTestOutput.ps1"
$run=New-DqixTestRun 'vs'
trap { $failure=$_; Clear-DqixTestRun -Path $run -Quiet; throw $failure }
[void][IO.Directory]::CreateDirectory($run)
$env:TEMP=Join-Path $run 'compiler-work';$env:TMP=$env:TEMP
[void][IO.Directory]::CreateDirectory($env:TEMP)
$loaderAssembly=Join-Path $run 'Loader.dll'
Add-Type -Path @((Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixRow.cs'),(Join-Path $PSScriptRoot '..\tests\host\DqixRowPowerShell.cs'),(Join-Path $PSScriptRoot '..\src\DqixDesktop\DqixViewerStartup.cs')) -OutputAssembly $loaderAssembly -ReferencedAssemblies @('System.Core',[Management.Automation.PSObject].Assembly.Location)
[void][Reflection.Assembly]::LoadFrom($loaderAssembly)
$code=@'
using System;
using System.Collections.Generic;
using System.IO;
using System.Management.Automation;
using System.Text;
using System.Threading;
public static class StartupRegression
{
    public static readonly List<string> Passed = new List<string>();
    public static readonly List<string> Events = new List<string>();
    static void Check(bool value, string name) { if (!value) throw new Exception(name); Passed.Add(name); }
    static void Log(string value) { lock (Events) Events.Add(value); }
    static string Hash(string file) { using (var sha = System.Security.Cryptography.SHA256.Create()) using (var s = File.OpenRead(file)) return BitConverter.ToString(sha.ComputeHash(s)).Replace("-", ""); }
    static void Rewrite(string file, bool version)
    {
        byte[] bytes=File.ReadAllBytes(file);
        if(version)bytes[4]=99;else for(int i=8;i<12;i++)bytes[i]=255;
        using(var sha=System.Security.Cryptography.SHA256.Create()){
            string hash=BitConverter.ToString(sha.ComputeHash(bytes,0,bytes.Length-64)).Replace("-","");
            Encoding.ASCII.GetBytes(hash).CopyTo(bytes,bytes.Length-64);
        }
        File.WriteAllBytes(file,bytes);
    }
    static void Fail(Action action, string expected, string name)
    {
        bool failed = false;
        try { action(); } catch (Exception e) { failed = e.ToString().IndexOf(expected, StringComparison.OrdinalIgnoreCase) >= 0; }
        Check(failed, name);
    }
    static string Buffered(byte[] payload, int declared, long endDelta)
    {
        using(var stream=new MemoryStream())
        using(var writer=new BinaryWriter(stream))
        {
            writer.Write(declared);writer.Write(payload);writer.Flush();stream.Position=0;
            object reader=Compact(stream,stream.Length+endDelta);
            return (string)reader.GetType().GetMethod("ReadText").Invoke(reader,null);
        }
    }
    static object Compact(Stream stream,long end)
    {
        var type=typeof(DqixViewerStartup).GetNestedType("CompactReader",System.Reflection.BindingFlags.NonPublic);
        return Activator.CreateInstance(type,new object[]{stream,end});
    }
    sealed class ShortReads : MemoryStream
    {
        public ShortReads(byte[] bytes):base(bytes){}
        public override int Read(byte[] buffer,int offset,int count){return base.Read(buffer,offset,Math.Min(count,17));}
    }
    static void ReaderWindows(string unicode)
    {
        using(var stream=new MemoryStream())
        using(var writer=new BinaryWriter(stream))
        {
            byte[] first=Encoding.UTF8.GetBytes(new string('x',65529)),second=Encoding.UTF8.GetBytes(unicode);
            writer.Write(first.Length);writer.Write(first);writer.Write(second.Length);writer.Write(second);writer.Flush();stream.Position=0;
            object reader=Compact(stream,stream.Length);var read=reader.GetType().GetMethod("ReadText");
            Check((string)read.Invoke(reader,null)==new string('x',65529),"compact payload ending three bytes before window boundary is exact");
            Check((string)read.Invoke(reader,null)==unicode,"compact four-byte prefix crossing window boundary is exact");
            Check((long)reader.GetType().GetProperty("Position").GetValue(reader,null)==stream.Length,"compact logical position ends at exact payload boundary");
            stream.Position=0;reader=Compact(stream,stream.Length);var skip=reader.GetType().GetMethod("Skip");
            skip.Invoke(reader,new object[]{first.Length+4});
            Check((string)read.Invoke(reader,null)==unicode,"compact full-row skip outside the window preserves exact following offset");
            Fail(delegate{skip.Invoke(reader,new object[]{-1});},"Invalid full-row bounds","compact negative skip is rejected");
            Fail(delegate{skip.Invoke(reader,new object[]{1});},"Invalid full-row bounds","compact skip cannot cross declared payload boundary");
            using(var shortStream=new ShortReads(stream.ToArray()))
            {
                reader=Compact(shortStream,shortStream.Length);
                Check((string)read.Invoke(reader,null)==new string('x',65529)&&(string)read.Invoke(reader,null)==unicode,"compact short reads preserve exact multi-window text and Unicode");
            }
        }
    }
    public static void Run(string home)
    {
        Check(Buffered(new byte[0],0,0)==String.Empty,"buffered empty text retains exact empty value");
        string unicode="Exact name \u00e9 \u65e5 \ud83d\ude00";
        byte[] encoded=new UTF8Encoding(false,true).GetBytes(unicode);
        Check(Buffered(encoded,encoded.Length,0)==unicode,"reusable growing buffer retains exact Unicode/case/bytes");
        Fail(delegate{Buffered(new byte[]{0xE2,0x82},2,0);},"DecoderFallbackException","incomplete UTF8 remains rejected by buffered decoder");
        Fail(delegate{Buffered(new byte[]{0xF4,0x90,0x80,0x80},4,0);},"DecoderFallbackException","invalid Unicode scalar remains rejected");
        Fail(delegate{Buffered(encoded,encoded.Length,-1);},"Invalid text bounds","buffered text cannot cross its declared row boundary");
        Fail(delegate{Buffered(new byte[0],-1,0);},"Invalid text bounds","negative buffered text length rejects before allocation");
        Fail(delegate{Buffered(new byte[0],DqixViewerStartup.MaxText*4+1,0);},"Invalid text bounds","oversized buffered byte length rejects before allocation");
        Fail(delegate{Buffered(new byte[0],0,-1);},"Truncated integer","buffered length prefix remains bounded");
        byte[] tooManyChars=new byte[DqixViewerStartup.MaxText+1];for(int i=0;i<tooManyChars.Length;i++)tooManyChars[i]=65;
        Fail(delegate{Buffered(tooManyChars,tooManyChars.Length,0);},"Decoded text exceeds bound","decoded character limit is preserved with reusable buffer");
        ReaderWindows(unicode);
        string root = Path.Combine(home,"input");Directory.CreateDirectory(root);
        string file = Path.Combine(root,"assets.csv");
        string text = "AssetId,SourceTexture,Extra,Empty,LiteralNull\r\n\"id1\",\"name,quote\"\"\",\"{\"\"a\"\":1}\r\nline2\nline3\",,null\r\nid2,\"\",plain,,\"\"\r\n";
        File.WriteAllText(file,text,new UTF8Encoding(true));
        var input = new DqixStartupInput { Path=file,SHA256=Hash(file),Csv=true };
        var inputs = new DqixStartupInput[] { input };
        string cache = Path.Combine(home,"cache");
        string[] first;
        using(var c=DqixViewerStartup.Load(root,cache,"schema",inputs,CancellationToken.None,Log))
        {
            Check(c.CacheState=="cold","fresh build");
            Check(c.ResolvedRows==0,"startup never resolves full provenance");
            var table=c.Table("assets.csv");
            Check(table.Rows.Count==2&&table.Headers.Length==5,"exact row/header counts");
            var row=table.Rows[0].Resolve();
            first=new string[] { "id1","name,quote\"","{\"a\":1}\r\nline2\nline3","","null" };
            for(int i=0;i<first.Length;i++) Check((string)row.Properties[table.Headers[i]].Value==first[i],"all-column exact roundtrip "+i);
            Check(table.Rows[0].Field("SourceTexture")==first[1],"compact projection exact");
        }
        using(var c=DqixViewerStartup.Load(root,cache,"schema",inputs,CancellationToken.None,Log))
        {
            Check(c.CacheState=="warm"&&c.ResolvedRows==0,"warm compact reuse");
            using(var newer=DqixViewerStartup.Load(root,cache,"schema2",inputs,CancellationToken.None,Log)) Check(newer.CacheState=="cold","schema invalidation atomic replacement");
            Check((string)c.Table("assets.csv").Rows[0].Resolve().Properties["Extra"].Value==first[2],"old snapshot handles survive replacement");
        }
        string other=Path.Combine(home,"other-root");Directory.CreateDirectory(other);
        using(var c=DqixViewerStartup.Load(other,cache,"schema2",inputs,CancellationToken.None,Log)) Check(c.CacheState=="cold","root binding invalidation");
        string bin=Path.Combine(cache,"catalog.bin");
        using(var f=File.OpenWrite(bin))f.SetLength(30);
        using(var c=DqixViewerStartup.Load(root,cache,"schema",inputs,CancellationToken.None,Log)) Check(c.CacheState=="cold","truncated cache rebuild");
        using(var f=new FileStream(bin,FileMode.Open,FileAccess.ReadWrite)){f.Position=100;int b=f.ReadByte();f.Position=100;f.WriteByte((byte)(b^1));}
        using(var c=DqixViewerStartup.Load(root,cache,"schema",inputs,CancellationToken.None,Log)) Check(c.CacheState=="cold","checksum corruption rebuild");
        Rewrite(bin,true);
        using(var c=DqixViewerStartup.Load(root,cache,"schema",inputs,CancellationToken.None,Log)) Check(c.CacheState=="cold","unsupported version with valid checksum rejects and rebuilds");
        Rewrite(bin,false);
        using(var c=DqixViewerStartup.Load(root,cache,"schema",inputs,CancellationToken.None,Log)) Check(c.CacheState=="cold","negative string length with valid checksum bounded before allocation");
        var timestamp=File.GetLastWriteTimeUtc(file);byte[] original=File.ReadAllBytes(file);byte[] changed=(byte[])original.Clone();changed[changed.Length-5]^=1;
        try{
            File.WriteAllBytes(file,changed);File.SetLastWriteTimeUtc(file,timestamp);
            Fail(delegate{using(var c=DqixViewerStartup.Load(root,cache,"schema",inputs,CancellationToken.None,Log)){}},
                "AUTHORITATIVE HASH MISMATCH","warm cache rejects same-length same-timestamp changed bytes");
        }finally{File.WriteAllBytes(file,original);File.SetLastWriteTimeUtc(file,timestamp);}
        input.Path=Path.Combine(root,"missing.csv");
        Fail(delegate{using(var c=DqixViewerStartup.Load(root,cache,"schema",inputs,CancellationToken.None,Log)){}},
            "FileNotFoundException","missing authoritative input never falls back");
        input.Path=file;
        string helper=Path.Combine(root,"helper.txt");File.WriteAllText(helper,"helper-v1");
        var helperInput=new DqixStartupInput{Path=helper,SHA256=Hash(helper)};
        var bound=new DqixStartupInput[]{input,helperInput};
        using(var c=DqixViewerStartup.Load(root,cache,"schema",bound,CancellationToken.None,Log))Check(c.CacheState=="cold","helper fingerprint invalidates");
        File.WriteAllText(helper,"helper-v2");
        Fail(delegate{using(var c=DqixViewerStartup.Load(root,cache,"schema",bound,CancellationToken.None,Log)){}},
            "AUTHORITATIVE HASH MISMATCH","unapproved helper bytes fail");
        string cancelled=Path.Combine(home,"cancel-cache");
        using(var token=new CancellationTokenSource()){
            Fail(delegate{using(var c=DqixViewerStartup.Load(root,cancelled,"schema",inputs,token.Token,delegate(string s){if(s.StartsWith("Indexing",StringComparison.Ordinal))token.Cancel();})){}},
                "OperationCanceledException","mid-build cancellation propagates");
        }
        Check(!File.Exists(Path.Combine(cancelled,"catalog.bin"))&&Directory.GetFiles(cancelled,"*.part").Length==0,"no falsely complete cancelled cache or staged leftovers");
        using(var token=new CancellationTokenSource()){
            Fail(delegate{using(var c=DqixViewerStartup.Load(root,cancelled,"schema",inputs,token.Token,delegate(string s){if(s.StartsWith("Publishing",StringComparison.Ordinal))token.Cancel();})){}},
                "OperationCanceledException","precommit cancellation propagates");
        }
        Check(!File.Exists(Path.Combine(cancelled,"catalog.bin")),"precommit cancellation never publishes");
        using(var c=DqixViewerStartup.Load(root,cancelled,"schema",inputs,CancellationToken.None,Log)){}
        string prior=Hash(Path.Combine(cancelled,"catalog.bin"));
        using(var token=new CancellationTokenSource()){
            Fail(delegate{using(var c=DqixViewerStartup.Load(root,cancelled,"changed",inputs,token.Token,delegate(string s){if(s.StartsWith("Indexing",StringComparison.Ordinal))token.Cancel();})){}},
                "OperationCanceledException","cancelled rebuild propagates");
        }
        Check(prior==Hash(Path.Combine(cancelled,"catalog.bin")),"cancelled rebuild preserves previous complete cache");
        using(var held=new FileStream(Path.Combine(cancelled,"build.lock"),FileMode.Open,FileAccess.ReadWrite,FileShare.None))
        {
            // The timer-based CancellationTokenSource(ms) crashed powershell.exe with a
            // NullReferenceException in NotifyCancellation when the timer thread raced Dispose()
            // (pipeline #588, exit code 2). Cancel from a thread that is joined before Dispose().
            var token=new CancellationTokenSource();
            Exception cancelFailure=null;
            var canceller=new Thread(delegate(){
                try{ Thread.Sleep(100); token.Cancel(); }
                catch(Exception e){ cancelFailure=e; }
            });
            canceller.IsBackground=true;
            canceller.Start();
            try
            {
                Fail(delegate{using(var c=DqixViewerStartup.Load(root,cancelled,"schema",inputs,token.Token,Log)){}},
                    "OperationCanceledException","waiting builder cancellation");
            }
            finally
            {
                canceller.Join();
                token.Dispose();
            }
            Check(cancelFailure==null,"cancellation thread completed without error");
        }
        int cold=0,warm=0;Exception error=null;string parallel=Path.Combine(home,"parallel");
        ThreadStart build=delegate{try{using(var c=DqixViewerStartup.Load(root,parallel,"schema",inputs,CancellationToken.None,Log)){if(c.CacheState=="cold")Interlocked.Increment(ref cold);else Interlocked.Increment(ref warm);}}catch(Exception e){error=e;}};
        var a=new Thread(build);var bthread=new Thread(build);a.Start();bthread.Start();
        Check(a.Join(10000)&&bthread.Join(10000)&&error==null&&cold==1&&warm==1,"parallel builders publish exactly one generation");
        string unsafeCache=Path.Combine(home,"inherited");Directory.CreateDirectory(unsafeCache);
        Fail(delegate{DqixViewerStartup.PrivateDirectory(unsafeCache);},"not private","nonprivate cache ACL rejected");
        Fail(delegate{DqixViewerStartup.PrivateDirectory(Path.Combine(root,"child"));},"manifest/export","cache beneath inputs rejected");
        Fail(delegate{DqixViewerStartup.PrivateDirectory(Path.Combine(home,"native","child"));},"protected","cache beneath native tree rejected");
        string[] invalid={"a,a\nx,y","a,A\nx,y",",a\nx,y","a,b\nx","a\n\"x\"bad","a\nx\"bad","a\n\"open"};
        for(int i=0;i<invalid.Length;i++){
            File.WriteAllText(file,invalid[i]);input.SHA256=Hash(file);
            Fail(delegate{using(var c=DqixViewerStartup.Load(root,cache,"schema",inputs,CancellationToken.None,Log)){}},
                "InvalidDataException","strict malformed CSV "+i);
        }
        File.WriteAllBytes(file,new byte[]{97,10,0xc0,0xaf});input.SHA256=Hash(file);
        Fail(delegate{using(var c=DqixViewerStartup.Load(root,cache,"schema",inputs,CancellationToken.None,Log)){}},
            "DecoderFallbackException","invalid UTF8 fails");
        Check(Events.Exists(delegate(string s){return s.StartsWith("REBUILD",StringComparison.Ordinal);}),"corruption/rebuild surfaced in log");
    }
}
'@
# Use a named in-proof assembly so both compilations resolve the identical loader.
Add-Type -TypeDefinition $code -ReferencedAssemblies @('System.Core',[Management.Automation.PSObject].Assembly.Location,$loaderAssembly)
[StartupRegression]::Run($run)
$junction=Join-Path $run 'junction'
try {
    [void](New-Item -ItemType Junction -Path $junction -Target (Join-Path $run 'input'))
    $rejected=$false
    try{[DqixViewerStartup]::PrivateDirectory($junction)}catch{$rejected=$_.Exception.ToString().Contains('Reparse-point')}
    if(!$rejected){throw 'Cache junction accepted'}
}finally{if(Test-Path -LiteralPath $junction){[IO.Directory]::Delete($junction)}}
$tokens=$null;$parseErrors=$null
$initializer=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'Initialize-DqixViewerStartup.ps1'),[ref]$tokens,[ref]$parseErrors)
if($parseErrors.Count -ne 0){throw ('Initialize-DqixViewerStartup.ps1 parse error: '+$parseErrors[0].Message)}
$cacheAssignments=@($initializer.FindAll({param($node) $node -is [Management.Automation.Language.AssignmentStatementAst] -and $node.Left -is [Management.Automation.Language.VariableExpressionAst] -and $node.Left.VariablePath.UserPath -ieq 'CacheDirectory'},$true))
if($cacheAssignments.Count -ne 0){throw 'Initialize-DqixViewerStartup.ps1 overwrites its CacheDirectory parameter (PowerShell variable names are case-insensitive).'}
$compileAssignments=@($initializer.FindAll({param($node) $node -is [Management.Automation.Language.AssignmentStatementAst] -and $node.Left -is [Management.Automation.Language.VariableExpressionAst] -and $node.Left.VariablePath.UserPath -ieq 'compileCacheDirectory'},$true))
if($compileAssignments.Count -lt 1){throw 'Initialize-DqixViewerStartup.ps1 no longer keeps the compile cache in its own variable.'}
function Get-DqixDeclaredHelpers([string]$ScriptPath){
    $helperTokens=$null;$helperErrors=$null
    $tree=[Management.Automation.Language.Parser]::ParseFile($ScriptPath,[ref]$helperTokens,[ref]$helperErrors)
    if($helperErrors.Count -ne 0){throw ('Helper list parse error in '+$ScriptPath+': '+$helperErrors[0].Message)}
    $names=New-Object System.Collections.Generic.List[string]
    $assignments=$tree.FindAll({param($node) $node -is [Management.Automation.Language.AssignmentStatementAst] -and $node.Left -is [Management.Automation.Language.VariableExpressionAst] -and $node.Left.VariablePath.UserPath -ieq 'helpers'},$true)
    foreach($assignment in $assignments){
        $literals=$assignment.Right.FindAll({param($node) $node -is [Management.Automation.Language.StringConstantExpressionAst]},$true)
        foreach($literal in $literals){ if($literal.Value -match '\.cs$' -and -not $names.Contains($literal.Value)){ $names.Add($literal.Value) } }
    }
    return [string[]]$names.ToArray()
}
$compileHelpers=Get-DqixDeclaredHelpers (Join-Path $PSScriptRoot 'CompileAll2.ps1')
$startupHelpers=Get-DqixDeclaredHelpers (Join-Path $PSScriptRoot 'Initialize-DqixViewerStartup.ps1')
$missingStartup=@($compileHelpers|Where-Object{$startupHelpers -notcontains $_})
if($missingStartup.Count -ne 0){throw ('Initialize-DqixViewerStartup.ps1 helper list is missing CompileAll2.ps1 helpers: '+($missingStartup -join ', '))}
$extraStartup=@($startupHelpers|Where-Object{$compileHelpers -notcontains $_})
if($extraStartup.Count -ne 0){throw ('Initialize-DqixViewerStartup.ps1 helper list has helpers absent from CompileAll2.ps1: '+($extraStartup -join ', '))}
[ordered]@{Status='passed';Assertions=[StartupRegression]::Passed.Count+3;Checks=[StartupRegression]::Passed;ReparseRejected=$true;Events=[StartupRegression]::Events;Artifacts=$run}|ConvertTo-Json -Depth 8|Set-Content "$run\summary.json" -Encoding UTF8
Write-Output "$([StartupRegression]::Passed.Count+3) startup assertions passed: $run"
Clear-DqixTestRun -Path $run -Quiet
exit 0
