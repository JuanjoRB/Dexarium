using System.IO.Compression;
using System.Text.Json.Nodes;
using Dexarium.Domain;
using Dexarium.Archive;

public class Integrity : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory().FullName;
    string FileName => Path.Combine(dir,"save.dexarium");
    public void Dispose() => Directory.Delete(dir,true);
    Collection Create()
    {
        var data = Fixture.Make();
        var meta = new Metadata(Guid.NewGuid(),"red.sav","Red","gb-rb","RED",258,Digest.Hash(data));
        var collection = new Collection(Guid.NewGuid(),[new(meta,data)]);
        Fixture.Store.Publish(FileName,collection,null);
        return collection;
    }
    static JsonNode Read(ZipArchive zip,string name)
    {
        using var input = zip.GetEntry(name)!.Open();
        return JsonNode.Parse(input)!;
    }
    static byte[] Replace(ZipArchive zip,string name,JsonNode obj)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(obj.ToJsonString());
        zip.GetEntry(name)!.Delete();
        using var output = zip.CreateEntry(name).Open();
        output.Write(bytes);
        return bytes;
    }
    [Theory]
    [InlineData("missing-entry")]
    [InlineData("missing-inventory-row")]
    [InlineData("invalid-id")]
    [InlineData("invalid-alias")]
    [InlineData("truncated")]
    public void RejectWithoutRepair(string damage)
    {
        var collection = Create();
        if (damage == "truncated")
            File.WriteAllBytes(FileName,File.ReadAllBytes(FileName)[..120]);
        else
        {
            using var zip = ZipFile.Open(FileName,ZipArchiveMode.Update);
            var m = Read(zip,"manifest.json");
            var files = m["Files"]!.AsArray();
            if (damage == "missing-entry") zip.GetEntry("catalog.json")!.Delete();
            else if (damage == "missing-inventory-row") files.RemoveAt(0);
            else
            {
                var catalog = Read(zip,"catalog.json");
                if (damage == "invalid-id") catalog[0]!["Id"] = Guid.NewGuid();
                else catalog[0]!["Aliases"] = new JsonArray("../red.srm");
                var data = Replace(zip,"catalog.json",catalog);
                var row = files.Single(x=>x!["Path"]!.GetValue<string>()=="catalog.json")!;
                row["Size"] = data.Length;
                row["Sha256"] = Digest.Hash(data);
            }
            zip.Comment = Digest.Hash(Replace(zip,"manifest.json",m));
        }
        var damaged = File.ReadAllBytes(FileName);
        Assert.Throws<InvalidDataException>(()=>Fixture.Store.Open(FileName));
        Assert.Throws<IOException>(()=>Fixture.Store.Publish(FileName,collection,null));
        Assert.Throws<InvalidDataException>(()=>Fixture.Store.Publish(FileName,collection,Digest.Hash(damaged)));
        Assert.Equal(damaged,File.ReadAllBytes(FileName));
    }

    sealed class Interrupted : ICatalog
    {
        public byte[] Build(Collection archive) => throw new IOException("Interrupted after catalog JSON");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InterruptedPublish(bool initial)
    {
        var value = initial ? new Collection(Guid.NewGuid(),[]) : Create();
        var hash = initial ? null : Digest.Hash(File.ReadAllBytes(FileName));
        Assert.Throws<IOException>(()=>new ZipStore(new Interrupted()).Publish(FileName,value,hash));
        Assert.Equal(!initial,File.Exists(FileName));
        Assert.Empty(Directory.GetFiles(dir,"*.tmp"));
        if (!initial)
        {
            Assert.Equal(hash,Digest.Hash(File.ReadAllBytes(FileName)));
            Assert.Equal(value.Id,Fixture.Store.Open(FileName).Id);
            Assert.Throws<IOException>(()=>Fixture.Store.Publish(FileName,value,null));
        }
        Fixture.Store.Publish(FileName,value,hash);
        Assert.Equal(value.Id,Fixture.Store.Open(FileName).Id);
    }
}
