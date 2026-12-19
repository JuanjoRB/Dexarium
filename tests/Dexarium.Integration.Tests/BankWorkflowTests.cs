using Dexarium.Application;
using Dexarium.Domain;
using Dexarium.Engine;
using Dexarium.Presentation;

public class BankWorkflowTests : IDisposable
{
    readonly string dir=Directory.CreateTempSubdirectory().FullName;
    string Archive=>Path.Combine(dir,"bank.dexarium");
    readonly PkhexEngine engine=new();
    readonly Library library;
    readonly BankModel bank;
    public BankWorkflowTests()
    {
        library=new(Fixture.Store,Fixture.Adapter,engine);
        library.Open(Archive,true);
        bank=new(library);
    }
    public void Dispose()=>Directory.Delete(dir,true);

    Candidate[] Capture()
    {
        var file=Path.Combine(dir,"blue.srm");
        File.WriteAllBytes(file,Fixture.Make(true));
        library.Import(file);
        return bank.Source(library.Current!.Saves.Single().Info.Id);
    }

    Candidate Standalone()
    {
        var c=Capture()[0];
        var path=Path.Combine(dir,"bud.pk1");
        File.WriteAllBytes(path,engine.FramePk1(c.Format.Id,c.Bytes));
        return bank.File(path);
    }

    [Fact]
    public void DepositMoveRetireAndReopen()
    {
        var captured=Capture();
        bank.Create("One");
        var one=bank.Box!;
        Assert.Equal(30,one.Slots.Length);
        bank.Import(captured.Select(c=>new Deposit(c)).ToArray());
        Assert.Equal(3,bank.Entries().Length);
        Assert.All(captured,x=>Assert.Equal(x.Bytes,bank.Graph.Binaries[x.Hash]));
        Assert.Equal(Fixture.Make(true),File.ReadAllBytes(Path.Combine(dir,"blue.srm")));
        Assert.Throws<InvalidOperationException>(bank.Delete);
        Assert.Throws<InvalidOperationException>(()=>bank.Import([new(captured[0])]));
        bank.Create("Two",4);
        bank.Rename("Team");
        var team=bank.Box!;
        bank.Switch(one.Id);
        var ids=bank.Entries().Select(x=>x.Id).ToArray();
        bank.Select(ids[0],ids);
        bank.Select(ids[2],ids,range:true);
        Assert.Equal(ids,bank.Selected);
        bank.Select(ids[1],ids,true);
        Assert.Equal(2,bank.Selected.Count);
        bank.Select(ids[1],ids,true);
        bank.Move(team.Id,team.Slots[1].Id);
        bank.Tags("Team, team, Kanto");
        bank.Favorite(true);
        bank.Switch(one.Id);
        bank.Delete();
        var reopened=new Library(Fixture.Store,Fixture.Adapter,engine);
        reopened.Open(Archive,false);
        var model=new BankModel(reopened);
        Assert.Equal("Team",Assert.Single(model.Boxes).Name);
        Assert.Equal([2,3,4],model.Entries().Select(x=>x.Slot.Position).ToArray());
        Assert.All(model.Entries(),x=>{
            Assert.True(x.Identity.Favorite);
            Assert.Equal(["Team","Kanto"],x.Identity.Tags!);
            Assert.Contains(model.Graph.History,h=>h.PokemonId==x.Id && h.Action=="Movement");
        });
        Assert.Contains(model.Graph.Boxes,b=>b.Id==one.Id && b.Retired);
    }

    [Fact]
    public void OriginalAndWrappedExport()
    {
        var items=Capture();
        bank.Create("Party");
        bank.Import(items.Select(c=>new Deposit(c)).ToArray());
        var reps=bank.Entries().Select(x=>x.Rep).ToArray();
        var raw=bank.Export(reps.Select(x=>x.Id).ToArray(),false,dir);
        var pk=bank.Export(reps.Select(x=>x.Id).ToArray(),true,dir);
        foreach(var r in reps)
        {
            var file=Directory.GetFiles(raw,$"*-{r.Id:N}.bin").Single();
            var framed=Directory.GetFiles(pk,$"*-{r.Id:N}.pk1").Single();
            Assert.Equal(r.Sha256,Digest.Hash(File.ReadAllBytes(file)));
            Assert.Equal(69,new FileInfo(framed).Length);
            Assert.Equal(r.Attributes.Species,bank.File(framed).Attributes.Species);
            Assert.Contains(bank.Graph.History,h=>h.RepresentationId==r.Id && h.Action=="ExportPK1");
        }
    }

