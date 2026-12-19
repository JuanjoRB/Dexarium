using Dexarium.Application;
using Dexarium.Completion;
using Dexarium.Domain;
using Dexarium.Engine;
using Dexarium.Presentation;
using Dexarium.SaveAdapters;
using Dexarium.SpriteCatalog;
using PKHeX.Core;

public class LivingDexTests:IDisposable
{
    readonly string dir=Directory.CreateTempSubdirectory().FullName;
    readonly PkhexEngine engine=new();
    readonly Library lib;
    readonly Workspace vm;
    public LivingDexTests()
    {
        lib=new(Fixture.Store,new GameBoy(engine,Registry.Default),engine);
        vm=new(lib,new Kanto(),new Catalog());
        vm.Open(Path.Combine(dir,"living.dexarium"),true);
    }
    public void Dispose()=>Directory.Delete(dir,true);

    [Fact]
    public void AwardsAndProgressCountIndependentMilestones()
    {
        var a=new Registration(1,Guid.NewGuid(),"Red","RED","red.sav");
        var b=new Registration(201,Guid.NewGuid(),"Gold","JO","gold.sav");
        Specimen[] copies=[new(201,"A",true,"A","One"),new(201,"A",false,"A","Two"),
            new(4,null,false,"Charmander","Three")];
        var dex=new LivingDex(engine.SpeciesList,copies,DexMode.National,[a,a,b]);
        var byNumber=dex.Filter().ToDictionary(e=>e.Species.Number);
        Assert.Equal(DexState.Unregistered,byNumber[2].State);
        Assert.Equal(DexState.Registered,byNumber[1].State);
        Assert.Equal(DexState.Collected,byNumber[201].State);
        Assert.Equal(DexState.Complete,byNumber[4].State);
        Assert.False(byNumber[4].Registered);
        Assert.Single(byNumber[1].Registrations);
        Assert.Equal(1,byNumber[201].FormsOwned);
        Assert.Equal(2,dex.Overall.Registered);
        Assert.Equal(2,dex.Overall.Owned);
        Assert.Equal(1,dex.Overall.Complete);
        Assert.Equal(4,Assert.Single(dex.Filter(ownership:Ownership.Living)).Species.Number);
        Assert.Equal(2,dex.Filter(ownership:Ownership.Registered).Length);
        Assert.Contains(byNumber[1],dex.Filter(1,Ownership.Missing));
        Assert.DoesNotContain(byNumber[4],dex.Filter(1,Ownership.Unregistered));
        Assert.Equal(0,dex.Progress.Single(g=>g.Generation==2).Complete);
    }

    [Fact]
    public void AllFormsEarnOneStarAndRegistrationNeverImpliesShiny()
    {
        var unown=engine.SpeciesList.Single(s=>s.Number==201);
        var copies=unown.Forms.Select(f=>new Specimen(201,f.Name,f.Index==0,"Letter","PC"));
        Registration[] registrations=[new(201,Guid.NewGuid(),"Crystal","JO","c.sav")];
        var forms=new LivingDex([unown],copies,DexMode.Forms,registrations);
        Assert.Equal(new DexProgress(2,28,28,1,1,1),Assert.Single(forms.Progress));
        Assert.All(forms.Filter(),e=>Assert.True(e.Complete));
        var shiny=new LivingDex([unown],copies,DexMode.Shiny,registrations);
        Assert.Equal(0,shiny.Overall.Complete);
        Assert.Equal(1,shiny.Overall.Registered);
        Assert.Single(shiny.Filter(ownership:Ownership.Owned));
    }

    [Fact]
    public void RegistrationUsesCaughtFlagsFromActiveSavesEvenInBankOnlyMode()
    {
        foreach(bool blue in new[]{false,true})
        {
            string file=Path.Combine(dir,blue?"blue.sav":"red.sav");
            File.WriteAllBytes(file,Fixture.Make(blue));
            vm.Import(file);
        }
        LivingEntry Registered()=>Assert.Single(vm.CollectionDex(DexMode.National,true).Filter(ownership:Ownership.Registered));
        var entry=Registered();
        Assert.Equal(1,entry.Species.Number);
        Assert.False(entry.Owned);
        Assert.Equal(2,entry.Registrations.Length);
        vm.RemoveSave(entry.Registrations.First().SaveId,false);
        Assert.Single(Registered().Registrations);
    }

    [Fact]
    public void RegistryAndFiltersDoNotDependOnSaveOrArt()
    {
        var dex=vm.CollectionDex(DexMode.National);
        Assert.Equal(Registry.Default.Generations,dex.Progress.Select(p=>p.Generation));
        Assert.Equal(new[]{151,100,135,107,156,72,88,96,120},dex.Progress.Select(p=>p.Total));
        Assert.Empty(dex.Filter(ownership:Ownership.Owned));
        Assert.Equal(1025,dex.Filter(ownership:Ownership.Missing).Length);
        Assert.Equal("Pecharunt",Assert.Single(dex.Filter(9,query:"#1025")).Name);
        Assert.Equal(809,Assert.Single(dex.Filter(7,query:"melmetal")).Species.Number);
        Assert.Equal(1025,vm.CollectionDex(DexMode.Shiny).Filter().Length);
    }

