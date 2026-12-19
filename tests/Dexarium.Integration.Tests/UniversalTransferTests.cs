using Dexarium.Application;
using Dexarium.Domain;
using Dexarium.Engine;
using Dexarium.SaveAdapters;
using PKHeX.Core;
using Dexarium.Presentation;

public partial class UniversalTransferTests : IDisposable
{
    sealed class FaultStore(IArchive inner):IArchive
    {
        public bool Fail {get;set;}
        public Collection Open(string path)=>inner.Open(path);
        public void Publish(string path,Collection value,string? hash){
            if(Fail)throw new IOException("Synthetic publication failure");
            inner.Publish(path,value,hash);
        }
    }
    readonly string folder=Directory.CreateTempSubdirectory().FullName;
    readonly PkhexEngine engine=new();
    readonly FaultStore store=new(Fixture.Store);
    readonly Library library;
    readonly Guid box;
    public UniversalTransferTests(){
        library=new(store,new GameBoy(engine,Registry.Default),engine);
        library.Open(Path.Combine(folder,"universal.dexarium"),true);
        box=library.CreateBox("Universal tests");
    }
    public void Dispose()=>Directory.Delete(folder,true);
    Guid Import(int generation,Action<PKM>? customize=null){
        var (title,bytes)=generation switch {
            1=>("Red",Fixture.Make()),
            2=>("Crystal",TransferTests.Second(true)),
            3=>("Emerald",GenerationThreeTests.Make("Emerald")),
            4=>("Platinum",GenerationFourTests.Make("Platinum",species:25)),
            5=>("White 2",GenerationFiveTests.Make("White 2",species:25)),
            6=>("Omega Ruby",GenerationSixTests.Make(GameVersion.OR,species:25)),
            _=>("Ultra Moon",GenerationSevenTests.Make(GameVersion.UM,species:25))};
        {
            var slot=engine.Analyze(bytes).Pokemon.First(p=>p.Box>0);
            Assert.True(SaveUtil.TryGetSaveFile(bytes.ToArray(),out var parsed));
            var pokemon=parsed.GetBoxSlotAtIndex(slot.Box-1,slot.Slot-1);
            // These preservation tests need an ordinary move shared by all games,
            // rather than the old synthetic Pikachu-with-Tackle fixture.
            if(pokemon.Species==25){pokemon.Move1=(ushort)Move.ThunderWave;pokemon.Move1_PP=20;pokemon.Move1_PPUps=0;}
            customize?.Invoke(pokemon);
            parsed.SetBoxSlotAtIndex(pokemon,slot.Box-1,slot.Slot-1);
            bytes=parsed.Write().ToArray();
        }
        var path=Path.Combine(folder,title+".sav");File.WriteAllBytes(path,bytes);
        library.Import(path);
        if(library.Conflict!=null)library.KeepBoth();
        var save=library.Current!.Saves.Last();library.Label(save,title);return save.Info.Id;
    }
    Guid Deposit(Guid save){
        var id=library.WorkingSource(save).First(c=>c.Source!.Box>0).Capture!.Value;
        library.MoveFromSave([id],box);return id;
    }
    public static IEnumerable<object[]> GameContexts(){
        string[][] games=[["Red","Blue","Yellow"],["Gold","Silver","Crystal"],
            ["Ruby","Sapphire","Emerald","FireRed","LeafGreen"],["Diamond","Pearl","Platinum","HeartGold","SoulSilver"],
            ["Black","White","Black 2","White 2"],["X","Y","Omega Ruby","Alpha Sapphire"],["Sun","Moon","Ultra Sun","Ultra Moon"]];
        return games.SelectMany((titles,index)=>titles.Select(title=>new object[]{index+1,title}));
    }

