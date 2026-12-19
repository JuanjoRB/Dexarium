using Dexarium.Domain;
using PKHeX.Core;

namespace Dexarium.Engine;

public sealed partial class PkhexEngine : IEntityEditor
{
    static readonly string[] TrainingNames=["HP","Attack","Defense","Speed","Special"];
    static readonly (int Code,string Name)[] Conditions=[(0,"Healthy"),(1,"Sleep · 1 turn"),(2,"Sleep · 2 turns"),
        (3,"Sleep · 3 turns"),(4,"Sleep · 4 turns"),(5,"Sleep · 5 turns"),(6,"Sleep · 6 turns"),
        (7,"Sleep · 7 turns"),(8,"Poisoned"),(16,"Burned"),(32,"Frozen"),(64,"Paralyzed")];

    static readonly EditOption[] FirstTypes=Enumerable.Range(1,151)
        .Select(i=>PersonalTable.RB[(ushort)i]).SelectMany(p=>new[]{p.Type1,p.Type2}).Distinct()
        .Select(i=>new EditOption(i,((MoveType)i).GetMoveTypeGeneration(1).ToString())).OrderBy(x=>x.Label).ToArray();
    static int[] PPValues(PKM p)=>[p.Move1_PP,p.Move2_PP,p.Move3_PP,p.Move4_PP];
    static int[] Boosts(PKM p)=>[p.Move1_PPUps,p.Move2_PPUps,p.Move3_PPUps,p.Move4_PPUps];
    static bool Boxed(string format)=>format.Contains("box") || format is "pk3" or "ek3" or "pk4" or "ek4" or "pk5" or "ek5" or "pk6" or "ek6" or "pk7" or "ek7";
    static EditOption[] Choices(params string[] labels)=>labels.Select((s,i)=>new EditOption(i,s)).ToArray();

