using Dexarium.Domain;
using Dexarium.Infrastructure;
using Microsoft.Data.Sqlite;
using System.IO.Compression;
using System.Text.Json;

public class CollectionTests : IDisposable
{
    readonly string dir=Directory.CreateTempSubdirectory().FullName;
    string FileName=>Path.Combine(dir,"collection.dexarium");
    public void Dispose()=>Directory.Delete(dir,true);
    readonly Collection archive=new(Guid.NewGuid(),[]);
    CollectionData Data=>archive.Data!;
    static readonly EntityFormat Future=new("example/snapshot",42);
    static readonly Attributes Observation=new("regional:alpha",Nickname:"TWIN",TrainerId:"00001")
    {
        Additional=new(){["unknownTrait"]=JsonSerializer.SerializeToElement(new { raw=new[]{0,13,245} })}
    };

    [Fact]
    public void IndependentIdentitiesSharePayloadOnly()
    {
        byte[] raw=[1,2,3,255];
        var p=Data.Acquire(Future,raw,Observation);
        var other=Data.Acquire(Future,raw,Observation);
        raw[0]=88;
        Assert.NotEqual(p.Id,other.Id);
        Assert.Single(Data.Binaries);
        Assert.Throws<InvalidOperationException>(()=>Data.Attach(p.Id,other.Preferred,"Converted",Future,[5],Observation));
        var derived=Data.Attach(p.Id,p.Preferred,"Converted",new("opaque"),[4,5],new());
        Data.Attach(p.Id,derived.Id,"Edited",new("other"),[6],new());
        Fixture.Store.Publish(FileName,archive,null);
        var read=Fixture.Store.Open(FileName);
        Assert.Empty(read.Saves);
        Assert.Equal(2,read.Data!.Pokemon.Count);
        Assert.Equal(3,read.Data.Representations.Count(x=>x.PokemonId==p.Id));
        var rep=read.Data.Representations.Single(r=>r.Id==p.Preferred);
        Assert.Equal(Future,rep.Format);
        Assert.Equal(245,rep.Attributes.Additional!["unknownTrait"].GetProperty("raw")[2].GetInt32());
        Assert.Equal(new byte[]{1,2,3,255},read.Data.Binaries[rep.Sha256]);
        Assert.Equal(3,read.Data.Binaries.Count);
        using var z=ZipFile.OpenRead(FileName);
        Assert.Equal(3,z.Entries.Count(e=>e.FullName.StartsWith("entities/")));
        using var entry=z.GetEntry("entities/"+rep.Sha256+".bin")!.Open();
        using var memory=new MemoryStream();
        entry.CopyTo(memory);
        Assert.Equal(new byte[]{1,2,3,255},memory.ToArray());
    }

    [Fact]
    public void MovementRemovalAndHistorySurvive()
    {
        var a=Data.AddBox("North",2);
        var b=Data.AddBox("South",81);
        var p=Data.Acquire(Future,[1],new());
        var q=Data.Acquire(Future,[2],new());
        Data.Place(p.Id,a.Slots[0].Id);
        Assert.Throws<InvalidOperationException>(()=>Data.Place(p.Id,a.Slots[0].Id));
        Assert.Throws<InvalidOperationException>(()=>Data.Place(q.Id,a.Slots[0].Id));
        Data.Place(p.Id,b.Slots[80].Id);
        Data.Place(q.Id,a.Slots[0].Id);
        Data.Place(q.Id,null);
        Fixture.Store.Publish(FileName,archive,null);
        var graph=Fixture.Store.Open(FileName).Data!;
        Assert.Equal(b.Slots[80].Id,graph.Current(p.Id).SlotId);
        Assert.Equal("Archive",graph.Current(q.Id).Kind);
        Assert.Equal("South",graph.Boxes.Single(x=>x.Id==b.Id).Name);
        Assert.Equal(["Import","Storage","Movement"],graph.History.Where(h=>h.PokemonId==p.Id).Select(h=>h.Action).ToArray());
        Assert.All(graph.History,h=>Assert.NotEqual(default,h.At));
        Assert.Equal(2,graph.Locations.Count(x=>x.Until==null));
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("foreign")]
    [InlineData("preferred")]
    [InlineData("orphan")]
    [InlineData("binary")]
    public void RejectInvalidGraph(string error)
    {
        var p=Data.Acquire(Future,[9],new());
        var r=Data.Representations.Single();
        switch(error)
        {
            case "duplicate": Data.Locations.Add(Data.Current(p.Id) with { Id=Guid.NewGuid() }); break;
            case "foreign": Data.History[0]=Data.History[0] with { To=Guid.NewGuid() }; break;
            case "preferred": Data.Pokemon[0]=p with { Preferred=Guid.NewGuid() }; break;
            case "orphan": Data.Representations[0]=r with { Source=new(Guid.NewGuid(),0,1) }; break;
            case "binary": Data.Binaries[r.Sha256][0]++; break;
        }
        Assert.Throws<InvalidDataException>(()=>Fixture.Store.Publish(FileName,archive,null));
        Assert.False(File.Exists(FileName));
    }

