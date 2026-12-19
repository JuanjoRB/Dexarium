using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dexarium.Domain;

public record UniversalContext(string Id,int AdapterVersion,string Format,string? Game,int? Generation)
{
    [JsonExtensionData] public Dictionary<string,JsonElement>? Additional {get;init;}
}

// This evidence describes the Pokémon's OT, never the destination save owner.
public record UniversalTrainer(Guid OriginalRepresentation,string Name,int Tid,int? Sid,string Encoding,string RawNameHex)
{
    [JsonExtensionData] public Dictionary<string,JsonElement>? Additional {get;init;}
}

public record UniversalValue(bool Present,JsonElement? Value)
{
    [JsonExtensionData] public Dictionary<string,JsonElement>? Additional {get;init;}
    public static UniversalValue Missing()=>new(false,null);
    public static UniversalValue Of<T>(T value)=>new(true,JsonSerializer.SerializeToElement(value));
}

public record UniversalField(string Key,UniversalValue Before,UniversalValue After,string Origin,string Explanation)
{
    [JsonExtensionData] public Dictionary<string,JsonElement>? Additional {get;init;}
}

public record UniversalRecord(int Schema,string Policy,string Engine,Guid Pokemon,Guid Original,Guid Parent,
    string OriginalHash,string ParentHash,string ResultHash,UniversalContext From,UniversalContext To,
    UniversalTrainer Trainer,string Seed,UniversalField[] Fields,string Integrity)
{
    [JsonExtensionData] public Dictionary<string,JsonElement>? Additional {get;init;}
}

public record UniversalConflict(string Key,UniversalValue Remembered,UniversalValue Projected,UniversalValue Current,
    string Explanation);

// A read-only field plan, not an encoded Pokémon or permission to write a save.
public record UniversalRestoration(IReadOnlyDictionary<string,UniversalValue> Unchanged,
    UniversalConflict[] Conflicts)
{
    public bool NeedsDecisions=>Conflicts.Length!=0;
}

public static class UniversalPreservation
{
    public const string Key="dexarium.universal-transfer";
    public const string Policy="dexarium.universal/1";
    static readonly JsonSerializerOptions Strict=new(){AllowDuplicateProperties=false,
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};

    static bool Hash(string? value)=>value is {Length:64} && value.All(char.IsAsciiHexDigitUpper);
    static void Require(bool condition,string message)
    {
        if(!condition)throw new InvalidDataException("Universal preservation: "+message);
    }
    static string Seal(UniversalRecord value)=>Digest.Hash(JsonSerializer.SerializeToUtf8Bytes(value with {Integrity=""}));
    public static string Seed(Guid pokemon,string originalHash,string parentHash,UniversalContext target,string policy=Policy)=>
        Digest.Hash(JsonSerializer.SerializeToUtf8Bytes(new {Policy=policy,Identity=pokemon,
            Original=originalHash,Parent=parentHash,Target=target}));
    static void Value(UniversalValue? value)
    {
        Require(value!=null,"a field value is missing.");
        Require(value!.Present?value.Value is null || value.Value.Value.ValueKind!=JsonValueKind.Undefined:value.Value==null,
            "absent and present field values are inconsistent.");
    }
    static void Context(UniversalContext? value)
    {
        Require(value!=null && !string.IsNullOrWhiteSpace(value.Id) && value.AdapterVersion>0 &&
            !string.IsNullOrWhiteSpace(value.Format) && value.Generation is null or >0,"invalid game context.");
    }

    public static bool HasRecord(PokemonRepresentation representation)=>representation.Attributes.Additional?.ContainsKey(Key)==true;
    // A conversion envelope binds one immutable result hash. Edited children keep
    // the parent link, not a copied envelope claiming the old bytes are their own.
    public static Dictionary<string,JsonElement>? EditExtensions(Attributes source)=>source.Additional?
        .Where(pair=>pair.Key!=Key).ToDictionary(pair=>pair.Key,pair=>pair.Value.Clone(),StringComparer.Ordinal);

    public static UniversalRecord? Read(PokemonRepresentation representation)
    {
        if(representation.Attributes.Additional?.TryGetValue(Key,out var json)!=true)return null;
        try{
            var record=json.Deserialize<UniversalRecord>(Strict);
            Require(record!=null,"the record is empty.");
            Check(record!);
            return record;
        }catch(JsonException ex){throw new InvalidDataException("Universal preservation: malformed record.",ex);}
    }