    public EditorSheet InspectEntity(string format,byte[] raw,bool crystal)
    {
        var p=Decode(format,raw.ToArray());
        if(p is PK3 or PK4 or PK5 or PK6 or PK7 && (p.IsEgg || Linked(p)))throw new InvalidOperationException("Eggs, fused Kyurem and Pokémon with Mail or seals are read-only.");
        if(p is PK2 && Mail(p.HeldItem))throw new InvalidOperationException("Remove Mail in the game before editing this Pokémon.");
        var strings=GameInfo.GetStrings("en");
        var fields=new List<EditField>();
        string group="Profile";
        void Number(string key,string label,int value,int max,int min=0)=>fields.Add(new(group,key,label,value.ToString(),max,min));
        void Pick(string key,string label,int value,EditOption[] options)
        {
            if(!options.Any(x=>x.Value==value))options=[..options,new(value,"Keep existing value")];
            fields.Add(new(group,key,label,value.ToString(),Options:options));
        }
        Pick("species","Species",p.Species,SpeciesList.Take(p is PK1?151:p is PK7?807:p is PK6?721:p is PK5?649:p is PK4?493:p is PK3?386:251).Select(s=>new EditOption(s.Number,s.Name)).ToArray());
        fields.Add(new(group,"nickname","Nickname",p.Nickname));
        Number("level","Level",p.CurrentLevel,100,1);
        Number("exp","Experience",(int)p.EXP,(int)Experience.GetEXP(100,p.PersonalInfo.EXPGrowth));
        if(p is not PK3 and not PK4 and not PK5 and not PK6 and not PK7)Pick("shiny","Color",p.IsShiny?1:0,Choices("Regular","Shiny"));
        if(p is PK2 && p.PersonalInfo.Gender is >0 and <254)Pick("gender","Gender",p.Gender,Choices("Male","Female"));
        if(p is PK2 && p.Species==201)Pick("form","Letter",p.Form,Choices(Enumerable.Range(0,26).Select(i=>((char)('A'+i)).ToString()).ToArray()));
        if(p is PK2)
        {
            var names=strings.GetItemStrings(EntityContext.Gen2);
            Pick("item","Held item",p.HeldItem,ItemStorage2.GetAllHeld().ToArray().Where(i=>i>0 && !Mail(i))
                .Distinct().Select(i=>new EditOption(i,names[i])).OrderBy(x=>x.Label).Prepend(new(0,"None")).ToArray());
            Number("friendship","Friendship",p.CurrentFriendship,255);
        }
        if(p is PK3 or PK4 or PK5 or PK6 or PK7)
        {
            var items=strings.GetItemStrings(p.Context);
            Pick("item","Held item",p.HeldItem,(p is PK7?new SAV7USUM().HeldItems:p is PK6?new SAV6AO().HeldItems:p is PK5?new SAV5B2W2().HeldItems:p is PK4?new SAV4HGSS().HeldItems:new SAV3E(false).HeldItems).ToArray().Where(i=>i>0 && !(p is PK4 or PK5 or PK6 or PK7?ItemStorage4.Mail.Contains(i):SAV3.IsMail(i)))
                .Distinct().Select(i=>new EditOption(i,items[i])).OrderBy(x=>x.Label).Prepend(new(0,"None")).ToArray());
            Number("friendship","Friendship",p.CurrentFriendship,255);
        }
        if(p is PK5 five)
        {
            Pick("nature","Nature",(int)p.Nature,Choices(strings.Natures.Take(25).ToArray()));
            int normal=five.PersonalInfo.GetAbilityAtIndex(five.PIDAbility);
            int hidden=five.PersonalInfo.GetAbilityAtIndex(2);
            if(hidden>0)Pick("hidden","Ability",five.HiddenAbility?1:0,Choices(strings.Ability[normal],strings.Ability[hidden]+" (hidden)"));
        }
        if(p is PK6 or PK7)
        {
            Pick("nature","Nature",(int)p.Nature,Choices(strings.Natures.Take(25).ToArray()));
            Pick("ability","Ability",p.AbilityNumber>>1,Enumerable.Range(0,3)
                .Select(i=>(i,id:p.PersonalInfo.GetAbilityAtIndex(i))).Where(a=>a.id>0)
                .Select(a=>new EditOption(a.i,strings.Ability[a.id]+(a.i==2?" (hidden)":""))).ToArray());
        }
        group="Moves";
        var moves=Enumerable.Range(1,p is PK1?165:p is PK7?728:p is PK6?621:p is PK5?559:p is PK4?467:p is PK3?354:251).Select(i=>new EditOption(i,strings.Move[i],
            $"{strings.types[MoveInfo.GetType((ushort)i,p.Context)]} · {MoveInfo.GetPP(p.Context,(ushort)i)} base PP"))
            .OrderBy(x=>x.Label).Prepend(new(0,"Empty")).ToArray();
        for(int i=0;i<4;i++)
        {
            Pick($"move{i}",$"Move {i+1}",p.GetMove(i),moves);
            Number($"pp{i}","PP",PPValues(p)[i],63);
            Number($"up{i}","PP Ups",Boosts(p)[i],3);
        }
        group="Stats";
        var training=Training(p);
        if(p is PK3 or PK4 or PK5 or PK6 or PK7)
        {
            for(int i=0;i<6;i++)
            {
                Number($"dv{i}",training[i].Stat+" IV",training[i].DV,31);
                Number($"ev{i}",training[i].Stat+" EV",training[i].Experience,p is PK6 or PK7?252:255);
            }
        }
        else for(int i=0;i<5;i++)
        {
            if(i!=0)Number($"dv{i}",TrainingNames[i]+" DV",training[i].DV,15);
            Number($"ev{i}",TrainingNames[i]+" training",training[i].Experience,65535);
        }
        group="Origin";
        fields.Add(new(group,"trainer","Original Trainer",p.OriginalTrainerName));
        Number("tid","Trainer ID",p.TID16,65535);
        if(p is PK3 or PK4 or PK5 or PK6 or PK7)
        {
            Number("sid","Secret ID",p.SID16,65535);
            Number("met","Met level",p.MetLevel,127);
            Pick("otGender","Trainer gender",p.OriginalTrainerGender,Choices("Male","Female"));
            var places=strings.GetLocationNames(p.Format,p.Version,0).ToArray();
            Pick("location","Met at",p.MetLocation,places.Take(p is PK4 or PK5 or PK6 or PK7?places.Length:256).Select((x,i)=>new EditOption(i,x))
                .Where(x=>!string.IsNullOrWhiteSpace(x.Label)).ToArray());
        }
        if(p is PK1 first)
        {
            Number("rate","Catch rate",first.CatchRate,255);
            Pick("type1","First type",first.Type1,FirstTypes);
            Pick("type2","Second type",first.Type2,FirstTypes);
        }
        if(p is PK2 second && (crystal || second.CaughtData!=0))
        {
            var locations=strings.GetLocationNames(2,GameVersion.C,0).ToArray();
            Pick("location","Met at",p.MetLocation,locations.Take(128).Select((x,i)=>new EditOption(i,x))
                .Where(x=>!string.IsNullOrWhiteSpace(x.Label)).ToArray());
            Number("met","Met level",p.MetLevel,63);
            Pick("time","Time of day",second.MetTimeOfDay,Choices("Unknown","Morning","Day","Night"));
            Pick("otGender","Trainer gender",p.OriginalTrainerGender,Choices("Male","Female"));
        }
        group="Condition";
        if(!Boxed(format) || p is PK1 || p is PK3 && raw.Length==100 || p is PK4 && raw.Length==236 || p is PK5 && raw.Length==220 || p is PK6 or PK7 && raw.Length==260)
        {
            Number("hp","Current HP",p.Stat_HPCurrent,65535);
            Pick("status","Condition",p.Status_Condition,Conditions.Select(x=>new EditOption(x.Code,x.Name)).ToArray());
        }
        if(p is PK2)
        {
            Number("strain","Pokérus strain",p.PokerusStrain,15);
            Number("days","Days contagious",p.PokerusDays,4);
        }
        string[] namesOfStats=p is PK1?TrainingNames:["HP","Attack","Defense","Speed","Sp. Attack","Sp. Defense"];
        var stats=p.GetStats(p.PersonalInfo);
        return new(Describe(p),fields.ToArray(),namesOfStats.Select((n,i)=>(n,(int)stats[i])).ToArray(),p.IV_HP);
    }