    [Theory]
    [MemberData(nameof(GameContexts))]
    public void EveryRegisteredGameContextAcceptsAndReturnsRepresentativePokemon(int generation,string title)
    {
        byte[] bytes=generation switch {
            1=>Fixture.Make(),2=>TransferTests.Second(title=="Crystal"),3=>GenerationThreeTests.Make(title),
            4=>GenerationFourTests.Make(title,species:25),5=>GenerationFiveTests.Make(title,species:25),
            6=>GenerationSixTests.Make(title switch {"X"=>GameVersion.X,"Y"=>GameVersion.Y,"Omega Ruby"=>GameVersion.OR,_=>GameVersion.AS},species:25),
            _=>GenerationSevenTests.Make(title switch {"Sun"=>GameVersion.SN,"Moon"=>GameVersion.MN,"Ultra Sun"=>GameVersion.US,_=>GameVersion.UM},species:25)};
        if(title=="Yellow"){bytes[0x29C3]=84;Fixture.Checksum(bytes);}
        var file=Path.Combine(folder,"context.sav");File.WriteAllBytes(file,bytes);
        library.Import(file);if(library.Conflict!=null)library.KeepBoth();
        var contextSave=library.Current!.Saves.Last();library.Label(contextSave,title);
        var anchor=Import(7);var member=Deposit(anchor);
        var original=library.Bank.Representations.Single(r=>r.PokemonId==member && r.Kind=="Original");
        var plan=library.PreviewTransfer(member,contextSave.Info.Id,1,universal:true);
        Assert.True(plan.Compatible,plan.Blocked);library.Transfer(plan,acceptUniversal:true);
        library.MoveFromSave([member],box);
        var back=library.PreviewTransfer(member,anchor,original.Source!.Box,returning:true,universal:true);
        Assert.True(back.Compatible,back.Blocked);library.Transfer(back,acceptUniversal:true);
        var restored=library.Bank.Representations.Single(r=>r.Id==library.Bank.Pokemon.Single(p=>p.Id==member).Preferred);
        Assert.Equal(library.Bank.Binaries[original.Sha256],library.Bank.Binaries[restored.Sha256]);
        Assert.Equal(bytes,library.Current.Saves.Single(s=>s.Info.Id==contextSave.Info.Id).Bytes);
    }

    public static IEnumerable<object[]> GenerationPairs()=>Enumerable.Range(1,7)
        .SelectMany(from=>Enumerable.Range(1,7).Select(to=>new object[]{from,to}));
    [Theory]
    [MemberData(nameof(GenerationPairs))]
    public void CustomProjectionPreservesOriginalsAndPreviewIsReadOnly(int from,int to)
    {
        var source=Import(from);var destination=Import(to);var member=Deposit(source);
        var before=File.ReadAllBytes(library.PathName!);
        var originals=library.Current!.AllSaves.ToDictionary(s=>s.Info.Id,s=>s.Bytes.ToArray());
        int count=library.Analyze(library.Current.Saves.Single(s=>s.Info.Id==destination)).Pokemon.Length;
        var plan=library.PreviewTransfer(member,destination,1,universal:true);
        Assert.True(plan.Compatible,plan.Blocked);
        Assert.True(plan.Universal);
        Assert.Contains("not an official transfer",plan.Warning);
        Assert.Contains("exported Pokémon alone",plan.Warning);
        Assert.Equal(before,File.ReadAllBytes(library.PathName!));
        Assert.Throws<InvalidOperationException>(()=>library.Transfer(plan));
        Assert.Equal(before,File.ReadAllBytes(library.PathName!));
        library.Transfer(plan,acceptUniversal:true);
        library.Open(library.PathName!,false);
        var rep=library.Bank.Representations.Single(r=>r.Id==library.Bank.Pokemon.Single(p=>p.Id==member).Preferred);
        var record=UniversalPreservation.Read(rep)!;
        Assert.Equal(member,record.Pokemon);
        Assert.Equal(from,record.From.Generation);
        Assert.Equal(to,record.To.Generation);
        Assert.All(library.Current!.AllSaves,s=>Assert.Equal(originals[s.Info.Id],s.Bytes));
        Assert.Equal(record.Trainer.Tid,int.Parse(rep.Attributes.TrainerId!));
        Assert.Equal(count+1,library.Analyze(library.Current.Saves.Single(s=>s.Info.Id==destination)).Pokemon.Length);
    }

