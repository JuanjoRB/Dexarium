using Dexarium.Completion;
using Dexarium.Domain;

namespace Dexarium.Presentation;

public sealed partial class Workspace
{
    public LivingDex CollectionDex(DexMode mode,bool bankOnly=false)
    {
        var registry=(ISpeciesRegistry)library.Codec;
        IEnumerable<Specimen> Live()
        {
            if(Bank.Enabled)
            foreach(var e in Bank.Entries())
            {
                if(!int.TryParse(e.A.Species,out var number))continue;
                var data=Bank.Graph.Binaries[e.Rep.Sha256];
                if(registry.IsEgg(e.Rep.Format.Id,data))continue;
                var form=e.A.Form??registry.StoredForm(e.Rep.Format.Id,data);
                if(number==201 && form==null)form="Unknown";
                yield return new(number,form,e.A.Shiny==true,e.A.Nickname??e.Species,
                    $"Bank · {e.Box.Name} · slot {e.Slot.Position:D2}",BankId:e.Id,Gender:e.A.Gender);
            }
            if(bankOnly)yield break;
            foreach(var save in Saves)
            foreach(var m in Details(save).Pokemon.Where(m=>!m.IsEgg))
            {
                string place=m.Box==0?"Party":$"Box {m.Box:D2}";
                yield return new(m.Species,m.Form,m.Shiny,m.Nickname,
                    $"{save.Info.Filename} · {place} · slot {m.Slot:D2}",Source:new(save.Info.Id,m.Box,m.Slot),
                    Gender:m.Observations?.Gender);
            }
        }
        var registrations=Saves.SelectMany(save=>Details(save).Dex.Where(d=>d.Owned)
            .Select(d=>new Registration(d.Species,save.Info.Id,save.Info.Display(),save.Info.Trainer,save.Info.Filename)));
        return new(registry.SpeciesList,Live(),mode,registrations);
    }

    public void Locate(Specimen specimen)
    {
        if(specimen.BankId is Guid id)
        {
            var entry=Bank.Entries().Single(e=>e.Id==id);
            Bank.Switch(entry.Box.Id);
            Bank.Selected.Add(id);
            Navigate("Bank");
        }
        else if(specimen.Source is {} source)
            Inspect(Saves.Single(s=>s.Info.Id==source.SaveId));
    }
}