    static Attributes Describe(PKM p)=>Observe(p) with {
        Form=p is PK3 or PK4 or PK5 or PK6 or PK7?Observe(p).Form:p is PK2 && p.Species==201 && p.Form>0?((char)('a'+p.Form)).ToString():null
    };

    public byte[] EditEntity(string format,byte[] raw,bool crystal,IReadOnlyDictionary<string,string> changes)
    {
        var fields=InspectEntity(format,raw,crystal).Fields.ToDictionary(f=>f.Key);
        var original=Decode(format,raw.ToArray());
        var p=original.Clone();
        var values=new Dictionary<string,int>();
        foreach(var (key,value) in changes)
        {
            if(!fields.TryGetValue(key,out var f))throw new ArgumentException("Field not supported by this Pokémon.");
            if(value==f.Value || key is "trainer" or "nickname")continue;
            if(!int.TryParse(value,out int n) || (f.Options!=null?!f.Options.Any(x=>x.Value==n):n<f.Min || n>f.Max))
                throw new ArgumentException($"Invalid {f.Label}. Check the allowed values.");
            values.Add(key,n);
        }
        bool Has(string k)=>values.ContainsKey(k);
        int Get(string k,int fallback)=>values.GetValueOrDefault(k,fallback);
        if(Has("species"))
        {
            p.Species=(ushort)values["species"];
            if(p is PK4 or PK5 or PK6 or PK7)
            {
                if(p.Form!=0 || original.Form!=0)throw new ArgumentException("Keep the species of alternate forms.");
                p.RefreshAbility(p is PK6 or PK7?p.AbilityNumber>>1:p is PK5 {HiddenAbility:true}?2:p.PIDAbility);
                if(p is not PK6 and not PK7 || p.PersonalInfo.Gender is 0 or >=254 || p.Gender>1)
                    p.Gender=EntityGender.GetFromPIDAndRatio(p.PID,p.PersonalInfo.Gender);
            }
            if(p is PK1 one)one.CatchRate=one.PersonalInfo.CatchRate;
            if(p is PK4 or PK5 or PK6 or PK7 && !original.IsNicknamed)
                p.Nickname=SpeciesName.GetSpeciesNameGeneration(p.Species,p.Language,p.Format);
            else if(p is not PK4 and not PK5 and not PK6 and not PK7 && original.Nickname.Equals(SpeciesNameFor(original.Species.ToString()),StringComparison.OrdinalIgnoreCase))
                p.Nickname=SpeciesName.GetSpeciesNameGeneration(p.Species,2,p.Format);
        }
        foreach(string key in new[]{"nickname","trainer"})
        {
            if(!changes.TryGetValue(key,out var text) || text==fields[key].Value)continue;
            if(string.IsNullOrWhiteSpace(text))throw new ArgumentException("Names cannot be empty.");
            if(key=="nickname")
            {
                p.Nickname=text;
                if(p is PK4 or PK5 or PK6 or PK7)p.IsNicknamed=text!=SpeciesName.GetSpeciesNameGeneration(p.Species,p.Language,p.Format);
            }
            else p.OriginalTrainerName=text;
            if(text!=(key=="nickname"?p.Nickname:p.OriginalTrainerName))
                throw new ArgumentException($"{fields[key].Label} is too long or uses unsupported characters.");
        }
        if(Has("level") && Has("exp"))throw new ArgumentException("Change either level or experience in one step.");
        if(Has("exp"))
        {
            if(values["exp"]>Experience.GetEXP(100,p.PersonalInfo.EXPGrowth))
                throw new ArgumentException("Experience exceeds level 100 for the selected species.");
            p.EXP=(uint)values["exp"];
        }
        else if(Has("level") || Has("species"))p.CurrentLevel=(byte)Get("level",original.CurrentLevel);
        if(Has("tid"))p.TID16=(ushort)values["tid"];
        if(p is PK1 first)
        {
            if(Has("rate"))first.CatchRate=(byte)values["rate"];
            if(Has("type1"))first.Type1=(byte)values["type1"];
            if(Has("type2"))first.Type2=(byte)values["type2"];
        }
        if(p is PK2 second)
        {
            if(Has("friendship"))p.CurrentFriendship=(byte)values["friendship"];
            if(Has("item"))p.HeldItem=values["item"];
            if(Has("strain"))p.PokerusStrain=values["strain"];
            if(Has("days") || Has("strain"))
            {
                int max=p.PokerusStrain==0?0:(p.PokerusStrain&3)+1;
                if(Get("days",0)>max)throw new ArgumentException($"This strain allows up to {max} contagious days.");
                p.PokerusDays=Get("days",Math.Min(max,p.PokerusDays));
            }
            if(Has("location"))p.MetLocation=(ushort)values["location"];
            if(Has("met"))p.MetLevel=(byte)values["met"];
            if(Has("time"))second.MetTimeOfDay=values["time"];
            if(Has("otGender"))p.OriginalTrainerGender=(byte)values["otGender"];
        }
        if(p is PK5 five)
        {
            if(Has("nature"))five.Nature=(Nature)values["nature"];
            if(Has("hidden"))
            {
                if(Has("species"))throw new ArgumentException("Review the new species before changing its ability.");
                five.RefreshAbility(values["hidden"]==1?2:five.PIDAbility);
            }
            if(five.HiddenAbility && five.PersonalInfo.GetAbilityAtIndex(2)==0)
                throw new ArgumentException("This species has no hidden ability.");
        }
        if(p is PK6 or PK7)
        {
            if(Has("nature"))p.Nature=(Nature)values["nature"];
            if(Has("ability"))
            {
                if(Has("species"))throw new ArgumentException("Review the new species before changing its ability.");
                p.RefreshAbility(values["ability"]);
            }
            if(p.Ability==0)throw new ArgumentException("This ability slot is unavailable.");
        }
        if(Has("ev0"))p.EV_HP=values["ev0"];
        if(Has("ev1"))p.EV_ATK=values["ev1"];
        if(Has("ev2"))p.EV_DEF=values["ev2"];
        if(Has("ev3"))p.EV_SPE=values["ev3"];
        if(Has("ev4"))p.EV_SPA=values["ev4"];
        if(p is PK3 or PK4 or PK5 or PK6 or PK7)
        {
            if(Has("sid"))p.SID16=(ushort)values["sid"];
            if(Has("friendship"))p.CurrentFriendship=(byte)values["friendship"];
            if(Has("item"))p.HeldItem=values["item"];
            if(Has("location"))p.MetLocation=(ushort)values["location"];
            if(Has("met"))p.MetLevel=(byte)values["met"];
            if(Has("otGender"))p.OriginalTrainerGender=(byte)values["otGender"];
            if(Has("dv0"))p.IV_HP=values["dv0"];
            if(Has("dv5"))p.IV_SPD=values["dv5"];
            if(Has("ev5"))p.EV_SPD=values["ev5"];
            if(Training(p).Sum(t=>t.Experience)>510)throw new ArgumentException("Total EVs cannot exceed 510.");
        }
        if(Has("dv1"))p.IV_ATK=values["dv1"];
        if(Has("dv2"))p.IV_DEF=values["dv2"];
        if(Has("dv3"))p.IV_SPE=values["dv3"];
        if(Has("dv4"))p.IV_SPA=values["dv4"];
        if(Has("shiny") || Has("gender") || Has("form"))ResolveDVs(p,values);
        if(values.Keys.Any(k=>k.StartsWith("move") || k.StartsWith("pp") || k.StartsWith("up")))
            EditMoves(p,values);
        bool stats=Has("nature") || values.Keys.Any(k=>k is "level" or "exp" or "species" or "shiny" or "form" or "gender" ||
            k.StartsWith("dv") || k.StartsWith("ev"));
        if(stats && p is PK3 && p.Species==386 && raw.Length==100)
            throw new InvalidOperationException("Edit Deoxys stats in PC storage because its party stats vary by game.");
        if(stats)
        {
            p.ResetPartyStats();
            p.Status_Condition=original.Status_Condition;
            p.Stat_HPCurrent=Math.Min(original.Stat_HPCurrent,p.Stat_HPMax);
            if(p is PK1 one)one.Stat_LevelBox=p.CurrentLevel;
        }
        if(Has("status"))p.Status_Condition=values["status"];
        if(Has("hp"))
        {
            if(values["hp"]>p.GetStats(p.PersonalInfo)[0])throw new ArgumentException("Current HP exceeds maximum HP.");
            p.Stat_HPCurrent=values["hp"];
        }
        if(p is PK7 alola)CheckSeventh(new SAV7USUM(),alola);
        if(p is PK6 kalos)CheckSixth(new SAV6AO(),kalos);
        if(p is PK5 unova && (Has("species") || Has("item")))CheckFifth(new SAV5B2W2(),unova);
        if(p is PK4 fourth && (Has("species") || Has("item")))
            CheckFourthForm(new SAV4HGSS(),fourth);
        var data=Encode(format,p,raw.Length);
        var check=Decode(format,data);
        if(!data.SequenceEqual(Encode(format,check,raw.Length)) || check.Species!=p.Species || check.Nickname!=p.Nickname ||
            check.OriginalTrainerName!=p.OriginalTrainerName)throw new InvalidDataException("The changes could not be stored exactly.");
        return data;
    }

