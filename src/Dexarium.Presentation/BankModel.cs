using Dexarium.Application;
using Dexarium.Domain;
namespace Dexarium.Presentation;

public sealed record BankEntry(Pokemon Identity,PokemonRepresentation Rep,string Species,
    string Game,StorageBox Box,StorageSlot Slot)
{
    public Guid Id=>Identity.Id;
    public Attributes? Observations {get;init;}
    public Attributes A=>Observations??Rep.Attributes;
    public PokemonDetails Details=>new(Species,A);
    public string Heading=>Details.Heading;
    public string Summary=>Details.Summary;
    public string[] Moves=>Details.Moves;
    public string Origin=>string.Join(" · ",new[]{Game=="Unknown"?null:Game,
        Rep.Format.Generation is int gen?$"Gen {gen}":null}.Where(x=>!string.IsNullOrWhiteSpace(x)));
}

public sealed record PokemonDetails(string Species,Attributes A)
{
    public string Heading=>string.IsNullOrWhiteSpace(A.Nickname) || A.Nickname.Equals(Species,StringComparison.OrdinalIgnoreCase)
        ?Species:$"{A.Nickname} · {Species}";
    public string Summary=>string.Join(" · ",new[]{A.Level is int level?$"Lv. {level}":null,
        A.Gender=="Unknown"?null:A.Gender,A.Shiny switch {true=>"★ Shiny",false=>"Regular",_=>null}}
        .Where(x=>!string.IsNullOrWhiteSpace(x)));
    public string[] Moves=>A.Moves?.Where(m=>!string.IsNullOrWhiteSpace(m) && m!="0").ToArray()??[];
}

public sealed record BankFilter(string Text="",string? Game=null,string? Generation=null,string? Gender=null,
    string? Shiny=null,bool Favorites=false,string Order="Slots")
{
    public bool Active=>this!=new BankFilter();
    public IEnumerable<BankEntry> Apply(IEnumerable<BankEntry> entries)
    {
        var found=entries.Where(x=>
            (Game==null || Game==x.Game) && (Generation==null || Generation==(x.Rep.Format.Generation?.ToString()??"Unknown")) &&
            (Gender==null || Gender==(x.A.Gender??"Unknown")) && (!Favorites || x.Identity.Favorite) &&
            (Shiny==null || Shiny==(x.A.Shiny switch { true=>"Shiny",false=>"Regular",_=>"Unknown" })) &&
            $"{x.Species} {x.A.Species} {x.A.Nickname} {string.Join(" ",x.Identity.Tags??[])}".Contains(Text.Trim(),StringComparison.OrdinalIgnoreCase));
        return Order switch
        {
            "National №"=>found.OrderBy(x=>int.TryParse(x.A.Species,out var n)?n:int.MaxValue),
            "Level"=>found.OrderByDescending(x=>x.A.Level),
            "Newest"=>found.OrderByDescending(x=>x.Identity.Created),
            _=>found
        };
    }
}

