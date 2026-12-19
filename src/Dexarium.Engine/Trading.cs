using Dexarium.Domain;
using PKHeX.Core;
using RecordFormat=Dexarium.Domain.EntityFormat;

namespace Dexarium.Engine;

public sealed partial class PkhexEngine : ITradeEngine
{
    public static TradeEvolution TradeRule(int generation,ushort species,int item,ushort partner,int partnerItem)
    {
        var tree=generation switch {
            1=>EvolutionTree.Evolves1,2=>EvolutionTree.Evolves2,3=>EvolutionTree.Evolves3,
            4=>EvolutionTree.Evolves4,5=>EvolutionTree.Evolves5,6=>EvolutionTree.Evolves6,7=>EvolutionTree.Evolves7,_=>throw new InvalidDataException("Unsupported trade generation.")
        };
        int stone=generation switch {1=>-1,2=>112,3=>195,_=>229};
        foreach(var evo in tree.Forward.GetForward(species,0).Span)
        {
            if(evo.Method is not (EvolutionType.Trade or EvolutionType.TradeHeldItem or EvolutionType.TradeShelmetKarrablast))continue;
            if(item==stone && !(species==64 && generation>=4))return new(species,false,"Everstone prevents evolution.");
            if(evo.Method==EvolutionType.TradeShelmetKarrablast)
            {
                if(partnerItem==stone || (species,partner) is not ((588,616) or (616,588)))
                    return new(species,false,"Needs Karrablast and Shelmet together without Everstones.");
                return new(evo.Species);
            }
            // The Gen II table represents held-item trades as ordinary trades.
            int required=generation==2?species switch {61 or 79=>82,95 or 123=>143,117=>151,137=>172,_=>0}:
                evo.Method==EvolutionType.TradeHeldItem?evo.Argument:0;
            if(required!=0 && required!=item)continue;
            return new(evo.Species,required!=0);
        }
        return new(species);
    }

    public static byte[] RegisterClassic(byte[] working,TradeDex[] entries)
    {
        if(!SaveUtil.TryGetSaveFile(working.ToArray(),out var save) || save is not (SAV1 or SAV2))
            throw new InvalidDataException("Unrecognized Game Boy save.");
        var before=save.Data.ToArray();
        foreach(var e in entries)
        {
            save.SetSeen(e.Species,true);
            save.SetCaught(e.Species,true);
        }
        var result=working.ToArray();
        for(int i=0;i<before.Length;i++)if(before[i]!=save.Data[i])result[i]=save.Data[i];
        return result;
    }

    static TradeDex Mark(PKM p)=>new(p.Species,p.Form,p.Gender,p.Language,p.IsShiny,p.PID){Constant=p is PK6 or PK7?p.EncryptionConstant:null,OriginVersion=p is PK6 or PK7?(byte)p.Version:null};