    static void ResolveDVs(PKM p,Dictionary<string,int> values)
    {
        if(values.ContainsKey("form") && p.Species!=201)
            throw new ArgumentException("Only Unown has letters.");
        var old=Training(p);
        int best=int.MaxValue;
        ushort? match=null;
        void Set(ushort dv){if(p is PK1 k)k.DV16=dv;else ((PK2)p).DV16=dv;}
        int mask=0;
        for(int i=1;i<=4;i++)if(values.ContainsKey($"dv{i}"))mask|=15<<(16-4*i);
        int fixedBits=mask & (p is PK1 one?one.DV16:((PK2)p).DV16);
        for(int dv=0;dv<=ushort.MaxValue;dv++)
        {
            if((dv & mask)!=fixedBits)continue;
            Set((ushort)dv);
            if(values.TryGetValue("shiny",out int shiny) && p.IsShiny!=(shiny==1) ||
               values.TryGetValue("gender",out int gender) && p.Gender!=gender ||
               values.TryGetValue("form",out int form) && p.Form!=form)continue;
            int score=0;
            for(int i=1;i<=4;i++)score+=Math.Abs(old[i].DV-((dv>>(16-4*i))&15));
            if(score>=best)continue;
            best=score;
            match=(ushort)dv;
        }
        if(!match.HasValue)throw new ArgumentException("The selected DVs, color, gender and form cannot occur together.");
        Set(match.Value);
    }

