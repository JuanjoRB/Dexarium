using Dexarium.Domain;

namespace Dexarium.Application;

public sealed record TransferPreview(Guid Member,Guid Save,int Generation,StorageTarget Target,
    bool Return,string? Blocked,string Warning,string Revision,string Digest)
{
    public bool Compatible=>Blocked==null;
    public bool Universal {get;init;}
    public UniversalField[] Changes {get;init;}=[];
    public UniversalDecision[] Decisions {get;init;}=[];
    public UniversalMoveReview[] Moves {get;init;}=[];
    public UniversalPlan? Plan {get;init;}
}

public sealed class TransferCompatibility(ITransferCodec codec,Registry registry)
{
    public TransferPayload Prepare(PokemonRepresentation rep,byte[] bytes,Metadata destination,bool party,byte[]? working=null,int? vcLanguage=null,string? vcGame=null)
    {
        if(Digest.Hash(bytes)!=rep.Sha256)throw new InvalidDataException("Source integrity check failed.");
        var game=registry.Games.FirstOrDefault(g=>g.Format==destination.Format && g.Region=="INT"
            && g.Readable && g.EntityReadable && (destination.Game==null || destination.Game==g.Game));
        if(game?.Generation==3 && rep.Format.Generation==2)throw new InvalidDataException("There is no official Generation II to III transfer.");
        if(rep.Format.Generation==5 && game?.Generation<5)throw new InvalidDataException("Generation V cannot migrate back to earlier games.");
        if(rep.Format.Generation==4 && game?.Generation<4)throw new InvalidDataException("Generation IV cannot migrate back to earlier games.");
        if(game==null || !registry.Routes.Any(r=>r.From=="PK"+rep.Format.Generation && r.To==game.Entity))
            throw new InvalidDataException("This game, region or generation has no verified transfer route.");
        var result=game.Generation==7 && codec is ISeventhCodec seventh && working!=null
            ?seventh.PrepareSeventh(rep.Format with {Game=vcGame??rep.Format.Game},bytes,working,party,vcLanguage):
            game.Generation==6 && codec is ISixthCodec sixth && working!=null?sixth.PrepareSixth(rep.Format,bytes,working,party):
            game.Generation==5 && codec is IUnovaCodec unova?unova.PrepareFifth(rep.Format,bytes,game.Format,party):
            game.Generation==4 && codec is IDsCodec ds?ds.PrepareFourth(rep.Format,bytes,game.Format,party):codec.Prepare(rep.Format,bytes,game.Generation,party);
        var observed=result.Observations;
        var recorded=rep.Attributes;
        if(observed.Species!=recorded.Species || recorded.TrainerId!=null && recorded.TrainerId!=observed.TrainerId
            || recorded.Nickname!=null && recorded.Nickname!=observed.Nickname &&
                !(((game.Generation==6 && rep.Format.Generation==5) || game.Generation==7 && rep.Format.Generation is 1 or 2) && recorded.Nickname.Equals(observed.Nickname,StringComparison.OrdinalIgnoreCase))
            || recorded.Moves!=null && !recorded.Moves.SequenceEqual(observed.Moves??[]))
            throw new InvalidDataException("Stored Pokémon details disagree with the original bytes.");
        return result with {Format=result.Format with { Game=destination.Display() }};
    }
}