public sealed class BankModel(Library library)
{
    readonly Dictionary<(string Hash,string Format),string?> spriteForms=[];
    CollectionData? spriteGraph;
    public bool Enabled=>library.Current?.Data!=null;
    public CollectionData Graph=>library.Bank;
    public StorageBox[] Boxes=>Graph.Boxes.Where(b=>!b.Retired).ToArray();
    public Guid? BoxId {get;set;}
    public StorageBox? Box=>Boxes.FirstOrDefault(b=>b.Id==BoxId)??Boxes.FirstOrDefault();
    public BankFilter Filter {get;set;}=new();
    public List<Guid> Selected {get;}=[];
    Guid? anchor;
    public void Reset(){BoxId=null;Filter=new();Clear();}
    public void Clear(){Selected.Clear();anchor=null;}
    public void Select(Guid id,Guid[] order,bool toggle=false,bool range=false)
    {
        var from=anchor is Guid start?Array.IndexOf(order,start):-1;
        var to=Array.IndexOf(order,id);
        if(to<0)return;
        if(!toggle) Selected.Clear();
        if(range && from>=0)
        {
            foreach(var member in order[Math.Min(from,to)..(Math.Max(from,to)+1)])
                if(!Selected.Contains(member))Selected.Add(member);
        }
        else
        {
            if(!Selected.Remove(id))Selected.Add(id);
            anchor=id;
        }
    }
    public string Species(Attributes a)=>library.Codec.SpeciesNameFor(a.Species);
    public (string Stat,int DV,int Experience)[] Training(BankEntry entry)=>
        library.Codec.Training(entry.Rep.Format.Id,Graph.Binaries[entry.Rep.Sha256]);
    public string MoveName(string id)=>library.Codec.MoveNameFor(id);
    public string Game(PokemonRepresentation r)=>r.Format.Game??
        library.Current!.AllSaves.FirstOrDefault(s=>s.Info.Id==r.Source?.SaveId)?.Info.Display()
        ??Graph.DeletedSaves?.FirstOrDefault(s=>s.Id==r.Source?.SaveId)?.Game??"Unknown";
    public TradePreview PreviewTrade(SourceSlot left,SourceSlot right)=>library.PreviewTrade(left,right);
    public void Trade(TradePreview preview,bool confirmed)=>library.Trade(preview,confirmed);
    public EditPreview EditBank(Guid id)=>library.EditBank(id);
    public EditPreview EditSlot(SourceSlot slot)=>library.EditSlot(slot);
    public EditPreview PreviewEdit(EditPreview draft,IReadOnlyDictionary<string,string> values)=>library.PreviewEdit(draft,values);
    public EditPreview PreviewUndo(EditPreview draft)=>library.PreviewUndo(draft);
    public EditPreview EditorFix(EditPreview draft,Repair repair,bool confirmed=false)=>library.PreviewEditorFix(draft,repair,confirmed);
    public LegalityResult AcceptEdit(EditPreview draft)=>library.AcceptEdit(draft);
    public RepairPreview PreviewFix(Guid id,Repair operation)=>library.PreviewFix(id,operation);
    public RepairPreview PreviewRebuild(RepairPreview prior,bool confirmed)=>library.PreviewRebuild(prior,confirmed);
    public LegalityResult AcceptFix(RepairPreview preview)=>library.AcceptFix(preview);
    public LegalityResult Legality(BankEntry item)=>
        Graph.Binaries.TryGetValue(item.Rep.Sha256,out var bytes)
            ?library.CheckLegality(item.Rep.Format.Id,bytes)
            :LegalityResult.Unavailable("Missing Pokémon data.");
    public BankEntry[] Entries()
    {
        if(!ReferenceEquals(spriteGraph,Graph)){spriteForms.Clear();spriteGraph=Graph;}
        var members=Graph.Pokemon.ToDictionary(p=>p.Id);
        var reps=Graph.Representations.ToDictionary(r=>r.Id);
        var active=Graph.Locations.Where(l=>l.Until==null && l.SlotId!=null).ToDictionary(l=>l.SlotId!.Value);
        var results=new List<BankEntry>();
        foreach(var b in Boxes)
            foreach(var slot in b.Slots)
                if(active.TryGetValue(slot.Id,out var loc))
                {
                    var p=members[loc.PokemonId];
                    var r=reps[p.Preferred];
                    var attributes=r.Attributes;
                    if(library.Codec is ISpeciesRegistry registry && r.Format.Generation is >=1 and <=7){
                        var key=(r.Sha256,r.Format.Id);
                        if(!spriteForms.TryGetValue(key,out var form)){
                            form=registry.StoredForm(r.Format.Id,Graph.Binaries[r.Sha256].ToArray());
                            spriteForms.Add(key,form);
                        }
                        attributes=attributes with {Form=form};
                    }
                    results.Add(new(p,r,Species(attributes),Game(r),b,slot){Observations=attributes});
                }
        return results.ToArray();
    }
    public void Switch(Guid id){BoxId=id;Filter=new();Clear();}
    public void Create(string name,int count=30)=>Switch(library.CreateBox(name,count));
    public void Rename(string name)=>library.ConfigureBox(Box!.Id,name);
    public void Delete(){library.ConfigureBox(Box!.Id,null);Reset();}
    public void RelocateAndDelete(Guid box){library.ConfigureBox(Box!.Id,null,box);Switch(box);}
    public BankEntry? Preview(Guid box,int position)
    {
        var target=Boxes.Single(b=>b.Id==box);
        if(position<1 || position>target.Slots.Length)throw new ArgumentOutOfRangeException(nameof(position));
        return Entries().SingleOrDefault(e=>e.Slot.Id==target.Slots[position-1].Id);
    }
    public void Swap(BankEntry other)
    {
        library.Swap(Selected.Single(),other.Id,other.Slot.Id);
        BoxId=other.Box.Id;
        Filter=new();
    }
    public void Release(Guid[] ids){library.Release(ids);Clear();}
    public void Remove(){library.Remove(Selected.ToArray());Clear();}
    public PokemonRepresentation[] Removed()
    {
        var removed=Graph.History.Where(h=>h.Action=="Removal").Select(h=>h.PokemonId).ToHashSet();
        return Graph.Representations.Where(r=>r.Kind=="Original" && removed.Contains(r.PokemonId)
            && Graph.Current(r.PokemonId).Kind=="Archive").ToArray();
    }
    public void Restore(Guid id){library.Restore([id],Box!.Id);Switch(Box.Id);Selected.Add(id);}
    public Candidate[] WorkingSource(Guid id)=>library.WorkingSource(id);
    public StorageTarget[] Targets(Guid save)=>library.Targets(save);
    public TransferPreview PreviewTransfer(Guid save,int box,bool returning,int? vcLanguage=null,bool universal=false,
        IReadOnlyDictionary<string,string>? universalDecisions=null)=>
        library.PreviewTransfer(Selected.Single(),save,box,returning,vcLanguage,universal,universalDecisions);
    public void Transfer(TransferPreview plan,bool acceptUniversal=false){library.Transfer(plan,acceptUniversal);Clear();}
    public Guid WorkingMember(Guid save,Monster member)
    {
        var slot=new SourceSlot(save,member.Box,member.Slot);
        var candidate=WorkingSource(save).SingleOrDefault(c=>c.Source==slot);
        if(candidate?.Capture is not Guid id || candidate.Attributes.Species!=member.Species.ToString()
            || candidate.Attributes.Nickname!=member.Nickname)
            throw new InvalidOperationException("The working slot could not be verified. Reopen the save and try again.");
        return id;
    }
    public void MoveFromSave(Guid[] ids,Guid? destination=null)
    {
        var moved=library.MoveFromSave(ids,destination??Box!.Id);
        Switch(Entries().First(e=>e.Id==moved[0]).Box.Id);
        Selected.AddRange(moved);
    }
    public void Move(Guid destination,Guid? start=null)
    {
        library.Move(Selected.ToArray(),destination,start);
        BoxId=destination;
        Filter=new();
    }
    public void Favorite(bool value)=>library.Annotate(Selected.ToArray(),favorite:value);
    public void Tags(string text)=>library.Annotate(Selected.ToArray(),tags:text.Split(','));
    public Candidate[] Source(Guid id)=>library.FromSave(id);
    public Candidate File(string path)=>library.Standalone(path);
    public PokemonRepresentation[] Matches(Candidate c)=>library.Matches(c);
    public void Import(Deposit[] batch)
    {
        var ids=library.DepositBatch(batch,Box!.Id);
        Switch(Entries().First(e=>e.Id==ids[0]).Box.Id);
        Selected.AddRange(ids.Distinct());
    }
    public string Export(Guid[] reps,bool pk1,string path,bool encryptedDs=false)=>library.ExportBatch(reps,pk1,path,encryptedDs);
}
