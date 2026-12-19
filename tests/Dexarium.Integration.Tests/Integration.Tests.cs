using Dexarium.Application;
using Dexarium.SpriteCatalog;
using Dexarium.Presentation;
using Dexarium.Completion;
using System.Text.Json;

public class IntegrationTests : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory().FullName;
    public void Dispose() => Directory.Delete(dir,true);

    [Fact]
    public void ArchiveRoundTrip()
    {
        var lib = new Library(Fixture.Store,Fixture.Adapter);
        var vm = new Workspace(lib,new Kanto(),new Catalog());
        var archive = Path.Combine(dir,"collection.dexarium");
        vm.Open(archive,true);
        foreach (var (file,blue) in new[]{("a.srm",false),("b.sav",true),("c.unknown",false)})
        {
            var src = Path.Combine(dir,file);
            var data = Fixture.Make(blue);
            File.WriteAllBytes(src,data);
            if (file.StartsWith('c')) { vm.Import(src); Assert.NotNull(vm.Pending); Assert.Equal(2,vm.Saves.Length); continue; }
            vm.Import(src);
            Assert.Null(vm.Selected!.Info.Game);
            vm.Label(blue ? "Blue" : "Red");
            Assert.Throws<IOException>(()=>vm.Export(src));
            Assert.Equal(data,File.ReadAllBytes(src));
        }
        if (Environment.GetEnvironmentVariable("DEXARIUM_SMOKE_OUTPUT") is string outputPath)
            File.Copy(archive,outputPath,false);
        vm.Close();
        vm.Open(archive,false);
        Assert.Equal(2,vm.Saves.Length);
        foreach (var s in vm.Saves)
        {
            vm.Select(s);
            var output = Path.Combine(dir,s.Info.Id.ToString());
            vm.Export(output);
            Assert.Equal(Fixture.Make(s.Info.Game=="Blue"),File.ReadAllBytes(output));
        }
    }

    [Fact]
    public void CanonicalPixels()
    {
        var catalog = new Catalog();
        var pixel = catalog.GetSprite(1);
        Assert.Same(pixel,catalog.GetSprite(99999,"variant",true,Orientation.Back));
        Assert.Equal(16,pixel.Width);
        Assert.Equal(16,pixel.Height);
        Assert.Equal(3,pixel.Scale(50));
        Assert.Equal(1,pixel.Scale(10));
        File.WriteAllBytes(Path.Combine(dir,"test.png"),pixel.Bytes);
        var a = pixel.Asset with { Species=25,Path="test.png" };
        File.WriteAllText(Path.Combine(dir,"manifest.json"),JsonSerializer.Serialize(new[]{a}));
        Assert.Equal(25,new Catalog(dir).GetSprite(25).Asset.Species);
        File.WriteAllBytes(Path.Combine(dir,"test.png"),new byte[48]);
        Assert.Throws<InvalidDataException>(()=>new Catalog(dir));
    }
}
