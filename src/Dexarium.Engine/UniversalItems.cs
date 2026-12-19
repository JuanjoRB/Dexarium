using Dexarium.Domain;
using PKHeX.Core;

namespace Dexarium.Engine;

public sealed partial class PkhexEngine
{
    static string ItemName(int item,int generation)=>item==0?"No held item":
        GameInfo.GetStrings("en").GetItemStrings((EntityContext)generation).ElementAtOrDefault(item)??"Unidentified item";

    static int MapHeld(int item,int generation,SaveFile destination)
    {
        if(item==0 || generation<2 || destination.Generation<2)return 0;
        if(generation==destination.Generation)return destination.HeldItems.Contains((ushort)item)?item:0;
        int canonical=Canonical(item,generation);
        int mapped=destination.Generation switch {2=>ItemConverter.GetItemOld2((ushort)canonical),3=>ItemConverter.GetItemOld3((ushort)canonical),_=>canonical};
        // Reject lossy mappings and sentinels, even if the numeric ID exists.
        return mapped>0 && destination.HeldItems.Contains((ushort)mapped) &&
            canonical>0 && canonical!=128 && Canonical(mapped,destination.Generation)==canonical &&
            (generation switch {2=>ItemConverter.GetItemOld2((ushort)canonical),3=>ItemConverter.GetItemOld3((ushort)canonical),_=>canonical})==item?mapped:0;
    }
    static int Canonical(int item,int generation)=>generation switch {2=>ItemConverter.GetItemFuture2((byte)item),3=>ItemConverter.GetItemFuture3((ushort)item),_=>item};

    public static UniversalBagOption BagDepositOption(SaveFile? source,int item,int generation,bool writable=true)
    {
        const string atomic="Bag deposit is disabled: working-save history cannot yet replay an inventory change atomically with this transfer. Keep the item in Dexarium instead. No Bag will change.";
        if(source==null)return new(false,"The original source save is unavailable. "+atomic);
        if(!writable)return new(false,"The original source save is not writable. "+atomic);
        if(generation<2 || source.Generation<2)return new(false,"Generation I has no held-item custody; its catch-rate byte is not an item. "+atomic);
        int mapped=MapHeld(item,generation,source);
        if(mapped==0)return new(false,"The source game cannot hold this exact item. "+atomic);
        try{
            var bag=source.Inventory;
            var pockets=bag.Pouches.Where(p=>p.CanContain((ushort)mapped)).ToArray();
            if(pockets.Length==0)return new(false,"No supported Bag pocket accepts this item. "+atomic);
            bool room=pockets.Any(p=>{
                int limit=bag.GetMaxCount(p.Type,mapped);
                if(limit<1 || !bag.IsLegal(p.Type,mapped,1))return false;
                // Only the correct pocket counts. Never spill into another
                // pocket or create a second stack to evade a full existing one.
                var stacks=p.Items.Where(i=>i.Index==mapped && i.Count>0).ToArray();
                return stacks.Length>0?stacks.Sum(i=>(long)i.Count)<limit:p.Items.Any(i=>i.Index==0 || i.Count==0);
            });
            return new(false,(room?"The correct pocket appears to have room for one item. ":"The correct pocket is full, or its quantity/stack limit would be exceeded. ")+atomic);
        }catch(Exception ex) when(ex is NotSupportedException or InvalidOperationException or ArgumentException){return new(false,"Bag capacity cannot be verified for this source. "+atomic);}
    }

    UniversalItemPlan PlanItems(CollectionData graph,PokemonRepresentation rep,PKM source,SaveFile save,Original[]? saves)
    {
        var entries=new List<UniversalItemCustody>();
        bool editedItem=false;
        for(var cursor=rep;cursor!=null;cursor=cursor.ParentId is Guid parent?graph.Representations.Single(r=>r.Id==parent):null){
            if(UniversalPreservation.Read(cursor) is {} record && record.To.Additional?.ContainsKey(UniversalItems.Key)==true){
                entries.AddRange(UniversalItems.Read(record.To));break;
            }
            if(cursor.Kind=="Edited" && cursor.Format.Generation>=2 && cursor.ParentId is Guid previous){
                var prior=graph.Representations.Single(r=>r.Id==previous);
                editedItem|=Decode(cursor.Format.Id,graph.Binaries[cursor.Sha256].ToArray()).HeldItem!=Decode(prior.Format.Id,graph.Binaries[prior.Sha256].ToArray()).HeldItem;
            }
        }
        int current=source.Format==1?0:source.HeldItem;
        var attached=entries.SingleOrDefault(e=>e.State=="Attached");
        // An externally removed/replaced item has unknown custody. Historical
        // bytes cannot authorize recreating it on a later return.
        if(attached!=null && (editedItem || attached.AttachedGeneration!=source.Format || attached.AttachedValue!=current)){
            entries[entries.IndexOf(attached)]=attached with {State="Unknown",AttachedValue=0,AttachedGeneration=0};attached=null;
        }
        if(current!=0 && attached==null){
            attached=new(1,Digest.Hash(System.Text.Encoding.UTF8.GetBytes($"item/1/{rep.PokemonId}/{rep.Id}/{rep.Sha256}/{source.Format}/{current}")),
                rep.Id,current,source.Format,ItemName(current,source.Format),"Attached",current,source.Format);
            entries.Add(attached);
        }
        var candidate=attached??entries.FirstOrDefault(e=>e.State=="MetadataOnly" && MapHeld(e.HistoricalValue,e.HistoricalGeneration,save)>0)
            ??entries.FirstOrDefault(e=>e.State=="MetadataOnly");
        int destination=candidate==null?0:MapHeld(candidate.HistoricalValue,candidate.HistoricalGeneration,save);
        if(candidate!=null)entries[entries.IndexOf(candidate)]=candidate with {
            State=destination>0?"Attached":"MetadataOnly",AttachedValue=destination,AttachedGeneration=destination>0?save.Generation:0};
        string explanation=candidate==null?(entries.Any(e=>e.State=="Unknown" || e.State=="BagDeposited")?
            "The historical item is remembered, but its current custody is external or unknown. Dexarium will not recreate it from old Pokémon bytes. The destination receives no item.":
            "This Pokémon has no held item to carry. Generation I's catch-rate byte is preserved as species/capture data, never treated as a general item."):
            destination>0?$"{candidate.Name} will be attached in the destination. Its historical value remains remembered; this is one item moving with this Pokémon, not an extra copy. A metadata-only item is marked attached when restored.":
            $"{candidate.Name} cannot be held in this destination. Dexarium recommends keeping its exact original value in the archive and sending the Pokémon without an item. This is metadata-only custody: no item is added to any Bag. Return to a compatible game with this archive to restore it once. An exported Pokémon file alone cannot recover it.";
        var origin=saves?.SingleOrDefault(s=>s.Info.Id==rep.Source?.SaveId);
        SaveFile? sourceSave=null;
        if(origin!=null)SaveUtil.TryGetSaveFile((origin.WorkingBytes??origin.Bytes).ToArray(),out sourceSave);
        var bag=candidate==null?new UniversalBagOption(false,"There is no attached or restorable item to deposit."):
            BagDepositOption(sourceSave,candidate.HistoricalValue,candidate.HistoricalGeneration,origin?.Info.RetainedAs==null);
        return new(entries.ToArray(),destination,ItemName(destination,save.Generation),explanation,bag);
    }
}
