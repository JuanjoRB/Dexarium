using Dexarium.Domain;

namespace Dexarium.Application;

public record TradeLeg(string Trainer,string Game,Monster Sent,Monster Result,string Effects);
public sealed class TradePreview
{
    internal TradePreview(Collection baseline,Collection next,TradeLeg left,TradeLeg right)
        =>(Baseline,Next,Left,Right)=(baseline,next,left,right);
    internal Collection Baseline {get;}
    internal Collection Next {get;}
    public TradeLeg Left {get;}
    public TradeLeg Right {get;}
}

public sealed partial class Library
{
    sealed record Offer(Original Save,PokemonRepresentation Rep,PokemonLocation Anchor,Monster Pokemon,int Count);
    Offer OfferFrom(SourceSlot slot)
    {
        if(slot.Box!=0)throw new InvalidOperationException("Choose a party Pokémon.");
        var (rep,anchor,save,report,monster)=ResolveSlot(slot);
        var party=report.Pokemon.Where(m=>m.Box==0).ToArray();
        if(!Registry.Default.Games.Any(g=>g.Format==report.Format && g.Trading && g.Generation==rep.Format.Generation))
            throw new InvalidOperationException("This game has no verified trade adapter.");
        if(monster.IsEgg || party.Count(m=>!m.IsEgg)<2)
            throw new InvalidOperationException("Bring at least two hatched Pokémon per party.");
        if(anchor.Kind=="OriginalSave" && Bank.Current(rep.PokemonId).Kind!="Archive")
            throw new InvalidOperationException("Resolve the separate Bank copy first.");
        if(rep.Format.Generation==5 && (report.Badges&1)==0)
            throw new InvalidOperationException("Earn the first Unova badge before trading.");
        return new(save,rep,anchor,monster,party.Length);
    }

    public TradePreview PreviewTrade(SourceSlot left,SourceSlot right)
    {
        if(left.SaveId==right.SaveId || adapter is not ITradeWriter writer || adapter is not ILegalitySource reader || codec is not ITradeEngine engine)
            throw new InvalidOperationException("Choose two different supported working saves.");
        var a=OfferFrom(left);
        var b=OfferFrom(right);
        if(a.Save.Info.Hash==b.Save.Info.Hash || a.Rep.PokemonId==b.Rep.PokemonId)
            throw new InvalidOperationException("Choose independent saves and Pokémon.");
        if(a.Rep.Format.Generation!=b.Rep.Format.Generation &&
            (a.Rep.Format.Generation,b.Rep.Format.Generation) is not ((1,2) or (2,1)))
            throw new InvalidDataException("Only the Time Capsule supports cross-generation trades.");
        foreach(var offer in new[]{a,b})
            if(offer.Rep.Format.Generation==2 && a.Rep.Format.Generation!=b.Rep.Format.Generation &&
               Analyze(offer.Save).Pokemon.Any(m=>m.Box==0 && (m.IsEgg || m.Species>151 ||
                    m.Observations?.Moves?.Any(x=>int.Parse(x)>165)==true)))
                throw new InvalidOperationException("Time Capsule requires an entire party of Generation I species and moves.");
        var graph=Bank.ForAppend();
        var trade=Guid.NewGuid();
        TradeResult Send(Offer from,Offer to)
        {
            var result=engine.Receive(from.Rep.Format with {Game=from.Save.Info.Display()},Bank.Binaries[from.Rep.Sha256].ToArray(),
                to.Rep.Format with {Game=to.Save.Info.Display()},Bank.Binaries[to.Rep.Sha256].ToArray(),to.Save);
            var id=from.Rep.PokemonId;
            if(from.Anchor.Kind=="OriginalSave")
            {
                var original=graph.Representations.Single(r=>r.PokemonId==id && r.Kind=="Original");
                graph.History.Add(new(Guid.NewGuid(),id,original.Id,"MoveFromSave",DateTimeOffset.UtcNow,from.Anchor.Id,graph.Current(id).Id));
            }
            var note=$"{from.Save.Info.Display()} · {from.Save.Info.Trainer} · party {from.Pokemon.Slot} → "+
                $"{to.Save.Info.Display()} · {to.Save.Info.Trainer} · party {to.Count}. Registered {from.Pokemon.Name}. ";
            graph.Deliver(id,new(to.Save.Info.Id,0,to.Count),result.Payload with {Warning=note+result.Payload.Warning},"Trade",trade,from.Rep.Id);
            return result;
        }
        var first=Send(a,b);
        var second=Send(b,a);
        (Original,TradeLeg) Receive(Offer to,Offer from,TradeResult incoming)
        {
            var info=to.Save.Info;
            var marks=(info.TradeDex??[]).Append(incoming.Received).Append(incoming.Final).Distinct().ToArray();
            var save=to.Save with {Info=info with {TradeDex=marks}};
            var bytes=Rebuild(writer,graph,save);
            var report=adapter.Read(bytes);
            var m=report.Pokemon.Single(p=>p.Box==0 && p.Slot==to.Count);
            if(m.Species!=incoming.Final.Species || report.Pokemon.Count(p=>p.Box==0)!=to.Count ||
                !reader.ReadSlot(bytes,report,m).Bytes.SequenceEqual(incoming.Payload.Bytes))
                throw new InvalidDataException("Trade arrival verification failed.");
            var dex=string.Join(" + ",new[]{from.Pokemon.Name,m.Name}.Distinct());
            return (save with {WorkingBytes=bytes},new(from.Save.Info.Trainer,from.Save.Info.Display(),from.Pokemon,m,
                $"{incoming.Payload.Warning} Register {dex} · party slot {to.Count}."));
        }
        var (newB,outA)=Receive(b,a,first);
        var (newA,outB)=Receive(a,b,second);
        var baseline=Current!;
        var next=baseline with {Data=graph,Saves=baseline.Saves.Select(s=>s==a.Save?newA:s==b.Save?newB:s).ToArray()};
        graph.Validate(next.AllSaves.ToArray());
        return new(baseline,next,outA,outB);
    }

    public void Trade(TradePreview preview,bool confirmed)
    {
        if(!confirmed || !ReferenceEquals(preview.Baseline,Current))
            throw new InvalidOperationException("Review and confirm the current exchange.");
        Publish(preview.Next);
    }
}