    [Theory]
    [InlineData(3,7)] [InlineData(7,3)] [InlineData(4,6)] [InlineData(6,4)] [InlineData(5,7)] [InlineData(7,5)]
    public void CustomRoundTripRestoresStoredOriginal(int from,int to)
    {
        var source=Import(from);var destination=Import(to);var member=Deposit(source);
        var original=library.Bank.Representations.Single(r=>r.PokemonId==member && r.Kind=="Original");
        var first=library.PreviewTransfer(member,destination,1,universal:true);
        Assert.True(first.Compatible,first.Blocked);library.Transfer(first,acceptUniversal:true);
        library.MoveFromSave([member],box);
        var back=library.PreviewTransfer(member,source,original.Source!.Box,returning:true,universal:true);
        Assert.True(back.Compatible,back.Blocked);library.Transfer(back,acceptUniversal:true);
        library.Open(library.PathName!,false);
        var last=library.Bank.Representations.Single(r=>r.Id==library.Bank.Pokemon.Single(p=>p.Id==member).Preferred);
        Assert.Equal(library.Bank.Binaries[original.Sha256],library.Bank.Binaries[last.Sha256]);
    }

    [Theory]
    [InlineData(1,7)] [InlineData(7,2)] [InlineData(2,7)] [InlineData(7,1)]
    [InlineData(1,2)] [InlineData(2,1)] [InlineData(2,3)] [InlineData(3,2)]
    public void OlderGenerationBridgePreservesEvidenceAndReturnsExactly(int from,int to)
    {
        var source=Import(from);var destination=Import(to);var member=Deposit(source);
        var original=library.Bank.Representations.Single(r=>r.PokemonId==member && r.Kind=="Original");
        var first=library.PreviewTransfer(member,destination,1,universal:true);
        Assert.True(first.Compatible,first.Blocked);
        library.Transfer(first,acceptUniversal:true);
        var converted=library.Bank.Representations.Single(r=>r.Id==library.Bank.Pokemon.Single(p=>p.Id==member).Preferred);
        var evidence=UniversalPreservation.Read(converted)!;
        if(from<=2)Assert.Null(evidence.Trainer.Sid);
        if(from<=2 && to>=3)Assert.Contains(evidence.Fields,f=>f.Key=="SID16" && f.Origin=="Generated" && !f.Before.Present);
        library.MoveFromSave([member],box);
        var back=library.PreviewTransfer(member,source,original.Source!.Box,returning:true,universal:true);
        Assert.True(back.Compatible,back.Blocked);
        library.Transfer(back,acceptUniversal:true);
        library.Open(library.PathName!,false);
        var restored=library.Bank.Representations.Single(r=>r.Id==library.Bank.Pokemon.Single(p=>p.Id==member).Preferred);
        Assert.Equal(library.Bank.Binaries[original.Sha256],library.Bank.Binaries[restored.Sha256]);
    }

