using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dexarium.Domain;

public record Pokemon(Guid Id, DateTimeOffset Created, Guid Preferred, string Status = "Archived",
    string[]? Tags = null, bool Favorite = false);
public record Attributes(string? Species = null, string? Form = null, string? Trainer = null,
    string? TrainerId = null, string? Nickname = null, int? Level = null, string? Nature = null,
    string? Ability = null, string[]? Moves = null, Dictionary<string,int>? IVs = null,
    Dictionary<string,int>? EVs = null, bool? Shiny = null, string? Gender = null,
    string? HeldItem = null, string? Met = null)
{
    [JsonExtensionData] public Dictionary<string,JsonElement>? Additional { get; init; }
}
public record SourceSlot(Guid SaveId, int Box, int Slot);
public record EntityFormat(string Id, int? Generation = null, string? Game = null);
public record PokemonRepresentation(Guid Id, Guid PokemonId, string Kind, Guid? ParentId,
    EntityFormat Format, Attributes Attributes, string Sha256, SourceSlot? Source);
public record StorageSlot(Guid Id, int Position);
public record StorageBox(Guid Id, string Name, StorageSlot[] Slots)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]
    public bool Retired { get; init; }
}
public record PokemonLocation(Guid Id, Guid PokemonId, string Kind, DateTimeOffset Since,
    Guid? SlotId = null, Guid? SaveId = null, DateTimeOffset? Until = null);
