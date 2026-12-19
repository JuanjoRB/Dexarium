using Dexarium.Domain;

namespace Dexarium.Completion;

public enum DexMode { National, Shiny, Forms }
public enum Ownership { All, Owned, Missing, Registered, Living, Unregistered }
public enum DexState { Unregistered, Registered, Collected, Complete }
public record Registration(int Species,Guid SaveId,string Game,string Trainer,string Filename);
public record Specimen(int Species,string? Form,bool Shiny,string Nickname,string Location,
    Guid? BankId=null,SourceSlot? Source=null,string? Gender=null);
public record LivingEntry(NationalSpecies Species,SpeciesForm? Form,Specimen[] Copies,
    Registration[] Registrations,int FormsOwned)
{
    public bool Owned=>Copies.Length!=0;
    public bool Registered=>Registrations.Length>0;
    public bool Complete=>Owned && FormsOwned==Species.Forms.Length;
    public DexState State=>Complete?DexState.Complete:Owned?DexState.Collected:
        Registered?DexState.Registered:DexState.Unregistered;
    public string Name=>Form==null || Species.Forms.Length==1?Species.Name:$"{Species.Name} · {Form.Name}";
}
public record FormCollectionItem(LivingEntry Entry,string? Gender,Specimen[] Copies)
{
    public string Name=>Gender is null?Entry.Name:$"{Entry.Name} · {Gender}";
    public DexState State=>Gender is null?Entry.State:Copies.Length>0
        ?Entry.Complete?DexState.Complete:DexState.Collected
        :Entry.Registered?DexState.Registered:DexState.Unregistered;
}
public record FormCollectionGroup(NationalSpecies Species,FormCollectionItem[] Items);
public record DexProgress(int Generation,int Owned,int Total,int Registered,int Complete,int SpeciesCount);

public sealed class LivingDex
{
    readonly LivingEntry[] entries;
    readonly DexMode mode;
    public DexProgress[] Progress {get;}
    public DexProgress Overall {get;}
    static DexProgress Summarize(int generation,LivingEntry[] rows)
    {
        var species=rows.DistinctBy(e=>e.Species.Number).ToArray();
        return new(generation,rows.Count(e=>e.Owned),rows.Length,species.Count(e=>e.Registered),
            species.Count(e=>e.Complete),species.Length);
    }

    static bool Matches(SpeciesForm form,string? value)=>string.IsNullOrWhiteSpace(value)
        ?form.Index==0
        :form.Name.Equals(value,StringComparison.OrdinalIgnoreCase) ||
         string.Equals(form.SpriteKey,value,StringComparison.OrdinalIgnoreCase) || value==form.Index.ToString();

    public LivingDex(IEnumerable<NationalSpecies> registry,IEnumerable<Specimen> specimens,DexMode mode,
        IEnumerable<Registration>? registrations=null)
    {
        this.mode=mode;
        var registered=(registrations??[]).DistinctBy(r=>(r.Species,r.SaveId)).ToLookup(r=>r.Species);
        var bySpecies=specimens.Where(p=>mode!=DexMode.Shiny || p.Shiny).ToLookup(p=>p.Species);
        var rows=new List<LivingEntry>();
        foreach(var species in registry.DistinctBy(s=>s.Number))
        {
            var copies=bySpecies[species.Number].ToArray();
            var saves=registered[species.Number].ToArray();
            var forms=species.Forms.DistinctBy(f=>f.Index).ToArray();
            var matches=copies.ToLookup(c=>Array.FindIndex(forms,f=>Matches(f,c.Form)));
            int count=matches.Count(g=>g.Key>=0);
            if(mode!=DexMode.Forms)rows.Add(new(species,null,copies,saves,count));
            else for(int i=0;i<forms.Length;i++)rows.Add(new(species,forms[i],matches[i].ToArray(),saves,count));
        }
        entries=rows.ToArray();
        Overall=Summarize(0,entries);
        Progress=entries.GroupBy(e=>e.Species.Generation).Select(g=>Summarize(g.Key,g.ToArray())).ToArray();
    }

    public LivingEntry[] Filter(int generation=0,Ownership ownership=Ownership.All,string query="")
    {
        var text=query.Trim().TrimStart('#');
        return entries.Where(e=>(generation==0 || generation==e.Species.Generation)
            && (ownership switch {
                Ownership.Registered=>e.Registered,Ownership.Unregistered=>e.State==DexState.Unregistered,
                Ownership.Owned=>e.Owned,Ownership.Missing=>!e.Owned,
                Ownership.Living=>e.Complete,_=>true
            })
            && (e.Name.Contains(text,StringComparison.OrdinalIgnoreCase) ||
                e.Species.Number.ToString("D3").Contains(text))).ToArray();
    }

    public FormCollectionGroup[] FilterForms(int generation=0,Ownership ownership=Ownership.All,string query="")
    {
        if(mode!=DexMode.Forms)throw new InvalidOperationException("Form groups are only available in Form collection mode.");
        var groups=new List<FormCollectionGroup>();
        foreach(var group in Filter(generation,ownership,query).GroupBy(e=>e.Species.Number))
        {
            var species=group.First().Species;
            if(species.Forms.Length==1 && !species.Forms[0].HasDistinctGenderAppearance)continue;
            var items=new List<FormCollectionItem>();
            foreach(var entry in group)
            {
                if(entry.Form!.HasDistinctGenderAppearance)
                {
                    foreach(string gender in new[]{"Male","Female"})
                        items.Add(new(entry,gender,entry.Copies.Where(c=>
                            string.Equals(c.Gender,gender,StringComparison.OrdinalIgnoreCase)).ToArray()));
                }
                else items.Add(new(entry,null,entry.Copies));
            }
            if(items.Count>0)groups.Add(new(species,items.ToArray()));
        }
        return groups.ToArray();
    }
}