    static void Check(UniversalRecord record)
    {
        Require(record.Schema==1,"this preservation schema is unsupported. Keep this archive and use a compatible reader.");
        Require(!string.IsNullOrWhiteSpace(record.Policy) && !string.IsNullOrWhiteSpace(record.Engine),"missing policy or engine version.");
        Require(record.Pokemon!=Guid.Empty && record.Original!=Guid.Empty && record.Parent!=Guid.Empty,
            "missing identity or lineage.");
        Require(Hash(record.OriginalHash) && Hash(record.ParentHash) && Hash(record.ResultHash) &&
            Hash(record.Seed) && Hash(record.Integrity),"invalid integrity reference.");
        Context(record.From);Context(record.To);
        UniversalItems.Read(record.To);
        Require(record.Trainer is {} trainer && trainer.OriginalRepresentation==record.Original &&
            trainer.Name!=null && trainer.Tid is >=0 and <=65535 && trainer.Sid is null or >=0 and <=65535 &&
            !string.IsNullOrWhiteSpace(trainer.Encoding) && trainer.RawNameHex is {Length:>0 and <=2048} raw &&
            raw.Length%2==0 && raw.All(char.IsAsciiHexDigitUpper),"invalid original trainer evidence.");
        Require(record.Trainer.Sid==null || record.From.Generation is not (1 or 2) || record.Parent!=record.Original,
            "Generation I and II have no original secret trainer ID.");
        Require(record.Fields!=null,"missing displaced fields.");
        var keys=new HashSet<string>(StringComparer.Ordinal);
        foreach(var field in record.Fields!){
            Require(field!=null && !string.IsNullOrWhiteSpace(field.Key) && keys.Add(field.Key) &&
                field.Origin is "Source" or "Generated" or "UserSelected" && !string.IsNullOrWhiteSpace(field.Explanation),
                "invalid or repeated displaced field.");
            Value(field!.Before);Value(field.After);
        }
        Require(Seal(record)==record.Integrity,"the preservation record changed or is damaged.");
    }

    // Prepare extension metadata for caller-supplied bytes. This does not convert,
    // attach, select, move, publish or certify the target Pokémon.
    public static Attributes Prepare(CollectionData graph,Guid parentId,EntityFormat resultFormat,byte[] result,
        Attributes observations,UniversalContext from,UniversalContext to,UniversalTrainer trainer,
        UniversalField[] fields,string engine,string policy=Policy,Original[]? saves=null)
    {
        graph.Validate(saves??[]);
        var parent=graph.Representations.Single(r=>r.Id==parentId);
        var original=graph.Representations.Single(r=>r.PokemonId==parent.PokemonId && r.Kind=="Original");
        Require(result.Length>0,"missing destination bytes.");
        Require(original.Format.Generation is not (1 or 2) || trainer.Sid==null,
            "Generation I and II have no original secret trainer ID.");
        Require(to.Format==resultFormat.Id && to.Generation==resultFormat.Generation &&
            from.Format==parent.Format.Id && from.Generation==parent.Format.Generation,"context does not match its representation.");
        var seed=Seed(parent.PokemonId,original.Sha256,parent.Sha256,to,policy);
        var record=new UniversalRecord(1,policy,engine,parent.PokemonId,original.Id,parent.Id,original.Sha256,
            parent.Sha256,Digest.Hash(result),from,to,trainer,seed,fields,"");
        record=record with {Integrity=Seal(record)};
        Check(record);
        var additional=EditExtensions(parent.Attributes)??[];
        foreach(var pair in observations.Additional??[]){
            Require(pair.Key!=Key,"the new representation already has preservation metadata.");
            Require(!additional.TryGetValue(pair.Key,out var old) || JsonElement.DeepEquals(old,pair.Value),
                "an unknown extension field conflicts with its preserved source value.");
            additional[pair.Key]=pair.Value.Clone();
        }
        additional.Add(Key,JsonSerializer.SerializeToElement(record));
        return observations with {Additional=additional};
    }

