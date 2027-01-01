/// <summary>Plain facts and stored bytes for one verified nested ROM member.</summary>
public sealed class DqixRelationMemberData
{
    public string RelationPath;
    public string SourceRomPath;
    public string ParentRelationPath;
    public string MemberName;
    public string Layout;
    public string OffsetLayer;
    public string Reason;
    public long? RomOffset;
    public long ContainerOffset = -1;
    public int StoredLength;
    public byte[] StoredBytes;
    public byte[] DecodedBytes;
    public string StoredSha256;
    public string DecodedSha256;
}
