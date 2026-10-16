using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

// Streaming additive unions retain every historical cell; only view paths/counts change.
public static class DqixAdditiveCohort
{
    public sealed class Result
    {
        public int BaseAssets, BaseOccurrences, Assets, Occurrences, NewAssets, Aliases, CandidateRows, ReviewRows;
    }
    public static IEnumerable<Dictionary<string,string>> Rows(string path)
    {
        using (var reader = new StreamReader(path))
        {
            string[] header = null;
            foreach (var cells in DqixViewerStartup.Csv(reader, CancellationToken.None))
            {
                if (header == null) { header = cells; Require(header.Distinct(StringComparer.Ordinal).Count() == header.Length, "Duplicate CSV columns."); continue; }
                Require(cells.Length == header.Length, "CSV row width differs.");
                var row = new Dictionary<string,string>(StringComparer.Ordinal);
                for (int i=0; i<header.Length; i++) row.Add(header[i], cells[i]);
                yield return row;
            }
        }
    }
    static string[] Header(string path)
    {
        using (var reader = new StreamReader(path)) return DqixViewerStartup.Csv(reader, CancellationToken.None).First();
    }
    static string Field(Dictionary<string,string> row,string name) { string value; return row.TryGetValue(name,out value)?value:""; }
    static void Require(bool ok,string message) { if(!ok) throw new InvalidDataException(message); }
    static string Full(string root,string path) { return Path.GetFullPath(Path.IsPathRooted(path)?path:Path.Combine(root,path)); }
    static string View(string root,string full) { return Uri.UnescapeDataString(new Uri(root.TrimEnd('\\')+"\\").MakeRelativeUri(new Uri(full)).ToString()).Replace('/','\\'); }
    static void Write(StreamWriter output,string[] header,Dictionary<string,string> row)
    { output.WriteLine(String.Join(",",header.Select(c=>"\""+Field(row,c).Replace("\"","\"\"")+"\""))); }
    static string Target(Dictionary<string,string> row)
    { return Field(row,"Source")+"\0"+Field(row,"SourcePath")+"\0"+Field(row,"SourceTexture")+"\0"+Field(row,"Palette")+"\0"+Field(row,"OriginalId"); }
    public static Dictionary<string,string>[] Matches(string assets,string[] hashes)
    {
        var wanted=new HashSet<string>(hashes,StringComparer.Ordinal);var found=new List<Dictionary<string,string>>();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var row in Rows(assets))
        {
            Require(seen.Add(Field(row,"PixelHash")),"Duplicate baseline pixel identity.");
            if(wanted.Contains(Field(row,"PixelHash"))) found.Add(row);
        }
        return found.ToArray();
    }
    public static Result Merge(string baseline,string supplement,string candidates,string output,Action<string> progress)
    {
        Directory.CreateDirectory(output);
        var result=new Result();
        var incoming=Rows(candidates).ToArray();
        Require(incoming.Length>0 && incoming.Length<=256,"Additive union requires a bounded explicit delta.");
        var matched=Matches(Path.Combine(baseline,"assets.csv"),incoming.Select(r=>Field(r,"PixelHash")).ToArray());
        var byHash=matched.ToDictionary(r=>Field(r,"PixelHash"),StringComparer.Ordinal);
        var newAssets=Rows(Path.Combine(supplement,"assets.csv")).ToArray();
        foreach(var row in newAssets) Require(!byHash.ContainsKey(Field(row,"PixelHash")),"Supplement collides with baseline.");
        var known=new Dictionary<string,string>(StringComparer.Ordinal);
        var expected=new Dictionary<string,int>(StringComparer.Ordinal);
        var actual=new Dictionary<string,int>(StringComparer.Ordinal);
        var additions=new Dictionary<string,int>(StringComparer.Ordinal);
        foreach(var row in matched) row["Path"]=Full(baseline,Field(row,"Path"));
        foreach(var row in newAssets)
        {
            row["Path"]=Full(supplement,Field(row,"Path"));row["ThumbnailPath"]=Full(supplement,Field(row,"ThumbnailPath"));
            byHash.Add(Field(row,"PixelHash"),row);
        }
        foreach(var row in incoming)
        {
            Dictionary<string,string> asset;
            Require(byHash.TryGetValue(Field(row,"PixelHash"),out asset),"Delta pixel identity absent.");
            string id=Field(asset,"AssetId");
            if(!additions.ContainsKey(id)) additions[id]=0;
            additions[id]++;
            if(matched.Any(m=>Field(m,"AssetId")==id))result.Aliases++;
        }
        string[] assetHeader=Header(Path.Combine(baseline,"assets.csv"));
        string[] occurrenceHeader=Header(Path.Combine(baseline,"occurrences.csv")).Union(Header(candidates),StringComparer.Ordinal).ToArray();
        using(var writer=new StreamWriter(Path.Combine(output,"assets.csv"),false,new System.Text.UTF8Encoding(false)))
        {
            Write(writer,assetHeader,assetHeader.ToDictionary(c=>c,c=>c));
            foreach(var row in Rows(Path.Combine(baseline,"assets.csv")))
            {
                string id=Field(row,"AssetId");Require(!known.ContainsKey(id),"Duplicate baseline asset ID.");
                known.Add(id,Full(baseline,Field(row,"Path")));int n=Int32.Parse(Field(row,"OccurrenceCount"));
                if(additions.ContainsKey(id))n+=additions[id];
                expected.Add(id,n);actual.Add(id,0);
                row["Path"]=View(output,known[id]);row["ThumbnailPath"]=View(output,Full(baseline,Field(row,"ThumbnailPath")));
                row["OccurrenceCount"]=n.ToString(System.Globalization.CultureInfo.InvariantCulture);Write(writer,assetHeader,row);result.BaseAssets++;
                if((result.BaseAssets&8191)==0 && progress!=null)progress("assets:"+result.BaseAssets);
            }
            foreach(var row in newAssets)
            {
                string id=Field(row,"AssetId");Require(!known.ContainsKey(id),"New asset ID collision.");
                known.Add(id,Field(row,"Path"));Require(additions[id]==Int32.Parse(Field(row,"OccurrenceCount")),"New asset count differs.");
                expected.Add(id,additions[id]);actual.Add(id,0);
                row["Path"]=View(output,Field(row,"Path"));row["ThumbnailPath"]=View(output,Field(row,"ThumbnailPath"));
                Write(writer,assetHeader,row);result.NewAssets++;
            }
        }
        var targets=new HashSet<string>(incoming.Select(Target),StringComparer.Ordinal);
        Require(targets.Count==incoming.Length,"Duplicate delta target.");
        using(var writer=new StreamWriter(Path.Combine(output,"occurrences.csv"),false,new System.Text.UTF8Encoding(false)))
        {
            Write(writer,occurrenceHeader,occurrenceHeader.ToDictionary(c=>c,c=>c));
            foreach(var row in Rows(Path.Combine(baseline,"occurrences.csv")))
            {
                Require(!targets.Contains(Target(row)),"Delta repeats an existing occurrence.");
                string id=Field(row,"AssetId");Require(known.ContainsKey(id),"Orphan baseline occurrence.");
                Require(String.Equals(Full(baseline,Field(row,"CanonicalPath")),known[id],StringComparison.OrdinalIgnoreCase),"Baseline canonical path differs.");
                row["CanonicalPath"]=View(output,known[id]);Write(writer,occurrenceHeader,row);actual[id]++;result.BaseOccurrences++;
                if((result.BaseOccurrences&8191)==0 && progress!=null)progress("occurrences:"+result.BaseOccurrences);
            }
            foreach(var row in incoming)
            {
                var asset=byHash[Field(row,"PixelHash")];string id=Field(asset,"AssetId");
                row["AssetId"]=id;row["CanonicalPath"]=View(output,known[id]);
                Write(writer,occurrenceHeader,row);actual[id]++;
            }
        }
        foreach(var pair in expected)Require(pair.Value==actual[pair.Key],"Per-asset occurrence count differs.");
        string oldCandidates=Path.Combine(baseline,"candidates.csv");
        string[] candidateHeader=Header(oldCandidates).Union(Header(candidates),StringComparer.Ordinal).ToArray();
        using(var writer=new StreamWriter(Path.Combine(output,"candidates.csv"),false,new System.Text.UTF8Encoding(false)))
        {
            Write(writer,candidateHeader,candidateHeader.ToDictionary(c=>c,c=>c));
            foreach(var row in Rows(oldCandidates))
            {
                Require(!targets.Contains(Target(row)),"Delta repeats a baseline candidate.");
                Write(writer,candidateHeader,row);result.CandidateRows++;
                if((result.CandidateRows&8191)==0 && progress!=null)progress("candidates:"+result.CandidateRows);
            }
            foreach(var row in Rows(candidates)){Write(writer,candidateHeader,row);result.CandidateRows++;}
        }
        File.Copy(Path.Combine(baseline,"review.csv"),Path.Combine(output,"review.csv"));
        foreach(var unused in Rows(Path.Combine(output,"review.csv")))result.ReviewRows++;
        if(File.Exists(Path.Combine(baseline,"obg-sources.csv")))File.Copy(Path.Combine(baseline,"obg-sources.csv"),Path.Combine(output,"obg-sources.csv"));
        result.Assets=result.BaseAssets+result.NewAssets;result.Occurrences=result.BaseOccurrences+incoming.Length;
        if(progress!=null)progress("merge-complete:"+result.Assets+"/"+result.Occurrences);
        return result;
    }
    public static void VerifyPreservedCells(string baseline,string combined,Action<string> progress)
    {
        foreach(string file in new[]{"assets.csv","occurrences.csv","candidates.csv"})
        using(var current=Rows(Path.Combine(combined,file)).GetEnumerator())
        {
            int count=0;
            foreach(var old in Rows(Path.Combine(baseline,file)))
            {
                Require(current.MoveNext(),"Baseline row disappeared.");
                foreach(var cell in old)
                {
                    string actual=Field(current.Current,cell.Key);
                    if((file=="assets.csv"&&(cell.Key=="Path"||cell.Key=="ThumbnailPath"))||
                        (file=="occurrences.csv"&&cell.Key=="CanonicalPath"))
                        Require(String.Equals(Full(baseline,cell.Value),Full(combined,actual),StringComparison.OrdinalIgnoreCase),"Preserved path changed.");
                    else if(file=="assets.csv"&&cell.Key=="OccurrenceCount")
                        Require(Int32.Parse(actual)>=Int32.Parse(cell.Value),"Historical occurrence count decreased.");
                    else Require(actual==cell.Value,"Historical cell changed: "+file+"/"+cell.Key);
                }
                count++;if((count&8191)==0&&progress!=null)progress("verified-"+file+":"+count);
            }
        }
        Require(DqixAssetContainers.Hash(File.ReadAllBytes(Path.Combine(baseline,"review.csv")))==
            DqixAssetContainers.Hash(File.ReadAllBytes(Path.Combine(combined,"review.csv"))),"Historical review changed.");
    }
}