    internal static void Validate(CollectionData graph,PokemonRepresentation representation)
    {
        if(Read(representation) is not {} record)return;
        Require(representation.Kind=="Converted" && record.Pokemon==representation.PokemonId &&
            record.Parent==representation.ParentId && record.ResultHash==representation.Sha256,
            "the record is detached from its conversion.");
        var original=graph.Representations.SingleOrDefault(r=>r.Id==record.Original);
        var parent=graph.Representations.SingleOrDefault(r=>r.Id==record.Parent);
        Require(original is {Kind:"Original"} && parent!=null && original.PokemonId==record.Pokemon &&
            parent.PokemonId==record.Pokemon && original.Sha256==record.OriginalHash && parent.Sha256==record.ParentHash,
            "the source identity or hashes do not match.");
        Require(record.From.Format==parent!.Format.Id && record.From.Generation==parent.Format.Generation &&
            record.To.Format==representation.Format.Id && record.To.Generation==representation.Format.Generation,
            "the recorded game contexts do not match.");
        Require(original!.Format.Generation is not (1 or 2) || record.Trainer.Sid==null,
            "Generation I and II have no original secret trainer ID.");
        foreach(var item in UniversalItems.Read(record.To)){
            var acquired=graph.Representations.SingleOrDefault(r=>r.Id==item.AcquiredRepresentation);
            Require(acquired!=null && acquired.PokemonId==representation.PokemonId && acquired.Format.Generation==item.HistoricalGeneration,
                "item custody belongs to a different Pokémon or format.");
            var cursor=parent;
            while(cursor!=null && cursor.Id!=item.AcquiredRepresentation)
                cursor=cursor.ParentId is Guid id?graph.Representations.SingleOrDefault(r=>r.Id==id):null;
            Require(cursor!=null,"item custody is outside this ancestry.");
            Require(item.Token==Digest.Hash(System.Text.Encoding.UTF8.GetBytes($"item/1/{representation.PokemonId}/{acquired!.Id}/{acquired.Sha256}/{item.HistoricalGeneration}/{item.HistoricalValue}")),"item custody token does not match its acquisition evidence.");
            Require(item.State!="Attached" || item.AttachedGeneration==record.To.Generation,"attached item has the wrong destination context.");
        }
        foreach(var rep in new[]{original,parent,representation})
            Require(graph.Binaries.TryGetValue(rep.Sha256,out var binary) && Digest.Hash(binary)==rep.Sha256,
                "required source or destination bytes are missing or damaged.");
    }

    // The caller supplies decoded current values. This only reconciles observations;
    // a future format adapter must encode and verify any accepted choices.
    public static UniversalRestoration Reconcile(CollectionData graph,Guid conversionId,Guid currentId,
        IReadOnlyDictionary<string,UniversalValue> current,Original[]? saves=null)
    {
        graph.Validate(saves??[]);
        var conversion=graph.Representations.Single(r=>r.Id==conversionId);
        var record=Read(conversion)??throw new InvalidDataException("There is no preservation record. Exact restoration cannot be promised.");
        if(record.Policy!=Policy || record.From.AdapterVersion!=1 || record.To.AdapterVersion!=1)
            throw new NotSupportedException("This conversion uses a different policy or adapter version. Its original bytes are preserved, but restoration needs a compatible policy.");
        var cursor=graph.Representations.Single(r=>r.Id==currentId);
        while(cursor.Id!=conversion.Id){
            Require(cursor.PokemonId==conversion.PokemonId && cursor.ParentId.HasValue,"the current Pokémon is outside this conversion lineage.");
            cursor=graph.Representations.Single(r=>r.Id==cursor.ParentId);
        }
        var unchanged=new Dictionary<string,UniversalValue>(StringComparer.Ordinal);
        var conflicts=new List<UniversalConflict>();
        foreach(var field in record.Fields){
            var value=current.GetValueOrDefault(field.Key)??UniversalValue.Missing();
            Value(value);
            bool equal=JsonElement.DeepEquals(JsonSerializer.SerializeToElement(value),JsonSerializer.SerializeToElement(field.After));
            if(equal)unchanged.Add(field.Key,field.Before);
            else conflicts.Add(new(field.Key,field.Before,field.After,value,
                "This value changed after conversion. Dexarium has kept the earlier value and your current value. "+
                "Choose which value to use before restoring it. Cancelling leaves the Pokémon and saves unchanged."));
        }
        return new(unchanged,conflicts.ToArray());
    }
}
