namespace Dexarium.Domain;

public sealed partial record CollectionData
{
    static void Require(bool ok)
    {
        if (!ok) throw new InvalidDataException("Collection integrity check failed.");
    }

    static Dictionary<Guid,T> Index<T>(IEnumerable<T> items, Func<T,Guid> id)
    {
        Dictionary<Guid,T> result = [];
        foreach (var item in items)
            Require(item != null && id(item) != Guid.Empty && result.TryAdd(id(item),item));
        return result;
    }

    public void Validate(Original[] saves)
    {
        static bool Hash(string value) => value is { Length:64 } && value.All(char.IsAsciiHexDigitUpper);
        var sources = Index(saves,s => s.Info.Id);
        var deleted=Index(DeletedSaves??[],s=>s.Id);
        foreach(var s in deleted.Values)Require(!sources.ContainsKey(s.Id) && !string.IsNullOrWhiteSpace(s.Game));
        var released=new HashSet<SourceSlot>();
        foreach(var slot in ReleasedSlots??[])
            Require(slot.Source.Box>=0 && slot.Source.Slot>0 && sources.ContainsKey(slot.Source.SaveId)
                && released.Add(slot.Source) && Hash(slot.Hash));
        var members = Index(Pokemon,p => p.Id);
        var reps = Index(Representations,r => r.Id);
        var locations = Index(Locations,l => l.Id);
        Index(History,h => h.Id);
        Index(Boxes,b => b.Id);
        var retired = Boxes.Where(b=>b.Retired).SelectMany(b=>b.Slots).Select(s=>s.Id).ToHashSet();
        var slots = Index(Boxes.SelectMany(b => b.Slots),s => s.Id);
        foreach (var b in Boxes)
            Require(!string.IsNullOrWhiteSpace(b.Name) && b.Slots.Length>0 &&
                b.Slots.Select(s => s.Position).SequenceEqual(Enumerable.Range(1,b.Slots.Length)));
        Require(Created != default);
        foreach (var m in Migrations) Require(m.At != default && m.From == 1 && m.To == 2 && Hash(m.SourceHash));
        foreach (var b in Backups) Require(b.At != default && Hash(b.Sha256));
        foreach (var (hash,data) in Binaries) Require(data.Length>0 && Digest.Hash(data)==hash);
        var binaryRefs = new HashSet<string>();
        var originals = new HashSet<Guid>();
        var ordered = new HashSet<Guid>();
        foreach (var r in Representations)
        {
            Require(members.ContainsKey(r.PokemonId) && !string.IsNullOrWhiteSpace(r.Format.Id)
                && r.Format.Generation is null or > 0 && r.Attributes != null && Binaries.ContainsKey(r.Sha256));
            binaryRefs.Add(r.Sha256);
            if (r.Source is {} source)
                Require((sources.ContainsKey(source.SaveId) || deleted.ContainsKey(source.SaveId)) && source.Box>=0 && source.Slot>0
                    && (r.Kind!="Original" || !released.Contains(source)));
            if (r.Kind=="Original") Require(r.ParentId == null && originals.Add(r.PokemonId));
            else if (r.Kind=="Associated")
                Require(r.ParentId is Guid match && ordered.Contains(match) && reps[match].PokemonId==r.PokemonId
                    && reps[match].Sha256==r.Sha256 && reps[match].Format.Id==r.Format.Id);
            else Require(r.Kind is "Converted" or "Edited" && r.ParentId is Guid parent &&
                ordered.Contains(parent) && reps[parent].PokemonId==r.PokemonId && reps[parent].Source==r.Source);
            ordered.Add(r.Id);
        }
        foreach(var representation in Representations)
            UniversalPreservation.Validate(this,representation);
        Require(binaryRefs.Count == Binaries.Count);
        var occupied = new HashSet<Guid>();
        var latest = new Dictionary<Guid,PokemonLocation>();
        foreach (var l in Locations)
        {
            Require(members.ContainsKey(l.PokemonId) && l.Since != default && !(l.Until < l.Since));
            Require(l.Kind switch
            {
                "Bank" => l.SaveId == null && l.SlotId is Guid slot && slots.ContainsKey(slot)
                    && (l.Until != null || (!retired.Contains(slot) && occupied.Add(slot))),
                "OriginalSave" or "WorkingSave" => l.SlotId == null && l.SaveId is Guid save && (sources.ContainsKey(save) || l.Until!=null && deleted.ContainsKey(save)),
                "Archive" or "Exported" => l.SaveId == null && l.SlotId == null,
                _ => false
            });
            if (latest.TryGetValue(l.PokemonId,out var prior)) Require(prior.Until == l.Since);
            latest[l.PokemonId]=l;
        }
        foreach (var p in Pokemon)
            Require(p.Created != default && originals.Contains(p.Id) && reps.TryGetValue(p.Preferred,out var r)
                && r.PokemonId == p.Id && latest.TryGetValue(p.Id,out var now) && now.Until == null
                && p.Status == (now.Kind=="Bank" ? "Stored" : "Archived"));
        var documented = new HashSet<Guid>();
        var deliveries = new HashSet<Guid>();
        var workingHeads=new Dictionary<Guid,Guid>();
        foreach (var h in History)
        {
            Require(h.At != default && !string.IsNullOrWhiteSpace(h.Action)
                && reps.TryGetValue(h.RepresentationId,out var r) && r.PokemonId==h.PokemonId);
            foreach (var reference in new[]{h.From,h.To})
                if (reference is Guid id) Require(locations.TryGetValue(id,out var l) && l.PokemonId==h.PokemonId);
            if(h.Action=="Extraction" && h.From is Guid origin)
                workingHeads[origin]=h.RepresentationId;
            if(IsWorkingEdit(h))
            {
                Require(h.From==h.To && h.To.HasValue && workingHeads.ContainsKey(h.To.Value));
                var anchor=h.To!.Value;
                var prior=reps[workingHeads[anchor]];
                var next=reps[h.RepresentationId];
                Require(locations[anchor].Kind is "OriginalSave" or "WorkingSave" &&
                    prior.PokemonId==next.PokemonId && prior.Format==next.Format &&
                    (h.Action==WorkingEdit ? next.Kind=="Edited" && next.ParentId==prior.Id :
                     prior.Kind=="Edited" && prior.ParentId==next.Id));
                workingHeads[anchor]=next.Id;
            }
            Require((h.Action=="Trade")==h.TradeId.HasValue);
            if(h.Action is "TransferToSave" or "ReturnToOrigin" or "Trade")
            {
                Require(h.Destination is {Slot:>0,Box:>=0} dest && h.To is Guid to && locations[to].Kind=="WorkingSave"
                    && deliveries.Add(to) && locations[to].Since==h.At && locations[to].SaveId==dest.SaveId
                    && h.From is Guid from && (h.Action=="Trade"?locations[from].Kind is "Archive" or "WorkingSave":locations[from].Kind=="Bank") && locations[from].Until==h.At
                    && reps[h.RepresentationId].Kind=="Converted");
                workingHeads[h.To!.Value]=h.RepresentationId;
            }
            else Require(h.Destination==null);
            documented.Add(h.RepresentationId);
        }
        foreach(var id in deliveries)
            if(locations[id].Until==null)Require(members[locations[id].PokemonId].Preferred==workingHeads[id]);
        Require(documented.Count==reps.Count);
    }
}
