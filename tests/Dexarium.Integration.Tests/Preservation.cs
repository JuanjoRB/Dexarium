using Dexarium.Application;
using Dexarium.Domain;
using Dexarium.SpriteCatalog;
using Dexarium.Presentation;
using Dexarium.Completion;

public class Preservation : IDisposable
{
    readonly string dir = Directory.CreateTempSubdirectory().FullName;
    public void Dispose() => Directory.Delete(dir,true);
    static Workspace Start() => new(new Library(Fixture.Store, Fixture.Adapter),new Kanto(),new Catalog());

    [Theory]
    [InlineData("sav","srm")]
    [InlineData("srm","sav")]
    public void OptionalAliasSurvivesRestart(string first,string second)
    {
        var vm = Start();
        var path = Path.Combine(dir,"save.dexarium");
        var a = Path.Combine(dir,"game."+first);
        var b = Path.Combine(dir,"game."+second);
        var bytes = Fixture.Make();
        File.WriteAllBytes(a,bytes);
        File.WriteAllBytes(b,bytes);
        vm.Open(path,true);
        vm.Import(a);
        vm.Label("Red");
        var original = vm.Selected!.Info;
        var digest = Digest.Hash(File.ReadAllBytes(path));
        vm.Run(()=>vm.Import(b),"Imported");
        Assert.Contains("Duplicate content",vm.Status);
        Assert.Single(vm.Saves);
        Assert.NotNull(vm.Pending);
        vm.DismissDuplicate();
        Assert.Equal(digest,Digest.Hash(File.ReadAllBytes(path)));
        Assert.Null(vm.Selected.Info.Aliases);
        vm.Import(b);
        vm.Associate();
        vm.Close();
        vm = Start();
        vm.Open(path,false);
        var saved = Assert.Single(vm.Saves);
        Assert.Equal(original,saved.Info with { Aliases=null });
        Assert.Equal(Path.GetFileName(a),saved.Info.Filename);
        Assert.Equal(Path.GetFileName(b),Assert.Single(saved.Info.Aliases!));
        vm.Import(b);
        Assert.Null(vm.Pending);
        string dest = Path.Combine(dir,"out");
        vm.Export(dest);
        Assert.Equal(Digest.Hash(bytes),Digest.Hash(File.ReadAllBytes(dest)));
        Assert.Equal(bytes,File.ReadAllBytes(dest));
        Assert.Equal(bytes,File.ReadAllBytes(a));
        Assert.Equal(bytes,File.ReadAllBytes(b));
        var recovery = Path.ChangeExtension(path,"previous.dexarium");
        Assert.Equal(digest,Digest.Hash(File.ReadAllBytes(recovery)));
        vm.Open(recovery,false);
        Assert.Equal(original,Assert.Single(vm.Saves).Info);
    }
}