    [Theory]
    [InlineData("current",false)] [InlineData("earlier",false)] [InlineData("current",true)]
    public void IntermediateNicknameRequiresAnExplicitChoice(string choice,bool extraHop)
    {
        var source=Import(3);var destination=Import(7);var member=Deposit(source);
        var original=library.Bank.Representations.Single(r=>r.PokemonId==member && r.Kind=="Original");
        var first=library.PreviewTransfer(member,destination,1,universal:true);
        Assert.True(first.Compatible,first.Blocked);library.Transfer(first,acceptUniversal:true);
        library.MoveFromSave([member],box);
        library.AcceptEdit(library.PreviewEdit(library.EditBank(member),new Dictionary<string,string>{{"nickname","EDIT"}}));
        if(extraHop){
            var middle=Import(2);
            var hop=library.PreviewTransfer(member,middle,1,universal:true);
            Assert.True(hop.Compatible,hop.Blocked);library.Transfer(hop,acceptUniversal:true);
            library.MoveFromSave([member],box);
        }
        var before=File.ReadAllBytes(library.PathName!);
        var blocked=library.PreviewTransfer(member,source,original.Source!.Box,returning:true,universal:true);
        Assert.False(blocked.Compatible);
        Assert.Contains(blocked.Decisions,d=>d.Key=="Nickname");
        Assert.Equal(before,File.ReadAllBytes(library.PathName!));
        var choices=blocked.Decisions.ToDictionary(d=>d.Key,_=>choice);
        var reviewed=library.PreviewTransfer(member,source,original.Source.Box,returning:true,universal:true,universalDecisions:choices);
        Assert.True(reviewed.Compatible,reviewed.Blocked);
        Assert.False(UniversalText.CanConfirm(reviewed,false));
        Assert.True(UniversalText.CanConfirm(reviewed,true));
        library.Transfer(reviewed,acceptUniversal:true);
        var rep=library.Bank.Representations.Single(r=>r.Id==library.Bank.Pokemon.Single(p=>p.Id==member).Preferred);
        Assert.Equal(choice=="current"?"EDIT":original.Attributes.Nickname,rep.Attributes.Nickname);
        Assert.Contains(library.Bank.Representations,r=>r.Kind=="Edited" && r.Attributes.Nickname=="EDIT");
        Assert.Equal(choice,UniversalPreservation.Read(rep)!.To.Additional!["restorationChoices"].GetProperty("Nickname").GetString());
    }

    [Fact]
    public void PreviewExplainsSyntheticHistoryAndUsesRealSaveOwnerMetadata()
    {
        var source=Import(7);var destination=Import(3);var member=Deposit(source);
        var plan=library.PreviewTransfer(member,destination,1,universal:true);
        Assert.True(plan.Compatible,plan.Blocked);
        foreach(var text in new[]{"true origin is Ultra Moon","Emerald as a synthetic origin","Fateful Encounter",
            "not a real capture history","official Pokémon legality","exported Pokémon alone","Cancelling leaves"})
            Assert.Contains(text,plan.Warning);
        Assert.DoesNotContain("no recorded location (0)",plan.Warning);
        library.Transfer(plan,acceptUniversal:true);
        var rep=library.Bank.Representations.Single(r=>r.Id==library.Bank.Pokemon.Single(p=>p.Id==member).Preferred);
        var record=UniversalPreservation.Read(rep)!;
        Assert.Equal("RED",record.Trainer.Name);
        var owner=record.To.Additional!["saveOwner"];
        Assert.Equal("TRAINER",owner.GetProperty("Name").GetString());
        Assert.Equal(445,owner.GetProperty("Sid").GetInt32());
        Assert.Equal(0,record.Trainer.Sid);
    }

    [Fact]
    public void FailedCommitRollsBackBankDestinationAndPreservationRecords()
    {
        var source=Import(7);var destination=Import(3);var member=Deposit(source);
        var plan=library.PreviewTransfer(member,destination,1,universal:true);
        Assert.True(plan.Compatible,plan.Blocked);
        var before=File.ReadAllBytes(library.PathName!);
        var baseline=library.Current;
        var previous=File.ReadAllBytes(library.PathName!.Replace(".dexarium",".previous.dexarium"));
        store.Fail=true;
        Assert.Throws<IOException>(()=>library.Transfer(plan,acceptUniversal:true));
        Assert.Same(baseline,library.Current);
        Assert.Equal("Bank",library.Bank.Current(member).Kind);
        Assert.DoesNotContain(library.Bank.Representations,UniversalPreservation.HasRecord);
        Assert.Equal(before,File.ReadAllBytes(library.PathName!));
        Assert.Equal(previous,File.ReadAllBytes(library.PathName!.Replace(".dexarium",".previous.dexarium")));
    }

