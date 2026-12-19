using Dexarium.Application;
using Dexarium.Domain;
using Dexarium.Presentation;

public sealed class SaveAtlasTests
{
    [Fact]
    public void EveryReadableGameHasDistinctPixelArtAndOneEmptyNode()
    {
        var atlas=new SaveAtlas([]);
        Assert.Equal(new[]{3,3,5,5,4,4,4},atlas.Games.GroupBy(g=>g.Title.Generation).Select(g=>g.Count()));
        Assert.Equal(0,atlas.Collected);
        Assert.Equal(atlas.Games.Select(g=>g.Title.Game).Order(),GameEmblem.All.Keys.Order());
        Assert.Equal(atlas.Games.Length,GameEmblem.All.Values.Select(e=>e.Pixels).Distinct().Count());
        foreach(var art in GameEmblem.All.Values)
        {
            Assert.Matches("^[A-F0-9]{6}( [A-F0-9]{6}){4}$",art.Ramp);
            Assert.InRange(art.Pixels.Split('/').Length,1,14);
            Assert.All(art.Pixels.Split('/'),row=>Assert.Matches("^[.1-5]{0,14}$",row));
        }
    }

    [Fact]
    public void ResolvesUniqueLayoutsAndGroupsOnlyExplicitTitlesForSharedLayouts()
    {
        Original Make(string format,string? label=null)=>new(new(Guid.NewGuid(),"file.sav",label,format,"Trainer",1,""),[]);
        var unknown=Make("ds-hgss");
        var first=Make("ds-hgss","HeartGold");
        var second=Make("ds-hgss","HeartGold");
        var atlas=new SaveAtlas([first,unknown,second,Make("gb-y"),Make("gba-e"),Make("ds-pt")]);
        Assert.Equal(4,atlas.Collected);
        Assert.Equal(unknown,Assert.Single(atlas.Unlabeled));
        Assert.Equal(new[]{first,second},atlas.Games.Single(g=>g.Title.Game=="HeartGold").Saves);
        Assert.False(atlas.Games.Single(g=>g.Title.Game=="SoulSilver").Owned);
    }

    [Fact]
    public void TargetedImportValidatesBeforeCommitAndPreservesConflictChoices()
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            string archive=Path.Combine(dir.FullName,"atlas.dexarium"),path=Path.Combine(dir.FullName,"a.sav");
            var lib=new Library(Fixture.Store,Fixture.Adapter);
            lib.Open(archive,true);
            File.WriteAllBytes(path,Fixture.Make());
            var before=File.ReadAllBytes(archive);
            Assert.Throws<InvalidDataException>(()=>lib.Import(path,"Yellow"));
            Assert.Equal(before,File.ReadAllBytes(archive));
            Assert.Null(lib.Import(path,"Red"));
            Assert.NotNull(lib.Import(path,"Blue"));
            Assert.Equal("Blue",lib.Conflict!.Incoming.Game);
            lib.CancelImport();
            Assert.Single(lib.Current!.Saves);
            lib.Import(path,"Blue");
            lib.KeepBoth();
            lib.Open(archive,false);
            var atlas=new SaveAtlas(lib.Current!.Saves);
            Assert.Equal(2,atlas.Collected);
            Assert.Equal(new[]{"Red","Blue"},atlas.Games.Where(g=>g.Owned).Select(g=>g.Title.Game));
        }
        finally {dir.Delete(true);}
    }

    [Fact]
    public void DefaultStartsOnAtlasAndSurvivesRestart()
    {
        var dir=Directory.CreateTempSubdirectory();
        try
        {
            var preference=new SaveViewPreference(dir.FullName);
            Assert.Equal(SaveView.Atlas,preference.Load());
            foreach(var mode in new[]{SaveView.List,SaveView.Grid,SaveView.Atlas})
            {
                preference.Store(mode);
                Assert.Equal(mode,new SaveViewPreference(dir.FullName).Load());
            }
            File.WriteAllText(Path.Combine(dir.FullName,"save-view.txt"),"invalid");
            Assert.Equal(SaveView.Atlas,preference.Load());
        }
        finally {dir.Delete(true);}
    }
}