    [Fact]
    public void StandaloneDuplicateNeedsExplicitAssociation()
    {
        var item=Standalone();
        bank.Create("Test");
        bank.Import([new(item)]);
        var first=Assert.Single(bank.Matches(item));
        bank.Import([new(item)]);
        Assert.Equal(2,bank.Entries().Length);
        bank.Import([new(item,first.Id)]);
        Assert.Equal(2,bank.Entries().Length);
        Assert.Equal(2,bank.Graph.Representations.Count(r=>r.PokemonId==first.PokemonId));
        var path=bank.Export([first.Id],true,dir);
        Assert.Equal(item.Bytes,File.ReadAllBytes(Directory.GetFiles(path).Single()));
        Assert.Contains(bank.Graph.History,h=>h.Action=="Association");
    }

    [Fact]
    public void StandaloneWithoutSourceSave()
    {
        var item=Standalone();
        var independent=Path.Combine(dir,"independent.dexarium");
        library.Open(independent,true);
        bank.Reset();
        bank.Create("Solo");
        bank.Import([new(item)]);
        var fresh=new Library(Fixture.Store,Fixture.Adapter,engine);
        fresh.Open(independent,false);
        Assert.Empty(fresh.Current!.Saves);
        var model=new BankModel(fresh);
        var rep=Assert.Single(model.Entries()).Rep;
        var path=model.Export([rep.Id],true,dir);
        var bytes=File.ReadAllBytes(Directory.GetFiles(path).Single());
        Assert.Equal(item.Hash,Digest.Hash(bytes));
        Assert.Equal(item.Bytes,bytes);
    }

    [Fact]
    public void FailedBatchDoesNotPublish()
    {
        var item=Standalone();
        bank.Create("Small",1);
        var before=File.ReadAllBytes(Archive);
        Assert.Throws<InvalidOperationException>(()=>bank.Import([new(item),new(item)]));
        Assert.Throws<InvalidDataException>(()=>bank.Import([new(item),new(item with { Bytes=[0] })]));
        Assert.Throws<InvalidDataException>(()=>bank.File(Path.Combine(dir,"blue.srm")));
        Assert.Empty(bank.Entries());
        Assert.Equal(before,File.ReadAllBytes(Archive));
    }

    [Fact]
    public void PublicationFailureRollsBackBankAndExport()
    {
        var item=Standalone();
        bank.Create("Test");
        bank.Import([new(item)]);
        var interrupted=new Library(new FailedWriter(),Fixture.Adapter,engine);
        interrupted.Open(Archive,false);
        var before=File.ReadAllBytes(Archive);
        var member=bank.Entries().Single();
        Assert.Throws<IOException>(()=>interrupted.Annotate([member.Id],favorite:true));
        Assert.Throws<IOException>(()=>interrupted.ExportBatch([member.Rep.Id],true,dir));
        Assert.False(interrupted.Bank.Pokemon.Single(x=>x.Id==member.Id).Favorite);
        Assert.Empty(Directory.GetDirectories(dir));
        Assert.Equal(before,File.ReadAllBytes(Archive));
    }
    sealed class FailedWriter:IArchive
    {
        public Collection Open(string path)=>Fixture.Store.Open(path);
        public void Publish(string path,Collection value,string? hash)=>throw new IOException("Injected failure");
    }

    [Fact]
    public void FilterSortAndMoveFailures()
    {
        var items=Capture();
        bank.Create("First");
        bank.Import(items.Select(x=>new Deposit(x)).ToArray());
        var entries=bank.Entries();
        Assert.Single(new BankFilter(Text:"bulba").Apply(entries));
        Assert.Single(new BankFilter(Text:"BUD",Generation:"1",Gender:"Unknown").Apply(entries));
        Assert.Empty(new BankFilter(Game:"Green").Apply(entries));
        Assert.Equal("1",new BankFilter(Order:"National №").Apply(entries).First().A.Species);
        var first=entries[0];
        var before=File.ReadAllBytes(Archive);
        Assert.Throws<InvalidOperationException>(()=>library.Move([first.Id,first.Id],first.Box.Id));
        Assert.Throws<InvalidOperationException>(()=>library.Move([first.Id],first.Box.Id,entries[1].Slot.Id));
        Assert.Equal(before,File.ReadAllBytes(Archive));
    }
}
