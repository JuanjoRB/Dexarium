using Dexarium.Application;
using Dexarium.Domain;
using Dexarium.Engine;
using Dexarium.Presentation;
using Dexarium.SaveAdapters;
using System.IO.Compression;

public class PermanentDeletionTests:IDisposable
{
    readonly string dir=Directory.CreateTempSubdirectory().FullName;
    string Archive=>Path.Combine(dir,"test.dexarium");
    readonly Library lib=new(Fixture.Store,new GameBoy(new PkhexEngine(),Registry.Default),new PkhexEngine());
    readonly Guid save,box,member;
    public PermanentDeletionTests()
    {
        lib.Open(Archive,true);
        save=Import(false);
        box=lib.CreateBox("Home");
        member=lib.WorkingSource(save).Last().Capture!.Value;
    }
    Guid Import(bool blue)
    {
        string path=Path.Combine(dir,blue?"blue.sav":"red.sav");
        File.WriteAllBytes(path,Fixture.Make(blue));
        lib.Import(path);
        return lib.Current!.Saves.Last().Info.Id;
    }
    public void Dispose()=>Directory.Delete(dir,true);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DeleteSaveKeepsBankAndRemovesPayloads(bool retained)
    {
        lib.MoveFromSave([member],box);
        if(retained)lib.RemoveSave(save);
        var previous=File.ReadAllBytes(Archive);
        lib.DeleteSavePermanently(save);
        lib.Open(Archive,false);
        Assert.Empty(lib.Current!.AllSaves);
        Assert.Equal(member,Assert.Single(new BankModel(lib).Entries()).Id);
        Assert.Single(lib.Bank.Pokemon);
        Assert.Single(lib.Bank.Binaries);
        using(var zip=ZipFile.OpenRead(Archive))
            Assert.DoesNotContain(zip.Entries,e=>e.FullName.StartsWith("saves/"));
        Assert.Equal(previous,File.ReadAllBytes(Path.ChangeExtension(Archive,"previous.dexarium")));
        Assert.Equal(Fixture.Make(),File.ReadAllBytes(Path.Combine(dir,"red.sav")));
        lib.Release([member]);
        Assert.Empty(lib.Bank.Pokemon);
        Assert.Empty(lib.Bank.Binaries);
        Assert.Null(lib.Bank.DeletedSaves);
    }

    [Fact]
    public void ReleaseMovedMemberPreservesWorkingSaveAndSharedBinary()
    {
        lib.MoveFromSave([member],box);
        var working=lib.Current!.Saves.Single().WorkingBytes!;
        var another=Import(true);
        var matching=lib.FromSave(another).First(x=>x.Source!.Box==1);
        lib.MoveFromSave([matching.Capture!.Value],box);
        lib.Release([member]);
        lib.Open(Archive,false);
        Assert.Equal(working,lib.Current.Saves[0].WorkingBytes);
        Assert.DoesNotContain(lib.Bank.Pokemon,p=>p.Id==member);
        Assert.Empty(new BankModel(lib).Removed());
        Assert.Single(lib.WorkingSource(save));
        Assert.Equal(matching.Capture,Assert.Single(new BankModel(lib).Entries()).Id);
        Assert.Throws<InvalidOperationException>(()=>lib.Restore([member],box));
        lib.DeleteSavePermanently(save);
        Assert.Null(lib.Bank.ReleasedSlots);
    }

    [Fact]
    public void CopyReleaseResetsOnlyBankData()
    {
        lib.DepositBatch(lib.FromSave(save).Select(c=>new Deposit(c)).ToArray(),box);
        var model=new BankModel(lib);
        var ids=model.Entries().Select(e=>e.Id).ToArray();
        lib.Annotate(ids,true,["Bank"]);
        lib.Release(ids);
        Assert.Empty(model.Entries());
        Assert.Empty(model.Removed());
        Assert.All(lib.Bank.Pokemon,p=>Assert.False(p.Favorite));
        Assert.All(lib.Bank.History,h=>Assert.Equal("Extraction",h.Action));
        Assert.Equal(2,lib.WorkingSource(save).Length);
        Assert.Null(lib.Current!.Saves.Single().WorkingBytes);
        lib.MoveFromSave([member],box);
        Assert.Single(model.Entries());
    }

    [Fact]
    public void DeletedDestinationRescuesTransferredPokemon()
    {
        var dest=Import(true);
        lib.MoveFromSave([member],box);
        lib.Transfer(lib.PreviewTransfer(member,dest,1));
        lib.DeleteSavePermanently(dest);
        lib.Open(Archive,false);
        var model=new BankModel(lib);
        Assert.Equal(member,Assert.Single(model.Removed()).PokemonId);
        lib.Restore([member],box);
        Assert.Equal(member,Assert.Single(model.Entries()).Id);
        lib.Transfer(lib.PreviewTransfer(member,save,1,true));
        Assert.Equal(save,lib.Bank.Current(member).SaveId);
    }

    [Fact]
    public void StandaloneReleasePrunesOnlyUnsharedBytes()
    {
        var source=lib.FromSave(save).First();
        string file=Path.Combine(dir,"copy.pk1");
        var bytes=new PkhexEngine().FramePk1(source.Format.Id,source.Bytes);
        File.WriteAllBytes(file,bytes);
        var copy=lib.Standalone(file);
        var ids=lib.DepositBatch([new(copy),new(copy)],box);
        lib.Release([ids[0]]);
        Assert.Equal(bytes,lib.Bank.Binaries[copy.Hash]);
        lib.Remove([ids[1]]);
        lib.Release([ids[1]]);
        lib.Open(Archive,false);
        Assert.False(lib.Bank.Binaries.ContainsKey(copy.Hash));
        Assert.Empty(new BankModel(lib).Removed());
        Assert.Equal(bytes,File.ReadAllBytes(file));
    }

    [Fact]
    public void InvalidReleaseAndStaleDeletionAreAtomic()
    {
        lib.MoveFromSave([member],box);
        var before=File.ReadAllBytes(Archive);
        Assert.Throws<InvalidOperationException>(()=>lib.Release([member,lib.WorkingSource(save).Single().Capture!.Value]));
        Assert.Equal(before,File.ReadAllBytes(Archive));
        var other=new Library(Fixture.Store,Fixture.Adapter);
        other.Open(Archive,false);
        other.CreateBox("Newer revision");
        var newer=File.ReadAllBytes(Archive);
        Assert.Throws<IOException>(()=>lib.DeleteSavePermanently(save));
        Assert.Throws<IOException>(()=>lib.Release([member]));
        Assert.Equal(newer,File.ReadAllBytes(Archive));
        Assert.Single(lib.Current!.Saves);
        Assert.Equal("Bank",lib.Bank.Current(member).Kind);
    }
}
