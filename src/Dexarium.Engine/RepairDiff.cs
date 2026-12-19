using Dexarium.Domain;
using PKHeX.Core;

namespace Dexarium.Engine;

public sealed partial class PkhexEngine
{
    IReadOnlyList<FieldChange> Differences(PKM a,PKM b)
    {
        var changes=new List<FieldChange>();
        void Compare(string field,object x,object y)
        {
            if(!Equals(x,y))changes.Add(new(field,x.ToString()!,y.ToString()!));
        }
        Compare("Species",SpeciesNameFor(a.Species.ToString()),SpeciesNameFor(b.Species.ToString()));
        Compare("Nickname",a.Nickname,b.Nickname);
        Compare("Trainer",a.OriginalTrainerName,b.OriginalTrainerName);
        Compare("Trainer ID",a.TID16,b.TID16);
        if(!a.NicknameTrash.SequenceEqual(b.NicknameTrash))Compare("Nickname bytes",Convert.ToHexString(a.NicknameTrash),Convert.ToHexString(b.NicknameTrash));
        if(!a.OriginalTrainerTrash.SequenceEqual(b.OriginalTrainerTrash))Compare("Trainer bytes",Convert.ToHexString(a.OriginalTrainerTrash),Convert.ToHexString(b.OriginalTrainerTrash));
        Compare("Level",a.CurrentLevel,b.CurrentLevel);
        Compare("Experience",a.EXP,b.EXP);
        Compare("Color",a.IsShiny?"Shiny":"Regular",b.IsShiny?"Shiny":"Regular");
        string Letter(PKM p)=>p.Species==201?((char)('A'+p.Form)).ToString():"Standard";
        Compare("Form",Letter(a),Letter(b));
        if(a is PK3 or PK4 or PK5 or PK6 or PK7)
        {
            if(a is PK6 or PK7)Compare("Nature",a.Nature,b.Nature);
            if(a is PK5 five && b is PK5 nextFive)
            {
                Compare("Nature",a.Nature,b.Nature);
                Compare("Hidden ability",five.HiddenAbility,nextFive.HiddenAbility);
            }
            if(a is PK4 or PK5 or PK6 or PK7)
            {
                Compare("Nickname set",a.IsNicknamed,b.IsNicknamed);
                Compare("Gender",Observe(a).Gender??"Genderless",Observe(b).Gender??"Genderless");
            }
            Compare("Secret ID",a.SID16,b.SID16);
            Compare("Held item",Observe(a).HeldItem??"None",Observe(b).HeldItem??"None");
            Compare("Friendship",a.CurrentFriendship,b.CurrentFriendship);
            Compare("Trainer gender",a.OriginalTrainerGender,b.OriginalTrainerGender);
            Compare("Met location",a.MetLocation,b.MetLocation);
            Compare("Met level",a.MetLevel,b.MetLevel);
            Compare("Ability",Observe(a).Ability??"",Observe(b).Ability??"");
        }
        if(a is PK1 first && b is PK1 next)
        {
            Compare("Catch rate",first.CatchRate,next.CatchRate);
            Compare("Box level",first.Stat_LevelBox,next.Stat_LevelBox);
            string TypeName(int i)=>FirstTypes.FirstOrDefault(t=>t.Value==i)?.Label??"Unknown";
            Compare("Type 1",TypeName(first.Type1),TypeName(next.Type1));
            Compare("Type 2",TypeName(first.Type2),TypeName(next.Type2));
        }
        if(a is PK2 second && b is PK2 other)
        {
            string Gender(int n)=>n switch {0=>"Male",1=>"Female",_=>"Genderless"};
            var strings=GameInfo.GetStrings("en");
            string Item(int i)=>i==0?"None":strings.GetItemStrings(EntityContext.Gen2).ElementAtOrDefault(i)??"Unknown";
            string Location(int i)=>strings.GetLocationNames(2,GameVersion.C,0)[i];
            string Time(int i)=>i switch {1=>"Morning",2=>"Day",3=>"Night",_=>"Unknown"};
            Compare("Gender",Gender(a.Gender),Gender(b.Gender));
            Compare("Held item",Item(a.HeldItem),Item(b.HeldItem));
            Compare("Friendship",a.CurrentFriendship,b.CurrentFriendship);
            Compare("Pokérus strain",second.PokerusStrain,other.PokerusStrain);
            Compare("Days contagious",second.PokerusDays,other.PokerusDays);
            Compare("Met location",Location(a.MetLocation),Location(b.MetLocation));
            Compare("Met level",a.MetLevel,b.MetLevel);
            Compare("Met time",Time(second.MetTimeOfDay),Time(other.MetTimeOfDay));
            Compare("Trainer gender",Gender(a.OriginalTrainerGender),Gender(b.OriginalTrainerGender));
        }
        string Name(ushort move)=>move==0?"Empty":MoveNameFor(move.ToString());
        for(int i=0;i<4;i++)Compare($"Move {i+1}",Name(a.Moves[i]),Name(b.Moves[i]));
        int[] PP(PKM p)=>[p.Move1_PP,p.Move2_PP,p.Move3_PP,p.Move4_PP];
        int[] Ups(PKM p)=>[p.Move1_PPUps,p.Move2_PPUps,p.Move3_PPUps,p.Move4_PPUps];
        for(int i=0;i<4;i++)
        {
            Compare($"PP {i+1}",PP(a)[i],PP(b)[i]);
            Compare($"PP Ups {i+1}",Ups(a)[i],Ups(b)[i]);
        }
        foreach(var pair in Training(a).Zip(Training(b)))
        {
            Compare(pair.First.Stat+(a is PK3 or PK4 or PK5 or PK6 or PK7?" IV":" DV"),pair.First.DV,pair.Second.DV);
            Compare(pair.First.Stat+(a is PK3 or PK4 or PK5 or PK6 or PK7?" EV":" exp."),pair.First.Experience,pair.Second.Experience);
        }
        // The second status byte in an international PK2 party record is reserved.
        if(a is PK2 pa && b is PK2 pb)
            Compare("Reserved party byte",PokeList2.WrapSingle(pa)[3+33],PokeList2.WrapSingle(pb)[3+33]);
        Compare("Party level",a.Stat_Level,b.Stat_Level);
        string Condition(int value)=>Conditions.FirstOrDefault(c=>c.Code==value).Name??"Unknown";
        Compare("Status",Condition(a.Status_Condition),Condition(b.Status_Condition));
        Compare("Current HP",a.Stat_HPCurrent,b.Stat_HPCurrent);
        Compare("Maximum HP",a.Stat_HPMax,b.Stat_HPMax);
        Compare("Attack",a.Stat_ATK,b.Stat_ATK);
        Compare("Defense",a.Stat_DEF,b.Stat_DEF);
        Compare("Speed",a.Stat_SPE,b.Stat_SPE);
        Compare("Special attack",a.Stat_SPA,b.Stat_SPA);
        if(a is PK2 or PK3 or PK4 or PK5 or PK6 or PK7)Compare("Special defense",a.Stat_SPD,b.Stat_SPD);
        return changes.AsReadOnly();
    }
}