    public TradeResult Receive(RecordFormat source,byte[] data,RecordFormat partner,byte[] other,Original destination)
    {
        int gen=partner.Generation??0;
        if(source.Generation!=gen && (source.Generation,gen) is not ((1,2) or (2,1)))
            throw new InvalidDataException("Only same-generation or Time Capsule exchanges are supported.");
        var incoming=Decode(source.Id,data.ToArray());
        var outgoing=Decode(partner.Id,other.ToArray());
        if(incoming.IsEgg || outgoing.IsEgg || Linked(incoming) || Linked(outgoing))
            throw new InvalidDataException("Hatch Eggs, remove Mail or seals and separate fused Pokémon first.");
        if(incoming.Format!=source.Generation || outgoing.Format!=gen || incoming.Species==0)
            throw new InvalidDataException("Source format mismatch.");
        string family=destination.Info.Format;
        if(gen<=2)
        {
            if(!SaveUtil.TryGetSaveFile((destination.WorkingBytes??destination.Bytes).ToArray(),out var gb) ||
                gb is not (SAV1 or SAV2) || gb is SAV1 one && !one.GetEventFlag(37) ||
                gb is SAV2 two && !two.GetEventFlag(31))
                throw new InvalidDataException("Obtain Oak’s Pokédex or deliver the Mystery Egg to Elm first.");
        }
        if(gen==4 && (incoming.Species==479 && incoming.Form!=0 || incoming.HeldItem==112))
            throw new InvalidDataException("Return Rotom to normal and remove the Griseous Orb before trading.");
        if(gen==5 && incoming.Form!=0 && incoming.Species is 641 or 642 or 645 or 647)
            throw new InvalidDataException("Restore the ordinary form before trading.");
        if(gen==3)
        {
            var target=new AdvanceSave(destination.WorkingBytes??destination.Bytes);
            if(!target.HasDex)throw new InvalidDataException("Obtain the Pokédex first.");
            if(family=="gba-frlg" && (source.Game is not ("FireRed" or "LeafGreen" or "FireRed / LeafGreen") && (!target.Network || !target.National)
                || incoming.Species>151 && !target.National))
                throw new InvalidDataException("Unlock the National Pokédex and repair the Network Machine first.");
            if(family=="gba-e" && !target.National)
                throw new InvalidDataException("Dexarium requires the National Pokédex for Emerald trades.");
        }
        if(gen==3 && incoming.Species is 151 or 386 && !incoming.FatefulEncounter && family!="gba-rs")
            throw new InvalidDataException("This event Pokémon needs a fateful encounter.");
        if(gen==6 && incoming.Species==25 && incoming.Form!=0)throw new InvalidDataException("Cosplay Pikachu cannot be traded.");
        if(gen==4 && incoming.Species==172 && incoming.Form!=0)
            throw new InvalidDataException("Spiky-eared Pichu cannot be traded.");
        var ready=gen switch {
            4=>PrepareFourth(source,data,family,true),
            7=>PrepareSeventh(source,data,destination.WorkingBytes??destination.Bytes,true),
            6=>PrepareSixth(source,data,destination.WorkingBytes??destination.Bytes,true),
            5=>PrepareFifth(source,data,family,true),
            _=>Prepare(source,data,gen,true)
        };
        var p=Decode(ready.Format.Id,ready.Bytes);
        var received=Mark(p);
        var rule=TradeRule(gen,p.Species,p.HeldItem,outgoing.Species,outgoing.HeldItem);
        var effects=new List<string>();
        if(source.Generation!=gen || gen is 6 or 7)effects.Add(ready.Warning);
        if(gen==3 && incoming is PK3 {HeldMailID:not -1})effects.Add("Unused Mail link cleared.");
        if(rule.Reason!=null)effects.Add(rule.Reason);
        if(gen>=2)
        {
            var friendship=gen<=3?(byte)70:p.PersonalInfo.BaseFriendship;
            effects.Add($"Friendship {p.CurrentFriendship} → {friendship}.");
            p.CurrentFriendship=friendship;
        }
        if(rule.Species!=p.Species)
        {
            if(family=="gba-frlg" && rule.Species>151 && !new AdvanceSave(destination.WorkingBytes??destination.Bytes).National)
                throw new InvalidDataException("Unlock the National Pokédex before this evolution.");
            if(rule.Consume)
            {
                effects.Add($"{Observe(p).HeldItem} consumed.");
                p.HeldItem=0;
            }
            bool named=p.IsNicknamed;
            var hp=p.Stat_HPCurrent;
            var max=p.Stat_HPMax;
            int status=p.Status_Condition;
            p.Species=rule.Species;
            if(!named)
            {
                p.Nickname=SpeciesName.GetSpeciesNameGeneration(p.Species,gen<=2?2:p.Language,p.Format);
                if(gen>=4)p.IsNicknamed=false;
            }
            if(p is PK1 first)
            {
                first.Type1=first.PersonalInfo.Type1;
                first.Type2=first.PersonalInfo.Type2;
            }
            if(p is PK4 or PK5 or PK6 or PK7)
            {
                p.RefreshAbility(p is PK6 or PK7?p.AbilityNumber>>1:p is PK5 {HiddenAbility:true}?2:p.PIDAbility);
                if(incoming.Ability!=p.Ability)effects.Add($"Ability {Observe(incoming).Ability} → {Observe(p).Ability}.");
            }
            p.ResetPartyStats();
            p.Status_Condition=status;
            p.Stat_HPCurrent=hp==0?0:Math.Clamp(hp+p.Stat_HPMax-max,1,p.Stat_HPMax);
            effects.Add($"Evolves into {SpeciesName.GetSpeciesName(p.Species,2)}. Existing moves retained.");
        }
        if(gen>1 && p.HeldItem!=0)effects.Add($"{Observe(p).HeldItem} retained.");
        var raw=Encode(ready.Format.Id,p,ready.Bytes.Length);
        var check=Decode(ready.Format.Id,raw);
        if(check.Species!=rule.Species || check.HeldItem!=p.HeldItem || check.TID16!=incoming.TID16 ||
            !check.Moves.SequenceEqual(incoming.Moves) || check.EXP!=incoming.EXP || !raw.SequenceEqual(Encode(ready.Format.Id,check,raw.Length)))
            throw new InvalidDataException("Trade record failed verification.");
        return new(new(ready.Format with {Game=destination.Info.Display()},raw,Describe(check),string.Join(" ",effects)),received,Mark(check));
    }
}