    static void EditMoves(PKM p,Dictionary<string,int> values)
    {
        var pp=PPValues(p);
        var ups=Boosts(p);
        var used=new HashSet<ushort>();
        for(int i=0;i<4;i++)
        {
            var move=(ushort)values.GetValueOrDefault($"move{i}",p.GetMove(i));
            if(move==0 && i==0 || move!=0 && (!used.Add(move) || used.Count!=i+1))
                throw new ArgumentException("Start at the first move. Avoid gaps and repeated moves.");
            bool changed=move!=p.GetMove(i);
            if(changed)p.SetMove(i,move);
            ups[i]=values.GetValueOrDefault($"up{i}",changed?0:ups[i]);
            int max=move==0?0:Math.Min(63,p.GetMovePP(move,ups[i]));
            pp[i]=values.GetValueOrDefault($"pp{i}",changed?max:Math.Min(pp[i],max));
            if(pp[i]>max || move==0 && ups[i]!=0)throw new ArgumentException($"Check move {i+1}. Maximum PP is {max}.");
        }
        (p.Move1_PPUps,p.Move2_PPUps,p.Move3_PPUps,p.Move4_PPUps)=(ups[0],ups[1],ups[2],ups[3]);
        (p.Move1_PP,p.Move2_PP,p.Move3_PP,p.Move4_PP)=(pp[0],pp[1],pp[2],pp[3]);
    }

    public RepairResult CompareEdit(string format,byte[] baseline,byte[] result)
    {
        var original=Decode(format,baseline.ToArray());
        var next=Decode(format,result.ToArray());
        var changes=Differences(original,next);
        var after=Recheck(format,result);
        if(after.Status==LegalityStatus.Unavailable)throw new InvalidDataException(after.FirstIssue);
        return new(changes.Count==0?RepairOutcome.NoChanges:RepairOutcome.Success,"Review changes.",
            CheckLegality(format,baseline),after,changes,result.ToArray(),Describe(next));
    }
}