    [Fact]
    public void UniqueSpeciesShiniesAndFormsAreIndependent()
    {
        Specimen[] copies=[new(201,"a",false,"A","One"),new(201,"A",true,"A","Two"),
            new(201,"b",true,"B","Three"),new(25,null,false,"Pika","Four")];
        var normal=new LivingDex(engine.SpeciesList,copies,DexMode.National);
        Assert.Equal(2,normal.Filter(ownership:Ownership.Owned).Length);
        var shiny=new LivingDex(engine.SpeciesList,copies,DexMode.Shiny);
        Assert.Equal(2,Assert.Single(shiny.Filter(ownership:Ownership.Owned)).Copies.Length);
        var forms=new LivingDex(engine.SpeciesList,copies,DexMode.Forms);
        Assert.Equal(28,forms.Filter(2,query:"Unown").Length);
        Assert.Equal(26,forms.Filter(2,Ownership.Missing,"Unown").Length);
        Assert.Equal(2,forms.Progress.Single(x=>x.Generation==2).Owned);
        Assert.Single(forms.Filter(1,Ownership.Owned,"Pikachu"));
        Assert.DoesNotContain(forms.Filter(),e=>e.Form!.Name.Contains("Mega X"));
    }

    [Fact]
    public void LiveLocationsIgnoreGameFlagsAndHistoricalRecords()
    {
        var file=Path.Combine(dir,"red.sav");
        File.WriteAllBytes(file,Fixture.Make());
        vm.Import(file);
        var save=vm.Saves.Single();
        Assert.Single(vm.Details(save).Dex,d=>d.Owned);
        LivingEntry[] Owned(bool bank=false)=>vm.CollectionDex(DexMode.National,bank).Filter(ownership:Ownership.Owned);
        Assert.Equal(2,Owned().Length);
        Assert.Empty(Owned(true));
        var box=lib.CreateBox("Main");
        var slot=lib.FromSave(save.Info.Id).Last();
        var member=lib.DepositBatch([new(slot)],box).Single();
        var owned=Owned();
        Assert.Equal(2,owned.Length);
        var copies=owned.Single(e=>e.Copies.Length==2).Copies;
        vm.Locate(copies.Single(c=>c.BankId==member));
        Assert.Equal("Bank",vm.Page);
        Assert.Equal(member,Assert.Single(vm.Bank.Selected));
        vm.Locate(copies.Single(c=>c.Source!=null));
        Assert.Equal("Analyzer",vm.Page);
        Assert.Equal(save.Info.Id,vm.Selected!.Info.Id);
        vm.Bank.MoveFromSave([member]);
        vm.BankChanged("Moved");
        Assert.Single(Owned(true));
        Assert.Equal(2,Owned().Length);
        lib.Remove([member]);
        Assert.Empty(Owned(true));
        Assert.Single(Owned());
    }

    [Fact]
    public void EditedAndDuplicateCopiesCountOnceInAStandaloneBank()
    {
        var box=lib.CreateBox("Originals");
        var p=new PK1(false){Species=1,Nickname="BULBASAUR",OriginalTrainerName="RED",TID16=12345,
            CurrentLevel=5,Move1=165,Move2=45,DV16=0xAB98};
        p.ResetPartyStats();
        var copy=new Deposit(new("one.pk1",new("pk1-int",1),new(),PokeList1.WrapSingle(p)));
        var members=lib.DepositBatch([copy,copy],box);
        lib.AcceptFix(lib.PreviewFix(members[0],Repair.Moves));
        Assert.Equal(3,lib.Bank.Representations.Count);
        Assert.Empty(vm.Saves);
        foreach(var mode in new[]{DexMode.National,DexMode.Forms})
        {
            var entry=Assert.Single(vm.CollectionDex(mode).Filter(ownership:Ownership.Owned));
            Assert.Equal(2,entry.Copies.Length);
            Assert.Equal(members,entry.Copies.Select(c=>c.BankId!.Value));
        }
    }

    [Fact]
    public void UnownAndEggsUseTheActualStoredRecord()
    {
        var save=new SAV2(LanguageID.English,GameVersion.C){OT="JO",TID16=321};
        var letter=new PK2(false){Species=201,Nickname="UNOWN",OriginalTrainerName="JO",TID16=321,
            CurrentLevel=10,Move1=237,DV16=0xAAAA};
        save.SetPartySlotAtIndex(letter,0);
        save.SetBoxSlotAtIndex(new PK2(false){Species=25,Nickname="EGG",OriginalTrainerName="JO",IsEgg=true},0,0);
        var file=Path.Combine(dir,"crystal.sav");
        File.WriteAllBytes(file,save.Write().Span[..32768].ToArray());
        vm.Import(file);
        Assert.Equal("I",Assert.Single(vm.CollectionDex(DexMode.Forms).Filter(ownership:Ownership.Owned)).Form!.Name);
        var box=lib.CreateBox("Letters");
        lib.DepositBatch(lib.FromSave(vm.Saves.Single().Info.Id).Select(c=>new Deposit(c)).ToArray(),box);
        Assert.Equal("I",Assert.Single(vm.CollectionDex(DexMode.Forms,true).Filter(ownership:Ownership.Owned)).Form!.Name);
        Assert.Equal(201,Assert.Single(vm.CollectionDex(DexMode.Shiny,true).Filter(ownership:Ownership.Owned)).Species.Number);
    }
}
