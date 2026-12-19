namespace Dexarium.Domain;

public record StorageTarget(int Box,int Used,int Capacity,int? FirstFree=null)
{
    public int Free=>Capacity-Used;
    public string Name=>Box==0?"Party":$"PC box {Box}";
}
public record TransferPayload(EntityFormat Format,byte[] Bytes,Attributes Observations,string Warning);
public record Arrival(int Box,byte[] Bytes,int? Slot=null);
public interface ITransferCodec
{
    TransferPayload Prepare(EntityFormat source,byte[] bytes,int destination,bool party);
}
public interface ITransferStorage : IWorkingSave
{
    StorageTarget[] Storage(Original save);
    byte[] Compose(Original source,IReadOnlyDictionary<SourceSlot,string> removed,IReadOnlyList<Arrival> arrivals,
        IReadOnlyDictionary<SourceSlot,byte[]>? edits=null);
}
public static class SaveTitles
{
    public static string Display(this Metadata info)=>info.Game??Family(info.Format);
    public static string Family(string format)=>string.Join(" / ",Registry.Default.Games
        .Where(g=>g.Format==format).Select(g=>g.Game).DefaultIfEmpty("Unrecognized game"));
}
