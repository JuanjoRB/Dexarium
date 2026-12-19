using System.Text.Json.Serialization;

namespace Dexarium.Domain;

public record DeletedSave(Guid Id,string Game);
public record ReleasedSlot(SourceSlot Source,string Hash);

public sealed partial record CollectionData
{
    // Only retained while surviving history needs the former save's identity.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public DeletedSave[]? DeletedSaves {get;init;}
    // Replaying a working save still requires its original removal coordinates.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public ReleasedSlot[]? ReleasedSlots {get;init;}
}

public sealed record PermanentDeletion(Guid? SaveId,Guid[] Members,DateTimeOffset At)
{
    // Reuse the same IDs when the archive writer verifies this change against disk.
    readonly Dictionary<Guid,(Guid Location,Guid Event)> evacuations=[];

    public Collection Apply(Collection current)
    {
        var next=current with {Deletion=this};
        var graph=current.Data?.ForAppend();
        if(SaveId is Guid save)
        {
            if(Members.Length!=0)throw new InvalidOperationException("Choose one operation.");
            var original=current.AllSaves.Single(s=>s.Info.Id==save);
            next=next with
            {
                Saves=current.Saves.Where(s=>s.Info.Id!=save).ToArray(),
                Retained=current.Retained.Where(s=>s.Info.Id!=save).ToArray(),
                SourceCatalog=null
            };
            if(graph==null)return next;
            graph=DeleteSave(graph,original.Info);
        }
        else
        {
            if(graph==null || Members.Length==0 || Members.Distinct().Count()!=Members.Length)
                throw new InvalidOperationException("Choose distinct Pokémon to release.");
            graph=Release(graph,current);
        }
        var used=graph.Representations.Select(r=>r.Sha256).ToHashSet();
        foreach(var hash in graph.Binaries.Keys.Where(k=>!used.Contains(k)).ToArray())graph.Binaries.Remove(hash);
        var referenced=graph.Representations.Select(r=>r.Source?.SaveId)
            .Concat(graph.Locations.Select(l=>l.SaveId)).ToHashSet();
        var deleted=graph.DeletedSaves?.Where(s=>referenced.Contains(s.Id)).ToArray();
        return next with {Data=graph with {DeletedSaves=deleted is {Length:>0}?deleted:null}};
    }

    CollectionData DeleteSave(CollectionData g,Metadata info)
    {
        var id=info.Id;
        // Only unused automatic captures belong exclusively to the deleted save.
        var independent=g.History.Where(h=>h.Action!="Extraction").Select(h=>h.PokemonId).ToHashSet();
        var unused=g.Representations.Where(r=>r.Source?.SaveId==id && r.Kind=="Original" &&
            !independent.Contains(r.PokemonId)).Select(r=>r.PokemonId).ToHashSet();
        unused.ExceptWith(g.Pokemon.Where(p=>p.Favorite || p.Tags?.Length>0 || p.Status=="Stored").Select(p=>p.Id));
        Forget(g,unused);
        foreach(var old in g.Locations.Where(l=>l.SaveId==id && l.Until==null).ToArray())
        {
            // A transferred Pokémon survives in Bank Restore even when its destination disappears.
            if(!evacuations.TryGetValue(old.PokemonId,out var ids))
                evacuations[old.PokemonId]=ids=(Guid.NewGuid(),Guid.NewGuid());
            var member=g.Pokemon.Single(p=>p.Id==old.PokemonId);
            var when=At<old.Since?old.Since:At;
            g.Locations[g.Locations.IndexOf(old)]=old with {Until=when};
            g.Locations.Add(new(ids.Location,member.Id,"Archive",when));
            g.History.Add(new(ids.Event,member.Id,member.Preferred,"Removal",when,old.Id,ids.Location));
        }
        var slots=g.ReleasedSlots?.Where(r=>r.Source.SaveId!=id).ToArray();
        return g with {DeletedSaves=[..g.DeletedSaves??[],new(id,info.Display())],
            ReleasedSlots=slots is {Length:>0}?slots:null};
    }

    CollectionData Release(CollectionData g,Collection current)
    {
        var slots=new List<ReleasedSlot>(g.ReleasedSlots??[]);
        var purge=Members.ToHashSet();
        foreach(var id in Members)
        {
            var location=g.Current(id);
            if(location.Kind!="Bank" && !(location.Kind=="Archive" && g.History.Any(h=>h.To==location.Id && h.Action=="Removal")))
                throw new InvalidOperationException("Release only stored or removed Bank Pokémon.");
            var rep=g.Representations.Single(r=>r.PokemonId==id && r.Kind=="Original");
            if(rep.Source is not {} source || !current.AllSaves.Any(s=>s.Info.Id==source.SaveId))continue;
            if(g.History.Any(h=>h.PokemonId==id && h.Action=="MoveFromSave"))
            {
                slots.Add(new(source,rep.Sha256));
                continue;
            }
            // A copied occupant still lives in its save. Keep just its original extraction.
            var capture=g.History.Single(h=>h.RepresentationId==rep.Id && h.Action=="Extraction");
            var versions=g.History.Where(h=>h.PokemonId==id && IsWorkingEditForSource(h))
                .Select(h=>h.RepresentationId).ToHashSet();
            bool IsWorkingEditForSource(PokemonHistory h)=>CollectionData.IsWorkingEdit(h) && h.To==capture.From;
            g.History.RemoveAll(h=>h.PokemonId==id && h.Id!=capture.Id && !IsWorkingEditForSource(h));
            g.Locations.RemoveAll(l=>l.PokemonId==id && l.Id!=capture.From && l.Id!=capture.To);
            int index=g.Locations.FindIndex(l=>l.Id==capture.To);
            g.Locations[index]=g.Locations[index] with {Until=null};
            g.Representations.RemoveAll(r=>r.PokemonId==id && r.Id!=rep.Id && !versions.Contains(r.Id));
            index=g.Pokemon.FindIndex(p=>p.Id==id);
            g.Pokemon[index]=new(id,g.Pokemon[index].Created,rep.Id);
            purge.Remove(id);
        }
        Forget(g,purge);
        return g with {ReleasedSlots=slots.Count==0?null:slots.ToArray()};
    }

    static void Forget(CollectionData g,HashSet<Guid> ids)
    {
        g.Pokemon.RemoveAll(p=>ids.Contains(p.Id));
        g.Representations.RemoveAll(r=>ids.Contains(r.PokemonId));
        g.History.RemoveAll(h=>ids.Contains(h.PokemonId));
        g.Locations.RemoveAll(l=>ids.Contains(l.PokemonId));
    }
}