public record PokemonHistory(Guid Id, Guid PokemonId, Guid RepresentationId, string Action,
    DateTimeOffset At, Guid? From, Guid? To)
{
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public Guid? TradeId {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public SourceSlot? Destination {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public string? Warning {get;init;}
}
public record BackupRecord(DateTimeOffset At, string Sha256);
public record MigrationRecord(DateTimeOffset At, int From, int To, string SourceHash);

public sealed partial record CollectionData
{
    public DateTimeOffset Created { get; init; } = DateTimeOffset.UtcNow;
    public List<Pokemon> Pokemon { get; init; } = [];
    public List<PokemonRepresentation> Representations { get; init; } = [];
    public List<StorageBox> Boxes { get; init; } = [];
    public List<PokemonLocation> Locations { get; init; } = [];
    public List<PokemonHistory> History { get; init; } = [];
    public List<MigrationRecord> Migrations { get; init; } = [];
    public List<BackupRecord> Backups { get; init; } = [];
    [JsonIgnore] public Dictionary<string,byte[]> Binaries { get; } = new(StringComparer.Ordinal);

    public CollectionData ForAppend()
    {
        var copy = new CollectionData
        {
            Created=Created, Pokemon=[..Pokemon], Representations=[..Representations], Locations=[..Locations],
            History=[..History], Boxes=[..Boxes], DeletedSaves=DeletedSaves, ReleasedSlots=ReleasedSlots, Migrations=[..Migrations], Backups=[..Backups]
        };
        foreach (var pair in Binaries) copy.Binaries.Add(pair.Key,pair.Value);
        return copy;
    }

    public Pokemon Acquire(EntityFormat format, ReadOnlySpan<byte> bytes, Attributes attributes,
        SourceSlot? source = null)
    {
        var now = DateTimeOffset.UtcNow;
        var identity = new Pokemon(Guid.NewGuid(), now, Guid.NewGuid());
        var rep = new PokemonRepresentation(identity.Preferred, identity.Id, "Original", null,
            format, attributes, Preserve(bytes), source);
        Pokemon.Add(identity);
        Representations.Add(rep);
        Guid? origin = null;
        if (source != null)
        {
            origin = Guid.NewGuid();
            Locations.Add(new(origin.Value, identity.Id, "OriginalSave", now, SaveId:source.SaveId, Until:now));
        }
        var current = new PokemonLocation(Guid.NewGuid(), identity.Id, "Archive", now);
        Locations.Add(current);
        History.Add(new(Guid.NewGuid(),identity.Id,rep.Id,source == null ? "Import" : "Extraction",now,origin,current.Id));
        return identity;
    }

    // Register bytes already supplied by the caller. No conversion or editing is performed.
    public PokemonRepresentation Attach(Guid pokemonId, Guid parentId, string kind, EntityFormat format,
        ReadOnlySpan<byte> bytes, Attributes attributes)
    {
        var parent = Representations.Single(r => r.Id == parentId && r.PokemonId == pokemonId);
        if (kind is not ("Converted" or "Edited")) throw new ArgumentException("Expected derived representation.");
        var place = Current(pokemonId);
        var rep = new PokemonRepresentation(Guid.NewGuid(), pokemonId, kind, parentId, format,
            attributes, Preserve(bytes), parent.Source);
        Representations.Add(rep);
        History.Add(new(Guid.NewGuid(),pokemonId,rep.Id,"RepresentationCreated",DateTimeOffset.UtcNow,place.Id,place.Id));
        return rep;
    }

    string Preserve(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty) throw new InvalidDataException("Missing original entity bytes.");
        var copy = bytes.ToArray();
        var hash = Digest.Hash(copy);
        Binaries.TryAdd(hash,copy);
        return hash;
    }

    public StorageBox AddBox(string name, int capacity)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);
        var box = new StorageBox(Guid.NewGuid(), name, Enumerable.Range(1,capacity)
            .Select(i => new StorageSlot(Guid.NewGuid(),i)).ToArray());
        Boxes.Add(box);
        return box;
    }

    public PokemonLocation Current(Guid pokemonId) =>
        Locations.Single(x => x.PokemonId == pokemonId && x.Until == null);

    public void Deliver(Guid id,SourceSlot destination,TransferPayload payload,string action,Guid? tradeId=null,Guid? parent=null)
    {
        var member=Pokemon.Single(p=>p.Id==id);
        var old=Current(id);
        if(action=="Trade" ? old.Kind is not ("Archive" or "WorkingSave") || tradeId==null || parent==null
            : old.Kind!="Bank" || tradeId!=null || parent!=null)throw new InvalidOperationException("Invalid departure.");
        var rep=Attach(id,parent??member.Preferred,"Converted",payload.Format,payload.Bytes,payload.Observations);
        var now=DateTimeOffset.UtcNow;
        var next=new PokemonLocation(Guid.NewGuid(),id,"WorkingSave",now,SaveId:destination.SaveId);
        Locations[Locations.IndexOf(old)]=old with {Until=now};
        Locations.Add(next);
        Pokemon[Pokemon.IndexOf(member)]=member with {Preferred=rep.Id,Status="Archived"};
        History.Add(new PokemonHistory(Guid.NewGuid(),id,rep.Id,action,now,old.Id,next.Id)
            {TradeId=tradeId,Destination=destination,Warning=payload.Warning});
    }

    public void Place(Guid pokemonId, Guid? slotId)
    {
        var member = Pokemon.Single(p => p.Id == pokemonId);
        var old = Current(pokemonId);
        if (slotId == old.SlotId || slotId != null &&
            (!Boxes.Any(b => !b.Retired && b.Slots.Any(s => s.Id == slotId)) || Locations.Any(x => x.Until == null && x.SlotId == slotId)))
            throw new InvalidOperationException("Slot missing, unchanged or occupied.");
        var now = DateTimeOffset.UtcNow;
        var next = new PokemonLocation(Guid.NewGuid(),pokemonId,slotId == null ? "Archive" : "Bank",now,slotId);
        Locations[Locations.IndexOf(old)] = old with { Until = now };
        Locations.Add(next);
        Pokemon[Pokemon.IndexOf(member)] = member with { Status = slotId == null ? "Archived" : "Stored" };
        History.Add(new(Guid.NewGuid(),pokemonId,member.Preferred,slotId == null ? "Removal" :
            old.Kind=="WorkingSave" ? "WithdrawFromSave" : old.SlotId == null ? "Storage" : "Movement",now,old.Id,next.Id));
    }
}
