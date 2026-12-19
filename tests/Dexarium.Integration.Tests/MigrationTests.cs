using Dexarium.Application;
using Dexarium.Archive;
using Dexarium.Domain;
using System.Text.Json;
using System.IO.Compression;

public class MigrationTests : IDisposable
{
    readonly string dir=Directory.CreateTempSubdirectory().FullName;
    string Old=>Path.Combine(dir,"v1.dexarium");
    string New=>Path.Combine(dir,"v2.dexarium");
    public void Dispose()=>Directory.Delete(dir,true);
    readonly Library app=new(Fixture.Store,Fixture.Adapter);

    Collection Legacy()
    {
        var bytes=Fixture.Make(true);
        var meta=new Metadata(Guid.NewGuid(),"source.srm","Blue","gb-rb","BLUE",258,Digest.Hash(bytes),["linked.sav"])
        {
            Additional=new() { ["producerNotes"]=JsonSerializer.SerializeToElement(new { revision=17 }) }
        };
        var collection=new Collection(Guid.NewGuid(),[new(meta,bytes)],1);
        Fixture.Store.Publish(Old,collection,null);
        return collection;
    }

    [Fact]
    public void LegacyRemainsReadableAndMigrationKeepsMetadata()
    {
        var legacy=Legacy();
        var before=File.ReadAllBytes(Old);
        app.Open(Old,false);
        Assert.Equal(1,app.Current!.Version);
        Assert.Null(app.Current.Data);
        app.Close();
        app.Migrate(Old,New);
        Assert.Equal(before,File.ReadAllBytes(Old));
        app.Open(New,false);
        var migrated=app.Current!;
        Assert.Equal(legacy.Id,migrated.Id);
        Assert.Equal(2,migrated.Version);
        var save=Assert.Single(migrated.Saves);
        Assert.Equal(legacy.Saves[0].Bytes,save.Bytes);
        Assert.Equal(JsonSerializer.Serialize(legacy.Saves[0].Info),JsonSerializer.Serialize(save.Info));
        var graph=migrated.Data!;
        Assert.Equal(Digest.Hash(before),Assert.Single(graph.Migrations).SourceHash);
        Assert.Equal(3,graph.Pokemon.Count);
        Assert.All(graph.Representations,r=>Assert.Equal(save.Info.Id,r.Source!.SaveId));
        Assert.Equal([0,1,7],graph.Representations.Select(r=>r.Source!.Box).ToArray());
        Assert.All(graph.History,h=>Assert.Equal("Extraction",h.Action));
        var path=Path.Combine(dir,"export.sav");
        app.Export(save,path);
        Assert.Equal(legacy.Saves[0].Bytes,File.ReadAllBytes(path));
        app.Open(Old,false);
        Assert.Equal(1,app.Current!.Version);
        Assert.Throws<InvalidDataException>(()=>app.Migrate(New,Path.Combine(dir,"second.dexarium")));
    }

    [Fact]
    public void PreAliasCatalogRemainsByteIdentical()
    {
        var raw=Fixture.Make();
        var original=new Original(new(Guid.NewGuid(),"legacy.sav","Red","gb-rb","RED",258,Digest.Hash(raw)),raw);
        var oldBytes=JsonSerializer.SerializeToUtf8Bytes(new[]{original.Info},new JsonSerializerOptions
        {
            WriteIndented=true,
            DefaultIgnoreCondition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull
        });
        Fixture.Store.Publish(Old,new Collection(Guid.NewGuid(),[original],1){SourceCatalog=oldBytes},null);
        app.Migrate(Old,New);
        using var zip=ZipFile.OpenRead(New);
        using var stream=zip.GetEntry("catalog.json")!.Open();
        using var result=new MemoryStream();
        stream.CopyTo(result);
        Assert.Equal(oldBytes,result.ToArray());
    }

    [Fact]
    public void NoImplicitUpgradeOnV1Update()
    {
        Legacy();
        app.Open(Old,false);
        app.Label(app.Current!.Saves[0],null);
        Assert.Equal(1,app.Current.Version);
        Assert.Equal(17,app.Current.Saves[0].Info.Additional!["producerNotes"].GetProperty("revision").GetInt32());
    }

    sealed class FailedCatalog : ICatalog
    {
        public byte[] Build(Collection archive)=>throw new IOException("Simulated write failure");
    }

    [Fact]
    public void FailedMigrationDoesNotReplaceEitherPath()
    {
        Legacy();
        var before=File.ReadAllBytes(Old);
        Assert.Throws<IOException>(()=>app.Migrate(Old,Old));
        var broken=new Library(new ZipStore(new FailedCatalog()),Fixture.Adapter);
        Assert.Throws<IOException>(()=>broken.Migrate(Old,New));
        Assert.False(File.Exists(New));
        Assert.Empty(Directory.GetFiles(dir,"*.tmp"));
        File.WriteAllBytes(New,[1,2]);
        Assert.Throws<IOException>(()=>app.Migrate(Old,New));
        Assert.Equal(new byte[]{1,2},File.ReadAllBytes(New));
        Assert.Equal(before,File.ReadAllBytes(Old));
    }

    [Fact]
    public void CorruptLegacyInputDoesNotPublish()
    {
        Legacy();
        using(var zip=ZipFile.Open(Old,ZipArchiveMode.Update)) zip.Comment="broken";
        var damaged=File.ReadAllBytes(Old);
        Assert.Throws<InvalidDataException>(()=>app.Migrate(Old,New));
        Assert.False(File.Exists(New));
        Assert.Equal(damaged,File.ReadAllBytes(Old));
    }

    [Fact]
    public void ExactPartyAndBoxBytesSurviveIncludingUninterpretedFields()
    {
        var raw=Fixture.Make(true);
        raw[0x2F34+42]=0x76;
        raw[0x6000+22+32]=0x9A;
        Fixture.Checksum(raw);
        var input=Path.Combine(dir,"raw.sav");
        File.WriteAllBytes(input,raw);
        app.Open(New,true);
        app.Import(input);
        var graph=app.Current!.Data!;
        var ids=graph.Pokemon.Select(p=>p.Id).ToArray();
        foreach(var (box,offset,capacity,stride) in new[]{(0,0x2F2C,6,44),(1,0x30C0,20,33),(7,0x6000,20,33)})
        {
            var rep=graph.Representations.Single(r=>r.Source!.Box==box);
            int start=offset+capacity+2;
            int ot=start+stride*capacity;
            int nickname=ot+11*capacity;
            byte[] expected=[raw[offset+1],..raw[start..(start+stride)],..raw[ot..(ot+11)],..raw[nickname..(nickname+11)]];
            Assert.Equal(expected,graph.Binaries[rep.Sha256]);
            Assert.Equal(Digest.Hash(expected),rep.Sha256);
            Assert.Null(rep.Attributes.Nature);
            Assert.Null(rep.Attributes.Ability);
        }
        app.Label(app.Current.Saves[0],"Blue");
        Assert.Equal(ids,app.Current.Data!.Pokemon.Select(p=>p.Id).ToArray());
        Assert.Equal(raw,File.ReadAllBytes(input));
        Assert.NotEmpty(app.Current.Data.Backups);
    }
}
