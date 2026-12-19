using Dexarium.Domain;

namespace Dexarium.Application;

public record Candidate(string Filename, EntityFormat Format, Attributes Attributes, byte[] Bytes,
    Guid? Capture=null, SourceSlot? Source=null)
{
    public string Hash => Digest.Hash(Bytes);
}

public record Deposit(Candidate Item, Guid? AssociateWith=null);

public sealed partial class Library
{
    public CollectionData Bank => Current?.Data ?? throw new InvalidOperationException("Open a version 2 archive to use Bank.");
    public IEntityCodec Codec => codec ?? throw new InvalidOperationException("No standalone codec configured.");

    void Change(Action<CollectionData> mutate)
    {
        var copy=Bank.ForAppend();
        mutate(copy);
        Publish(Current! with { Data=copy });
    }

    public Guid CreateBox(string name, int capacity=30)
    {
        if (capacity is <1 or >1000) throw new ArgumentException("Choose between 1 and 1000 slots.");
        Guid id=default;
        Change(g=>id=g.AddBox(name.Trim(),capacity).Id);
        return id;
    }

    public void ConfigureBox(Guid id,string? name,Guid? relocate=null)
    {
        Change(g=>{
            var box=g.Boxes.Single(x=>x.Id==id && !x.Retired);
            if (name!=null)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(name);
                g.Boxes[g.Boxes.IndexOf(box)]=box with { Name=name.Trim() };
                return;
            }
            var slots=box.Slots.Select(s=>s.Id).ToHashSet();
            if(relocate is Guid destination)
            {
                if(destination==id)throw new InvalidOperationException("Choose another box.");
                var members=g.Locations.Where(l=>l.Until==null && l.SlotId is Guid s && slots.Contains(s))
                    .Select(l=>l.PokemonId).ToArray();
                Assign(g,members,destination,null);
            }
            var references=g.Locations.Where(l=>l.SlotId is Guid slot && slots.Contains(slot)).ToArray();
            if (references.Any(l=>l.Until==null))
                throw new InvalidOperationException("Move every occupant to another box before deleting this box.");
            if (references.Length==0) g.Boxes.Remove(box);
            else g.Boxes[g.Boxes.IndexOf(box)]=box with { Retired=true };
        });
    }

    static void Assign(CollectionData g,Guid[] ids,Guid boxId,Guid? start)
    {
        if (ids.Distinct().Count()!=ids.Length) throw new InvalidOperationException("Repeated selection.");
        var box=g.Boxes.Single(b=>b.Id==boxId && !b.Retired);
        var used=g.Locations.Where(l=>l.Until==null).Select(l=>l.SlotId).ToHashSet();
        var free=box.Slots.SkipWhile(s=>start!=null && s.Id!=start).Where(s=>!used.Contains(s.Id)).ToArray();
        if (free.Length<ids.Length || (start!=null && used.Contains(start)))
            throw new InvalidOperationException("Not enough free slots at this destination. Nothing moved.");
        for(int i=0;i<ids.Length;i++) g.Place(ids[i],free[i].Id);
    }

    public void Move(Guid[] ids,Guid box,Guid? first=null)
    {
        if(ids.Length==0)throw new InvalidOperationException("Select Pokémon to move.");
        Change(g=>{
            if(ids.Any(id=>g.Current(id).Kind!="Bank"))throw new InvalidOperationException("Select Bank occupants.");
            Assign(g,ids,box,first);
        });
    }

    public void Remove(Guid[] ids)=>Change(g=>{
        foreach(var id in ids)g.Place(id,null);
    });

    public void Restore(Guid[] ids,Guid box)=>Change(g=>{
        if(ids.Any(id=>g.Current(id).Kind!="Archive" || !g.History.Any(h=>h.PokemonId==id && h.Action=="Removal")))
            throw new InvalidOperationException("Choose a removed Pokémon.");
        Assign(g,ids,box,null);
    });

    public void Swap(Guid member,Guid occupant,Guid destination)=>Change(g=>{
        var first=g.Current(member).SlotId;
        if(first==null || member==occupant || g.Current(occupant).SlotId!=destination)
            throw new InvalidOperationException("Destination changed. Review the swap again.");
        var now=DateTimeOffset.UtcNow;
        foreach(var (id,slot) in new[]{(member,destination),(occupant,first.Value)})
        {
            var old=g.Current(id);
            var next=new PokemonLocation(Guid.NewGuid(),id,"Bank",now,slot);
            g.Locations[g.Locations.IndexOf(old)]=old with {Until=now};
            g.Locations.Add(next);
            g.History.Add(new(Guid.NewGuid(),id,g.Pokemon.Single(p=>p.Id==id).Preferred,"Swap",now,old.Id,next.Id));
        }
    });

    public void Annotate(Guid[] ids,bool? favorite=null,string[]? tags=null)
    {
        if(ids.Length==0)throw new InvalidOperationException("Select Pokémon first.");
        Change(g=>{
            foreach(var id in ids.Distinct())
            {
                var p=g.Pokemon.Single(p=>p.Id==id);
                g.Pokemon[g.Pokemon.IndexOf(p)]=p with
                {
                    Favorite=favorite??p.Favorite,
                    Tags=tags?.Select(t=>t.Trim()).Where(t=>t.Length>0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()??p.Tags
                };
            }
        });
    }

    public Candidate Standalone(string path)
    {
        using var input=File.OpenRead(path);
        var ext=Path.GetExtension(path).TrimStart('.').ToLowerInvariant();
        if(ext is "pk7" or "ek7" && input.Length is 232 or 260 && Codec is ISeventhCodec seventh)
        {
            var data=new byte[input.Length];
            input.ReadExactly(data);
            return new(Path.GetFileName(path),new(ext,7),seventh.InspectSeventh(ext,data),data);
        }
        if(ext is "pk6" or "ek6" && input.Length is 232 or 260 && Codec is ISixthCodec sixth)
        {
            var data=new byte[input.Length];
            input.ReadExactly(data);
            return new(Path.GetFileName(path),new(ext,6),sixth.InspectSixth(ext,data),data);
        }
        if(ext is "pk5" or "ek5" && input.Length is 136 or 220 && Codec is IUnovaCodec unova)
        {
            var data=new byte[input.Length];
            input.ReadExactly(data);
            return new(Path.GetFileName(path),new(ext,5),unova.InspectFifth(ext,data),data);
        }
        if(ext is "pk4" or "ek4" && input.Length is 136 or 236 && Codec is IDsCodec ds)
        {
            var data=new byte[input.Length];
            input.ReadExactly(data);
            return new(Path.GetFileName(path),new(ext,4),ds.InspectFourth(ext,data),data);
        }
        if(ext is "pk3" or "ek3" && input.Length is 80 or 100 && Codec is IAdvanceCodec gba)
        {
            var data=new byte[input.Length];
            input.ReadExactly(data);
            return new(Path.GetFileName(path),new(ext,3),gba.InspectThird(ext,data),data);
        }
        if(!Path.GetExtension(path).Equals(".pk1",StringComparison.OrdinalIgnoreCase) || input.Length!=69)
            throw new InvalidDataException("Select an international .pk1 or a valid .pk3, .ek3, .pk4, .ek4, .pk5, .ek5, .pk6, .ek6, .pk7 or .ek7 file.");
        var bytes=new byte[69];
        input.ReadExactly(bytes);
        return new(Path.GetFileName(path),new("pk1-int",1),Codec.InspectPk1(bytes),bytes);
    }

    public Candidate[] FromSave(Guid save)
    {
        var source=Current!.Saves.Single(s=>s.Info.Id==save);
        adapter.CheckTitle(Analyze(source),source.Info.Game);
        return Bank.Representations.Where(r=>r.Kind=="Original" && r.Source?.SaveId==save)
            .Select(r=>new Candidate(source.Info.Filename,r.Format,r.Attributes,Bank.Binaries[r.Sha256].ToArray(),
                r.PokemonId,r.Source)).ToArray();
    }

    public Candidate[] WorkingSource(Guid save)=>WorkingSource(save,false);
    Candidate[] WorkingSource(Guid save,bool includeCopies)
    {
        var moved=Bank.History.Where(h=>h.Action=="MoveFromSave").Select(h=>h.PokemonId).ToHashSet();
        var edits=WorkingEdits(Bank,save);
        var items=FromSave(save).Where(c=>!moved.Contains(c.Capture!.Value)).Select(c=>
            edits.TryGetValue(c.Source!,out var rep)?c with {Attributes=rep.Attributes,Bytes=Bank.Binaries[rep.Sha256].ToArray()}:c).ToList();
        var filename=Current!.Saves.Single(s=>s.Info.Id==save).Info.Filename;
        foreach(var h in ActiveArrivals(Bank,save))
        {
            var version=Bank.WorkingVersion(h.To!.Value,h.RepresentationId);
            var r=Bank.Representations.Single(r=>r.Id==version);
            items.Add(new(filename,r.Format,r.Attributes,Bank.Binaries[r.Sha256].ToArray(),r.PokemonId,h.Destination));
        }
        return items.GroupBy(c=>c.Source!.Box).OrderBy(g=>g.Key)
            .SelectMany(g=>g.Select((item,i)=>item with {Source=new SourceSlot(save,g.Key,g.Key>0 && item.Format.Generation is 3 or 4 or 5 or 6 or 7?item.Source!.Slot:i+1)}))
            .Where(c=>includeCopies || Bank.Current(c.Capture!.Value).SaveId is not Guid other || other==save).ToArray();
    }

    static Dictionary<SourceSlot,string> RemovedSlots(CollectionData graph,Guid saveId)
    {
        var moved=graph.History.Where(h=>h.Action=="MoveFromSave").Select(h=>h.RepresentationId).ToHashSet();
        var slots=graph.Representations.Where(r=>r.Source?.SaveId==saveId && moved.Contains(r.Id))
            .ToDictionary(r=>r.Source!,r=>r.Sha256);
        foreach(var released in graph.ReleasedSlots??[])
            if(released.Source.SaveId==saveId)slots.Add(released.Source,released.Hash);
        return slots;
    }

    public Guid[] MoveFromSave(Guid[] ids,Guid box)
    {
        if(ids.Length==0 || ids.Distinct().Count()!=ids.Length || adapter is not IWorkingSave writer)
            throw new InvalidOperationException("Choose distinct Pokémon from one supported save.");
        var g=Bank.ForAppend();
        var selected=ids.Select(id=>g.Representations.Single(r=>r.PokemonId==id && r.Kind=="Original")).ToArray();
        var saveId=selected.Select(r=>g.Current(r.PokemonId).SaveId??r.Source?.SaveId).Distinct().Single()
            ??throw new InvalidOperationException("Choose a save source.");
        var save=Current!.Saves.Single(s=>s.Info.Id==saveId);
        var removed=RemovedSlots(g,saveId);
        var expected=Rebuild(writer,g,save);
        if(!(save.WorkingBytes??save.Bytes).AsSpan().SequenceEqual(expected))
            throw new InvalidDataException("Unrecognized working revision. Move cancelled.");
        var incoming=ids.Where(id=>g.Current(id).Kind=="WorkingSave").ToHashSet();
        var edits=WorkingEdits(g,saveId);
        foreach(var original in selected.Where(r=>!incoming.Contains(r.PokemonId)))
        {
            if(!edits.TryGetValue(original.Source!,out var edited))continue;
            int index=g.Pokemon.FindIndex(p=>p.Id==original.PokemonId);
            var member=g.Pokemon[index];
            if(g.Current(member.Id).Kind=="Bank" || member.Preferred!=original.Id)
                throw new InvalidOperationException("A separate Bank copy exists. Undo the working edit or release the Bank copy before moving this slot.");
            g.Pokemon[index]=member with {Preferred=edited.Id};
        }
        Assign(g,ids.Where(id=>g.Current(id).Kind is "Archive" or "WorkingSave").ToArray(),box,null);
        foreach(var rep in selected)
        {
            var loc=g.Current(rep.PokemonId);
            if(incoming.Contains(rep.PokemonId))continue;
            if(loc.Kind!="Bank" || !removed.TryAdd(rep.Source!,rep.Sha256))
                throw new InvalidOperationException("Already moved from this save.");
            g.History.Add(new(Guid.NewGuid(),rep.PokemonId,rep.Id,"MoveFromSave",DateTimeOffset.UtcNow,
                g.Locations.Single(l=>l.PokemonId==rep.PokemonId && l.Kind=="OriginalSave").Id,loc.Id));
        }
        var working=Rebuild(writer,g,save);
        if(!adapter.Read(working).Pokemon.Any(p=>p.Box==0))
            throw new InvalidOperationException("Leave at least one Pokémon in the party.");
        Publish(Current with {Data=g,Saves=Current.Saves.Select(s=>s==save?s with {WorkingBytes=working}:s).ToArray()});
        return ids;
    }

    public PokemonRepresentation[] Matches(Candidate candidate)
    {
        var hash=candidate.Hash;
        return Bank.Representations.Where(r=>r.Sha256==hash && r.PokemonId!=candidate.Capture
            && Bank.Current(r.PokemonId).Kind!="WorkingSave").ToArray();
    }

    public Guid[] DepositBatch(Deposit[] requests,Guid box)
    {
        if(requests.Length==0)throw new InvalidOperationException("Select at least one Pokémon.");
        var result=new List<Guid>();
        Change(g=>{
            var place=new List<Guid>();
            foreach(var request in requests)
            {
                var item=request.Item;
                if(item.Capture is Guid captured)
                {
                    var original=g.Representations.Single(r=>r.PokemonId==captured && r.Kind=="Original");
                    if(original.Source!=item.Source || original.Sha256!=item.Hash || original.Format!=item.Format ||
                        g.Current(captured).Kind!="Archive")
                        throw new InvalidOperationException("Source changed or already stored.");
                    item=item with { Attributes=original.Attributes };
                }
                else
                {
                    if(item.Format.Id is "pk7" or "ek7" && item.Source==null && Codec is ISeventhCodec seventh)
                        item=item with {Attributes=seventh.InspectSeventh(item.Format.Id,item.Bytes),Format=new(item.Format.Id,7)};
                    else if(item.Format.Id is "pk6" or "ek6" && item.Source==null && Codec is ISixthCodec sixth)
                        item=item with {Attributes=sixth.InspectSixth(item.Format.Id,item.Bytes),Format=new(item.Format.Id,6)};
                    else if(item.Format.Id is "pk5" or "ek5" && item.Source==null && Codec is IUnovaCodec unova)
                        item=item with {Attributes=unova.InspectFifth(item.Format.Id,item.Bytes),Format=new(item.Format.Id,5)};
                    else if(item.Format.Id is "pk4" or "ek4" && item.Source==null && Codec is IDsCodec ds)
                        item=item with {Attributes=ds.InspectFourth(item.Format.Id,item.Bytes),Format=new(item.Format.Id,4)};
                    else if(item.Format.Id is "pk3" or "ek3" && item.Source==null && Codec is IAdvanceCodec gba)
                        item=item with {Attributes=gba.InspectThird(item.Format.Id,item.Bytes),Format=new(item.Format.Id,3)};
                    else
                    {
                    if(item.Format.Id!="pk1-int" || item.Source!=null) throw new InvalidDataException("Unsupported standalone format.");
                    item=item with { Attributes=Codec.InspectPk1(item.Bytes),Format=new("pk1-int",1) };
                    }
                }
                Guid id;
                if(request.AssociateWith is Guid match)
                {
                    var parent=g.Representations.Single(r=>r.Id==match);
                    if(parent.PokemonId==item.Capture || parent.Sha256!=item.Hash || parent.Format.Id!=item.Format.Id)
                        throw new InvalidDataException("Association requires a different identity with matching bytes and format.");
                    id=parent.PokemonId;
                    var linked=new PokemonRepresentation(Guid.NewGuid(),id,"Associated",parent.Id,item.Format,item.Attributes,item.Hash,item.Source);
                    g.Representations.Add(linked);
                    var location=g.Current(id);
                    g.History.Add(new(Guid.NewGuid(),id,linked.Id,"Association",DateTimeOffset.UtcNow,location.Id,location.Id));
                }
                else id=item.Capture??g.Acquire(item.Format,item.Bytes,item.Attributes).Id;
                if(g.Current(id).Kind=="WorkingSave")throw new InvalidOperationException("Move from the working save first.");
                if(g.Current(id).Kind=="Archive")place.Add(id);
                result.Add(id);
            }
            Assign(g,place.ToArray(),box,null);
        });
        return result.ToArray();
    }

    public string ExportBatch(Guid[] representations,bool pk1,string directory,bool encryptedDs=false)
    {
        if(representations.Length==0 || representations.Distinct().Count()!=representations.Length)
            throw new InvalidOperationException("Select distinct representations.");
        if(!Directory.Exists(directory))throw new DirectoryNotFoundException("Choose an existing export folder.");
        var id=Guid.NewGuid().ToString("N");
        string stage=Path.Combine(directory,".dexarium-"+id);
        string output=Path.Combine(directory,"Dexarium-"+id);
        var selected=representations.Select(id=>Bank.Representations.Single(r=>r.Id==id)).ToArray();
        var created=new List<string>();
        Directory.CreateDirectory(stage);
        try
        {
            foreach(var r in selected)
            {
                var bytes=Bank.Binaries[r.Sha256];
                if(Digest.Hash(bytes)!=r.Sha256)throw new InvalidDataException("Stored entity SHA-256 mismatch.");
                if(r.Format.Id=="pk1-int") Codec.InspectPk1(bytes);
                if(encryptedDs && r.Format.Generation is not (4 or 5 or 6 or 7))throw new InvalidOperationException("Select only Generation IV–VII records for encrypted export.");
                if((pk1 || encryptedDs) && r.Format.Generation==7)bytes=((ISeventhCodec)Codec).ExportSeventh(r.Format.Id,bytes,encryptedDs);
                else if((pk1 || encryptedDs) && r.Format.Generation==6)bytes=((ISixthCodec)Codec).ExportSixth(r.Format.Id,bytes,encryptedDs);
                else if((pk1 || encryptedDs) && r.Format.Generation==5)bytes=((IUnovaCodec)Codec).ExportFifth(r.Format.Id,bytes,encryptedDs);
                else if((pk1 || encryptedDs) && r.Format.Generation==4)bytes=((IDsCodec)Codec).ExportFourth(r.Format.Id,bytes,encryptedDs);
                else if(pk1 && r.Format.Generation==3)bytes=((IAdvanceCodec)Codec).ExportThird(r.Format.Id,bytes);
                else if(pk1)bytes=Codec.FramePk1(r.Format.Id,bytes);
                var ext=encryptedDs?"ek"+r.Format.Generation:pk1?"pk"+r.Format.Generation:r.Format.Id switch {
                    "pk1-int"=>"pk1","pk3" or "ek3" or "pk4" or "ek4" or "pk5" or "ek5" or "pk6" or "ek6" or "pk7" or "ek7"=>r.Format.Id,_=>"bin"
                };
                var label=string.Concat(Codec.SpeciesNameFor(r.Attributes.Species).Where(char.IsAsciiLetterOrDigit).Take(36));
                var file=Path.Combine(stage,$"{label}-{r.Kind}-{r.Id:N}.{ext}");
                using(var stream=new FileStream(file,FileMode.CreateNew,FileAccess.Write))
                {
                    created.Add(file);
                    stream.Write(bytes);
                    stream.Flush(true);
                }
                if(Digest.Hash(File.ReadAllBytes(file))!=Digest.Hash(bytes))throw new IOException("Export verification failed.");
            }
            Directory.Move(stage,output);
            try
            {
                var g=Bank.ForAppend();
                foreach(var r in selected)
                {
                    var loc=g.Current(r.PokemonId);
                    g.History.Add(new(Guid.NewGuid(),r.PokemonId,r.Id,encryptedDs?"ExportEK"+r.Format.Generation:pk1?"ExportPK"+r.Format.Generation:"ExportOriginal",DateTimeOffset.UtcNow,loc.Id,loc.Id));
                }
                Publish(Current! with { Data=g,ExportOnly=true });
            }
            catch
            {
                Directory.Move(output,stage);
                throw;
            }
            return output;
        }
        finally
        {
            if(Directory.Exists(stage))
            {
                foreach(var file in created) File.Delete(file);
                Directory.Delete(stage,false);
            }
        }
    }
}
