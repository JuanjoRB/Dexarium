using System.Text.Json;
using System.Security.Cryptography;

namespace Dexarium.Domain;

public record Capability(string Game, int Generation, string Region, string Format,
    bool Recognized, bool Readable, bool Writable, string Entity, bool EntityReadable,
    bool Trading, bool OfficialMigration, string Profile);
public record Route(string From, string To, string Rule);
public record Registry(int[] Generations, Capability[] Games, Route[] Routes)
{
    public static Registry Load(Stream input) =>
        JsonSerializer.Deserialize<Registry>(input) ?? throw new InvalidDataException();
    public static Registry Default { get; } = Load(typeof(Registry).Assembly.GetManifestResourceStream("registry.json")!);
}

public record Monster(int Species, string Name, string Nickname, int Box, int Slot,
    string? Form = null, bool Shiny = false)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public Attributes? Observations { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsEgg { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public (string Stat,int DV,int Experience)[] Training { get; init; } = [];
}
public record DexEntry(int Species, string Name, bool Seen, bool Owned);
public record Analysis(string Format, string Trainer, int TrainerId, string PlayTime,
    Monster[] Pokemon, DexEntry[] Dex, int Badges, int HallEntries, bool Daycare,
    int[] SetFlags, int ActiveBox);
public sealed record LinkReceipt(string TitleId,string TitleName,string BackupName,string Sender,
    string Timestamp,DateTimeOffset Received,string PayloadHash,string SaveHash,bool IsZip);

public record Metadata(Guid Id, string Filename, string? Game, string Format,
    string Trainer, int TrainerId, string Hash, string[]? Aliases = null)
{
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public TradeDex[]? TradeDex {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public LinkReceipt[]? LinkHistory {get;init;}
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? RetainedAs { get; init; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool SeparateProfile { get; init; }
    [System.Text.Json.Serialization.JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional { get; init; }
    public bool HasFilename(string name) => name == Filename || (Aliases?.Contains(name) ?? false);
}
public record Duplicate(Guid SaveId, string Filename, string Hash);
public record Original(Metadata Info, byte[] Bytes, byte[]? WorkingBytes = null);
public record Collection(Guid Id, Original[] Saves, int Version = 2)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public Original[] Retained { get; init; } = [];
    [System.Text.Json.Serialization.JsonIgnore]
    public Original[] AllSaves => Retained.Length==0 ? Saves : [..Saves,..Retained];
    [System.Text.Json.Serialization.JsonIgnore]
    public PermanentDeletion? Deletion { get; init; }
    public bool References(Guid id)=>Data is {} graph &&
        (graph.Representations.Any(r=>r.Source?.SaveId==id) || graph.Locations.Any(l=>l.SaveId==id)
            || graph.History.Any(h=>h.Destination?.SaveId==id) || graph.ReleasedSlots?.Any(s=>s.Source.SaveId==id)==true);

    [System.Text.Json.Serialization.JsonIgnore]
    public byte[]? SourceCatalog { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public bool ExportOnly { get; init; }
    public CollectionData? Data { get; init; } = Version == 2 ? new() : null;
}
public interface IWorkingSave
{
    byte[] Without(Original source, IReadOnlyDictionary<SourceSlot,string> removed);
}
public interface IRecovery
{
    int Cleanup(string path,string revision);
}
public interface IEntityCapture
{
    void Capture(Original source, Analysis report, CollectionData target);
}
public static class Digest
{
    public static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data));
}
public interface IPokemonEngine
{
    Analysis Analyze(byte[] input);
}
public interface ISaveAdapter
{
    Analysis Read(byte[] input);
    void CheckTitle(Analysis result, string? title);
}
public interface ICatalog
{
    byte[] Build(Collection archive);
}
public interface IArchive
{
    Collection Open(string path);
    void Publish(string path, Collection value, string? expectedHash);
}

public interface ISeventhCodec
{
    Attributes InspectSeventh(string format,byte[] data);
    byte[] ExportSeventh(string format,byte[] data,bool encrypted);
    TransferPayload PrepareSeventh(EntityFormat source,byte[] data,byte[] destination,bool party,int? vcLanguage=null);
}
public interface ISixthCodec
{
    Attributes InspectSixth(string format,byte[] data);
    byte[] ExportSixth(string format,byte[] data,bool encrypted);
    TransferPayload PrepareSixth(EntityFormat source,byte[] data,byte[] destination,bool party);
}
public interface IUnovaCodec
{
    Attributes InspectFifth(string format,byte[] data);
    byte[] ExportFifth(string format,byte[] data,bool encrypted=false);
    TransferPayload PrepareFifth(EntityFormat source,byte[] bytes,string destination,bool party);
}

public interface IDsCodec
{
    Attributes InspectFourth(string format,byte[] data);
    byte[] ExportFourth(string format,byte[] data,bool encrypted=false);
    TransferPayload PrepareFourth(EntityFormat source,byte[] bytes,string destination,bool party);
}

public interface IAdvanceCodec
{
    Attributes InspectThird(string format,byte[] data);
    byte[] ExportThird(string format,byte[] data);
}

public interface IEntityCodec
{
    (string Stat,int DV,int Experience)[] Training(string format,byte[] bytes);
    Attributes InspectPk1(byte[] bytes);
    byte[] FramePk1(string format, byte[] bytes);
    string SpeciesNameFor(string? species);
    string MoveNameFor(string id);
}