    static void Shiny(PKM p){
        if(p.Format<=2){(p.IV_ATK,p.IV_DEF,p.IV_SPE,p.IV_SPA)=(2,10,10,10);}
        else{
            p.PID=(uint)(p.TID16^p.SID16);
            if(p is not PK3)p.Gender=EntityGender.GetFromPIDAndRatio(p.PID,p.PersonalInfo.Gender);
        }
        Assert.True(p.IsShiny);
    }

    [Theory]
    [InlineData(1,7)] [InlineData(7,2)] [InlineData(2,3)] [InlineData(3,7)]
    [InlineData(7,3)] [InlineData(4,7)] [InlineData(7,4)] [InlineData(5,7)] [InlineData(7,5)]
    public void ShinyColorAndOriginalBytesSurviveBothDirections(int from,int to)
    {
        var source=Import(from,Shiny);var destination=Import(to);var member=Deposit(source);
        var original=library.Bank.Representations.Single(r=>r.PokemonId==member && r.Kind=="Original");
        Assert.True(original.Attributes.Shiny);
        var first=library.PreviewTransfer(member,destination,1,universal:true);
        Assert.True(first.Compatible,first.Blocked);library.Transfer(first,acceptUniversal:true);
        Assert.True(library.Bank.Representations.Single(r=>r.Id==library.Bank.Pokemon.Single(p=>p.Id==member).Preferred).Attributes.Shiny);
        library.MoveFromSave([member],box);
        var back=library.PreviewTransfer(member,source,original.Source!.Box,returning:true,universal:true);
        Assert.True(back.Compatible,back.Blocked);library.Transfer(back,acceptUniversal:true);
        var restored=library.Bank.Representations.Single(r=>r.Id==library.Bank.Pokemon.Single(p=>p.Id==member).Preferred);
        Assert.Equal(library.Bank.Binaries[original.Sha256],library.Bank.Binaries[restored.Sha256]);
    }

    [Fact]
    public void ChangedShinyThresholdDoesNotTurnAnOrdinaryPokemonShiny()
    {
        var source=Import(3,p=>{p.PID=(uint)(p.TID16^p.SID16^10);Assert.False(p.IsShiny);});
        var destination=Import(7);var member=Deposit(source);
        var plan=library.PreviewTransfer(member,destination,1,universal:true);
        Assert.True(plan.Compatible,plan.Blocked);
        Assert.Contains(plan.Changes,f=>f.Key=="PID" && f.Origin=="Generated");
        library.Transfer(plan,acceptUniversal:true);
        Assert.False(library.Bank.Representations.Single(r=>r.Id==library.Bank.Pokemon.Single(p=>p.Id==member).Preferred).Attributes.Shiny);
    }

    [Fact]
    public void ImpossibleFemaleShinyDvCombinationIsBlocked()
    {
        var source=Import(7,p=>{p.Species=1;Shiny(p);p.Gender=1;});
        var destination=Import(2);var member=Deposit(source);
        var before=File.ReadAllBytes(library.PathName!);
        var plan=library.PreviewTransfer(member,destination,1,universal:true);
        Assert.False(plan.Compatible);
        Assert.Contains("cannot keep",plan.Blocked);
        Assert.Equal(before,File.ReadAllBytes(library.PathName!));
    }

    [Theory]
    [InlineData(650,0)] [InlineData(25,1)]
    public void UnavailableSpeciesAndDifferentMeaningFormsNeverSubstitute(ushort species,byte form)
    {
        int from=species==25?6:7;
        var source=Import(from,p=>{p.Species=species;p.Form=form;});
        var destination=Import(species==25?7:2);var member=Deposit(source);
        var before=File.ReadAllBytes(library.PathName!);
        var plan=library.PreviewTransfer(member,destination,1,universal:true);
        Assert.False(plan.Compatible);
        Assert.Equal(before,File.ReadAllBytes(library.PathName!));
        Assert.Equal("Bank",library.Bank.Current(member).Kind);
    }