    [Fact]
    public void CorruptedEntityCannotOpen()
    {
        Data.Acquire(Future,[1,2],new());
        Fixture.Store.Publish(FileName,archive,null);
        using (var zip=ZipFile.Open(FileName,ZipArchiveMode.Update))
        {
            using var entry=zip.Entries.Single(e=>e.FullName.StartsWith("entities/")).Open();
            entry.WriteByte(3);
        }
        Assert.Throws<InvalidDataException>(()=>Fixture.Store.Open(FileName));
    }

    [Fact]
    public void WorkingPayloadIndependentOfOriginal()
    {
        var raw=Fixture.Make();
        var working=Fixture.Make(true);
        var save=new Original(new(Guid.NewGuid(),"original.sav",null,"gb-rb","RED",258,Digest.Hash(raw)),raw,working);
        Fixture.Store.Publish(FileName,archive with { Saves=[save] },null);
        var result=Assert.Single(Fixture.Store.Open(FileName).Saves);
        Assert.Equal(raw,result.Bytes);
        Assert.Equal(working,result.WorkingBytes);
    }

    [Fact]
    public void CannotReplaceAnExistingRepresentation()
    {
        Data.Acquire(Future,[1],new());
        Fixture.Store.Publish(FileName,archive,null);
        var hash=Digest.Hash(File.ReadAllBytes(FileName));
        Data.Representations[0]=Data.Representations[0] with { Attributes=new("different") };
        Assert.Throws<InvalidDataException>(()=>Fixture.Store.Publish(FileName,archive,hash));
        Assert.Equal(hash,Digest.Hash(File.ReadAllBytes(FileName)));
    }

    [Fact]
    public void SqliteMigrationAndForeignKeys()
    {
        var p=Data.Acquire(Future,[3],Observation);
        Data.Place(p.Id,Data.AddBox("Test",4).Slots[2].Id);
        string path=Path.Combine(dir,"derived.sqlite");
        File.WriteAllBytes(path,new SqliteCatalog().Build(archive));
        using var db=new SqliteConnection($"Data Source={path};Pooling=False;Foreign Keys=True");
        db.Open();
        using var cmd=db.CreateCommand();
        object? Scalar(string sql){cmd.CommandText=sql;return cmd.ExecuteScalar();}
        Assert.Equal(2L,Scalar("PRAGMA user_version"));
        Assert.Null(Scalar("PRAGMA foreign_key_check"));
        Assert.Equal(4L,Scalar("SELECT count(*) FROM StorageSlot"));
        Assert.Equal(1L,Scalar("SELECT count(*) FROM PokemonBinaryData"));
        Assert.Throws<SqliteException>(()=>Scalar("UPDATE PokemonLocation SET SlotId='missing' WHERE Kind='Bank'"));
        Assert.Throws<SqliteException>(()=>Scalar("UPDATE PokemonLocation SET Until=NULL"));
    }
}