public sealed partial class Library
{
    // PKHeX generates a memory feeling when the handler changes. Commit the
    // exact reviewed draft once, bound to this library and its verified revision.
    sealed record ConversionDraft(Collection Baseline,Collection Next,string? Inputs=null,IReadOnlyDictionary<string,string>? Choices=null);
    static string ConversionInputs(Collection value)=>Digest.Hash(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new {
        Saves=value.AllSaves.Select(s=>new{s.Info,Original=Digest.Hash(s.Bytes),Working=Digest.Hash(s.WorkingBytes??s.Bytes)}),
        Graph=value.Data, Binaries=value.Data?.Binaries.OrderBy(p=>p.Key).Select(p=>new{p.Key,Hash=Digest.Hash(p.Value)})}));
    readonly System.Runtime.CompilerServices.ConditionalWeakTable<TransferPreview,ConversionDraft> conversionDrafts=new();

    static PokemonHistory[] ActiveArrivals(CollectionData graph,Guid save)
    {
        var active=graph.Locations.Where(l=>l.Until==null && l.Kind=="WorkingSave" && l.SaveId==save)
            .Select(l=>l.Id).ToHashSet();
        return graph.History.Where(h=>h.Destination?.SaveId==save && h.To is Guid id && active.Contains(id)).ToArray();
    }

    static bool HasWorkingHistory(CollectionData graph,Guid save)=>
        RemovedSlots(graph,save).Count>0 || ActiveArrivals(graph,save).Length>0 ||
        graph.History.Any(h=>CollectionData.IsWorkingEdit(h) &&
            graph.Locations.Any(l=>l.Id==h.To && l.SaveId==save));

    static Dictionary<SourceSlot,PokemonRepresentation> WorkingEdits(CollectionData graph,Guid save)
    {
        var origins=graph.Locations.Where(l=>l.Kind=="OriginalSave" && l.SaveId==save).Select(l=>l.Id).ToHashSet();
        var active=graph.History.Where(h=>CollectionData.IsWorkingEdit(h) && h.To is Guid loc && origins.Contains(loc))
            .GroupBy(h=>h.PokemonId).Select(g=>g.Last().RepresentationId).ToHashSet();
        return graph.Representations.Where(r=>active.Contains(r.Id) && r.Kind=="Edited").ToDictionary(r=>r.Source!);
    }

    static byte[] Rebuild(IWorkingSave writer,CollectionData graph,Original save,Arrival? addition=null)
    {
        var removed=RemovedSlots(graph,save.Info.Id);
        var edits=WorkingEdits(graph,save.Info.Id).Where(x=>!removed.ContainsKey(x.Key))
            .ToDictionary(x=>x.Key,x=>graph.Binaries[x.Value.Sha256]);
        var arrivals=ActiveArrivals(graph,save.Info.Id).Select(h=>{
            var version=graph.WorkingVersion(h.To!.Value,h.RepresentationId);
            var rep=graph.Representations.Single(r=>r.Id==version);
            return new Arrival(h.Destination!.Box,graph.Binaries[rep.Sha256],h.Destination.Slot);
        }).ToList();
        if(addition!=null)arrivals.Add(addition);
        var bytes=Compose();
        if(save.Info.TradeDex is not {Length:>0} marks)return bytes;
        return writer is ITradeWriter trades?trades.Register(bytes,marks):throw new InvalidDataException("Trade adapter required.");

        byte[] Compose()
        {
            if(arrivals.Count==0 && removed.Count==0 && edits.Count==0)return save.Bytes;
            if(writer is ITransferStorage storage)return storage.Compose(save,removed,arrivals,edits);
            if(arrivals.Count>0 || edits.Count>0)throw new InvalidDataException("Open this collection with a transfer-capable adapter.");
            return writer.Without(save,removed);
        }
    }

    public StorageTarget[] Targets(Guid save)=>adapter is ITransferStorage storage
        ?storage.Storage(Current!.Saves.Single(s=>s.Info.Id==save)):[];
    public TransferPreview PreviewTransfer(Guid member,Guid saveId,int box,bool returning=false,int? vcLanguage=null,bool universal=false,
        IReadOnlyDictionary<string,string>? universalDecisions=null)
        =>Plan(member,saveId,box,returning,vcLanguage,universal,universalDecisions).Preview;

    (TransferPreview Preview,Collection? Next) Plan(Guid member,Guid saveId,int box,bool returning,int? vcLanguage=null,bool universal=false,
        IReadOnlyDictionary<string,string>? universalDecisions=null)
    {
        var save=Current!.Saves.Single(s=>s.Info.Id==saveId);
        var generation=Registry.Default.Games.FirstOrDefault(g=>g.Format==save.Info.Format)?.Generation??0;
        var target=Targets(saveId).SingleOrDefault(t=>t.Box==box)??new StorageTarget(box,0,0);
        UniversalField[] changes=[];
        UniversalDecision[] decisions=[];
        UniversalMoveReview[] moves=[];
        UniversalPlan? compatibilityPlan=null;
        TransferPreview Preview(string? reason,string warning="",string hash="")=>
            new(member,saveId,generation,target,returning,reason,warning,revision!,hash){Universal=universal,Changes=changes,Decisions=decisions,Moves=moves,Plan=compatibilityPlan};
        try
        {
            if(adapter is not ITransferStorage storage || codec is not ITransferCodec converter || target.Capacity==0)
                throw new InvalidOperationException("No verified adapter for this destination.");
            if(Bank.Current(member).Kind!="Bank")throw new InvalidOperationException("This Pokémon has left the Bank.");
            var identity=Bank.Pokemon.Single(p=>p.Id==member);
            var rep=Bank.Representations.Single(r=>r.Id==identity.Preferred);
            bool origin=rep.Source?.SaveId==saveId;
            if(returning!=origin)throw new InvalidOperationException(origin?"Use Return to origin for this save.":"Select the original save.");
            if(origin && !RemovedSlots(Bank,saveId).ContainsKey(rep.Source!))
                throw new InvalidOperationException("The original is still in this save. Return would duplicate it.");
            if(target.Free==0)throw new InvalidOperationException(target.Name+" is full. Choose another destination.");
            if(!(save.WorkingBytes??save.Bytes).AsSpan().SequenceEqual(Rebuild(storage,Bank,save)))
                throw new InvalidDataException("Unrecognized working revision. Transfer blocked.");
            string? vcGame=null;
            if(!universal && generation==7 && rep.Format.Generation is 1 or 2)
            {
                var sourceSave=Current.AllSaves.SingleOrDefault(s=>s.Info.Id==rep.Source?.SaveId);
                if(sourceSave==null || rep.Kind!="Original" || !RemovedSlots(Bank,sourceSave.Info.Id).ContainsKey(rep.Source!))
                    throw new InvalidDataException("Move an original Pokémon from a labeled Virtual Console save into the Bank first.");
                vcGame=sourceSave.Info.Display();
            }
            TransferPayload payload;
            if(universal){
                if(codec is not IUniversalCodec custom)throw new InvalidDataException("Universal Transfer is unavailable in this engine.");
                Bank.Validate(Current.AllSaves);
                var draft=custom.PrepareUniversal(Bank,rep.Id,save.Info,save.WorkingBytes??save.Bytes,box==0,universalDecisions,Current.AllSaves);
                changes=draft.Fields;
                decisions=draft.Decisions;
                moves=draft.Moves;
                compatibilityPlan=draft.Plan;
                var attributes=UniversalPreservation.Prepare(Bank,rep.Id,draft.Payload.Format,draft.Payload.Bytes,
                    draft.Payload.Observations,draft.From,draft.To,draft.Trainer,draft.Fields,draft.Engine,saves:Current.AllSaves);
                payload=draft.Payload with {Observations=attributes};
            }else payload=new TransferCompatibility(converter,Registry.Default).Prepare(rep,Bank.Binaries[rep.Sha256],save.Info,box==0,save.WorkingBytes??save.Bytes,vcLanguage,vcGame);
            if(rep.Source is {} source && Current.AllSaves.Any(s=>s.Info.Id==source.SaveId) && !RemovedSlots(Bank,source.SaveId).ContainsKey(source))
                payload=payload with {Warning=payload.Warning+" The original copy stays in its source save."};
            var working=Rebuild(storage,Bank,save,new(box,payload.Bytes,target.FirstFree));
            var g=Bank.ForAppend();
            g.Deliver(member,new(saveId,box,target.FirstFree??target.Used+1),payload,returning?"ReturnToOrigin":"TransferToSave");
            var next=Current with {Data=g,Saves=Current.Saves.Select(s=>s==save?s with {WorkingBytes=working}:s).ToArray()};
            var preview=Preview(null,payload.Warning,Digest.Hash(working));
            if(universal || generation is 6 or 7)conversionDrafts.Add(preview,new(Current,next,
                universal?ConversionInputs(Current):null,universalDecisions?.ToDictionary(p=>p.Key,p=>p.Value)));
            return (preview,next);
        }
        catch(Exception e) when(e is InvalidDataException or InvalidOperationException or ArgumentException)
        {
            if(e is UniversalChoicesRequired pending)decisions=pending.Choices;
            if(e is UniversalMovesRequired pendingMoves)moves=pendingMoves.Moves;
            if(e is UniversalPlanRequired pendingPlan){compatibilityPlan=pendingPlan.Plan;moves=compatibilityPlan.Moves;decisions=compatibilityPlan.Decisions;}
            return (Preview(e.Message),null);
        }
    }

    public void Transfer(TransferPreview confirmed,bool acceptUniversal=false)
    {
        if(confirmed.Universal && !acceptUniversal)
            throw new InvalidOperationException("Confirm the Universal conversion and its disclosed changes before applying it. Nothing has been changed.");
        if(!confirmed.Compatible || confirmed.Revision!=revision)throw new InvalidOperationException("Review the transfer again.");
        if(confirmed.Universal || confirmed.Generation is 6 or 7)
        {
            if(!conversionDrafts.TryGetValue(confirmed,out var draft) || !ReferenceEquals(draft.Baseline,Current) ||
               Digest.Hash(draft.Next.Saves.Single(s=>s.Info.Id==confirmed.Save).WorkingBytes!)!=confirmed.Digest)
                throw new InvalidOperationException("Destination changed. Review again.");
            if(confirmed.Universal){
                if(ConversionInputs(Current!)!=draft.Inputs)throw new InvalidOperationException("The source, Bag, destination or preservation history changed. Review the transfer again; nothing has been written.");
                var checkedPlan=Plan(confirmed.Member,confirmed.Save,confirmed.Target.Box,confirmed.Return,universal:true,universalDecisions:draft.Choices);
                if(!checkedPlan.Preview.Compatible || checkedPlan.Preview.Digest!=confirmed.Digest)
                    throw new InvalidOperationException("Compatibility changed. Review all choices again; nothing has been written.");
            }
            Publish(draft.Next);
            conversionDrafts.Remove(confirmed);
            return;
        }
        var plan=Plan(confirmed.Member,confirmed.Save,confirmed.Target.Box,confirmed.Return);
        if(plan.Next==null || plan.Preview!=confirmed)throw new InvalidOperationException("Destination changed. Review again.");
        Publish(plan.Next);
    }
}