    [Fact]
    public void LegacyTrainingIsBoundedAndOriginalFiveValuesRemainRecoverable()
    {
        var source=Import(2,p=>{p.EV_HP=p.EV_ATK=p.EV_DEF=p.EV_SPE=p.EV_SPA=65535;});
        var destination=Import(7);var member=Deposit(source);
        var original=library.Bank.Representations.Single(r=>r.PokemonId==member && r.Kind=="Original");
        var before=library.Bank.Binaries[original.Sha256].ToArray();
        var plan=library.PreviewTransfer(member,destination,1,universal:true);
        Assert.True(plan.Compatible,plan.Blocked);library.Transfer(plan,acceptUniversal:true);
        var converted=library.Bank.Representations.Single(r=>r.Id==library.Bank.Pokemon.Single(p=>p.Id==member).Preferred);
        var training=engine.Training(converted.Format.Id,library.Bank.Binaries[converted.Sha256]);
        Assert.All(training,t=>Assert.InRange(t.Experience,0,252));
        Assert.True(training.Sum(t=>t.Experience)<=510);
        Assert.All(training,t=>Assert.Equal(1,t.DV%2));
        Assert.Equal(before,library.Bank.Binaries[original.Sha256]);
    }

    [Fact]
    public void OlderHopDoesNotRegenerateKnownTrainerOrRichTrainingValues()
    {
        var source=Import(3,p=>{p.SID16=4321;p.IV_ATK=30;p.IV_SPA=1;p.IV_SPD=29;});
        var older=Import(2);var destination=Import(6);var member=Deposit(source);
        var first=library.PreviewTransfer(member,older,1,universal:true);
        Assert.True(first.Compatible,first.Blocked);library.Transfer(first,acceptUniversal:true);
        library.MoveFromSave([member],box);
        var next=library.PreviewTransfer(member,destination,1,universal:true);
        Assert.True(next.Compatible,next.Blocked);library.Transfer(next,acceptUniversal:true);
        var rep=library.Bank.Representations.Single(r=>r.Id==library.Bank.Pokemon.Single(p=>p.Id==member).Preferred);
        var raw=engine.ExportSixth(rep.Format.Id,library.Bank.Binaries[rep.Sha256],false);
        var pokemon=new PK6(raw);
        Assert.Equal(4321,pokemon.SID16);
        Assert.Equal(30,pokemon.IV_ATK);
        Assert.Equal(1,pokemon.IV_SPA);
        Assert.Equal(29,pokemon.IV_SPD);
        Assert.Equal(GameVersion.E,pokemon.Version);
        var record=UniversalPreservation.Read(rep)!;
        Assert.Equal(4321,record.Trainer.Sid);
        Assert.Contains(record.Fields,f=>f.Key=="SID16" && f.Origin=="Source");
        Assert.True(record.To.Additional!.ContainsKey("recoveredRepresentation"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void GuidedKadabraChoicesPreserveAndRestoreMovesOrRollBackFailedWrite(bool fail)
    {
        var source=Import(7,p=>{
            p.Species=64;p.CurrentLevel=40;
            p.Move1=(ushort)Move.Psyshock;p.Move2=(ushort)Move.DazzlingGleam;
            p.Move3=(ushort)Move.Psychic;p.Move4=(ushort)Move.Recover;
            p.Move1_PPUps=3;p.Move2_PPUps=2;p.Move3_PPUps=2;p.Move4_PPUps=1;
            p.Move1_PP=13;p.Move2_PP=9;p.Move3_PP=8;p.Move4_PP=10;
        });
        var destination=Import(1);var member=Deposit(source);
        var original=library.Bank.Representations.Single(r=>r.PokemonId==member && r.Kind=="Original");
        var originalBytes=library.Bank.Binaries[original.Sha256].ToArray();
        var originals=library.Current!.AllSaves.ToDictionary(s=>s.Info.Id,s=>s.Bytes.ToArray());
        var before=File.ReadAllBytes(library.PathName!);
        var pending=library.PreviewTransfer(member,destination,1,universal:true);
        Assert.False(pending.Compatible);
        Assert.Equal(["Psyshock","Dazzling Gleam"],pending.Moves.Where(m=>!m.Resolved).Select(m=>m.Name));
        Assert.Equal(before,File.ReadAllBytes(library.PathName!)); // Preview, cancellation and partial choices never publish.
        Assert.Throws<InvalidOperationException>(()=>library.Transfer(pending,true));
        var choices=new Dictionary<string,string>{{"move.1",((ushort)Move.Psybeam).ToString()}};
        Assert.False(library.PreviewTransfer(member,destination,1,universal:true,universalDecisions:choices).Compatible);
        choices["move.2"]=((ushort)Move.Reflect).ToString();
        var plan=library.PreviewTransfer(member,destination,1,universal:true,universalDecisions:choices);
        Assert.True(plan.Compatible,plan.Blocked);
        Assert.All(plan.Moves,m=>Assert.True(m.Resolved));
        Assert.Contains("Psyshock → Psybeam",plan.Warning);
        Assert.Contains("Dazzling Gleam → Reflect",plan.Warning);
        Assert.Equal(before,File.ReadAllBytes(library.PathName!));
        if(fail){
            var baseline=library.Current;store.Fail=true;
            Assert.Throws<IOException>(()=>library.Transfer(plan,true));
            Assert.Same(baseline,library.Current);
            Assert.Equal("Bank",library.Bank.Current(member).Kind);
            Assert.DoesNotContain(library.Bank.Representations,UniversalPreservation.HasRecord);
            Assert.Equal(before,File.ReadAllBytes(library.PathName!));
        }else{
            library.Transfer(plan,true);
            var rep=library.Bank.Representations.Single(r=>r.Id==library.Bank.Pokemon.Single(p=>p.Id==member).Preferred);
            var record=UniversalPreservation.Read(rep)!;
            Assert.Equal("Psyshock",record.To.Additional!["moveResolution"].GetProperty("reviews")[0].GetProperty("Name").GetString());
            Assert.Contains(record.Fields,f=>f.Key=="Move1" && f.Before.Value!.Value.GetInt32()==(ushort)Move.Psyshock && f.After.Value!.Value.GetInt32()==(ushort)Move.Psybeam);
            var save=library.Current!.Saves.Single(s=>s.Info.Id==destination);
            Assert.True(SaveUtil.TryGetSaveFile(save.WorkingBytes!,out var parsed));
            var inserted=parsed.GetBoxSlotAtIndex(0,(plan.Target.FirstFree??plan.Target.Used+1)-1);
            Assert.Equal((ushort)Move.Psybeam,inserted.Move1);Assert.Equal(0,inserted.Move1_PPUps);
            Assert.Equal(inserted.GetMovePP(inserted.Move1,0),inserted.Move1_PP);
            Assert.Equal((ushort)Move.Psychic,inserted.Move3);Assert.Equal(8,inserted.Move3_PP);Assert.Equal(2,inserted.Move3_PPUps);
            library.MoveFromSave([member],box);
            var back=library.PreviewTransfer(member,source,original.Source!.Box,returning:true,universal:true);
            Assert.True(back.Compatible,back.Blocked);library.Transfer(back,true);
            var restored=library.Bank.Representations.Single(r=>r.Id==library.Bank.Pokemon.Single(p=>p.Id==member).Preferred);
            Assert.Equal(originalBytes,library.Bank.Binaries[restored.Sha256]);
            library.Close();library.Open(Path.Combine(folder,"universal.dexarium"),false); // Preservation survives reopening.
        }
        Assert.Equal(originalBytes,library.Bank.Binaries[original.Sha256]);
        foreach(var save in library.Current!.AllSaves)Assert.Equal(originals[save.Info.Id],save.Bytes);
    }

    [Theory]
    [InlineData("current",(ushort)Move.Thunderbolt)]
    [InlineData("earlier",(ushort)Move.ThunderWave)]
    public void LaterMoveAndPPEditsRequireExplicitReturnChoices(string choice,ushort expected)
    {
        var source=Import(7,p=>p.CurrentLevel=50);var destination=Import(1);var member=Deposit(source);
        var original=library.Bank.Representations.Single(r=>r.PokemonId==member && r.Kind=="Original");
        var first=library.PreviewTransfer(member,destination,1,universal:true);
        Assert.True(first.Compatible,first.Blocked);library.Transfer(first,true);
        library.MoveFromSave([member],box);
        library.AcceptEdit(library.PreviewEdit(library.EditBank(member),new Dictionary<string,string>{
            {"move0",((ushort)Move.Thunderbolt).ToString()},{"pp0","5"},{"up0","1"}}));
        var pending=library.PreviewTransfer(member,source,original.Source!.Box,returning:true,universal:true);
        Assert.False(pending.Compatible);Assert.Contains(pending.Decisions,d=>d.Key=="Move1");
        var choices=pending.Decisions.ToDictionary(d=>d.Key,_=>choice);
        var plan=library.PreviewTransfer(member,source,original.Source.Box,returning:true,universal:true,universalDecisions:choices);
        Assert.True(plan.Compatible,plan.Blocked);library.Transfer(plan,true);
        var rep=library.Bank.Representations.Single(r=>r.Id==library.Bank.Pokemon.Single(p=>p.Id==member).Preferred);
        var raw=engine.ExportSeventh(rep.Format.Id,library.Bank.Binaries[rep.Sha256],false);
        var p=new PK7(raw);
        Assert.Equal(expected,p.Move1);
        Assert.Equal(choice=="current"?5:20,p.Move1_PP);
        Assert.Equal(choice=="current"?1:0,p.Move1_PPUps);
        Assert.Equal(1,library.Bank.Representations.Count(r=>r.PokemonId==member && r.Kind=="Edited"));
        Assert.Equal(choice,UniversalPreservation.Read(rep)!.To.Additional!["restorationChoices"].GetProperty("Move1").GetString());
    }

    [Fact]
    public void ExplicitEmptyChoiceCompactsRemainingMovesTogetherWithTheirPP()
    {
        var source=Import(7,p=>{
            p.Species=129;p.CurrentLevel=5;p.Move1=(ushort)Move.Psyshock;p.Move2=(ushort)Move.Splash;
            p.Move1_PP=9;p.Move2_PPUps=2;p.Move2_PP=30;
        });
        var destination=Import(1);var member=Deposit(source);
        var pending=library.PreviewTransfer(member,destination,1,universal:true);
        Assert.False(pending.Compatible);Assert.Empty(pending.Moves[0].Candidates);
        var plan=library.PreviewTransfer(member,destination,1,universal:true,universalDecisions:new Dictionary<string,string>{{"move.1","0"}});
        Assert.True(plan.Compatible,plan.Blocked);library.Transfer(plan,true);
        var save=library.Current!.Saves.Single(s=>s.Info.Id==destination);
        Assert.True(SaveUtil.TryGetSaveFile(save.WorkingBytes!,out var parsed));
        var inserted=parsed.GetBoxSlotAtIndex(0,(plan.Target.FirstFree??plan.Target.Used+1)-1);
        Assert.Equal((ushort)Move.Splash,inserted.Move1);Assert.Equal(30,inserted.Move1_PP);Assert.Equal(2,inserted.Move1_PPUps);
        Assert.Equal(0,inserted.Move2);Assert.Equal(0,inserted.Move2_PP);Assert.Equal(0,inserted.Move2_PPUps);
    }
}
