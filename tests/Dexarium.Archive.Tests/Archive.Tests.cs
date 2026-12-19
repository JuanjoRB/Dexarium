using System.IO.Compression;
using Dexarium.Domain;

public class ArchiveTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory().FullName;
    string PathName => Path.Combine(dir,"check.dexarium");
    public void Dispose() => Directory.Delete(dir,true);

    [Theory]
    [InlineData("manifest.json")]
    [InlineData("catalog.json")]
    [InlineData("database/catalog.sqlite")]
    [InlineData("original.bin")]
    public void CorruptionDetectedEvenWithValidZip(string part)
    {
        var bytes = Fixture.Make();
        var info = new Metadata(Guid.NewGuid(),"test.srm",null,"gb-rb","RED",258,Digest.Hash(bytes));
        var store = Fixture.Store;
        store.Publish(PathName,new(Guid.NewGuid(),[new(info,bytes)]),null);
        using (var zip = ZipFile.Open(PathName,ZipArchiveMode.Update))
        {
            using var output = zip.Entries.Single(e=>e.FullName.EndsWith(part)).Open();
            output.WriteByte(0xFA);
        }
        Assert.Throws<InvalidDataException>(()=>store.Open(PathName));
    }

    [Fact]
    public void FailedStagePreservesExistingFile()
    {
        var store = Fixture.Store;
        var id = Guid.NewGuid();
        store.Publish(PathName,new(id,[]),null);
        var old = File.ReadAllBytes(PathName);
        Assert.Throws<InvalidDataException>(()=>store.Publish(PathName,new(Guid.Empty,[]),Digest.Hash(old)));
        Assert.Throws<IOException>(()=>store.Publish(PathName,new(id,[]),"stale"));
        Assert.Equal(old,File.ReadAllBytes(PathName));
        Assert.Equal(id,store.Open(PathName).Id);
    }
}
