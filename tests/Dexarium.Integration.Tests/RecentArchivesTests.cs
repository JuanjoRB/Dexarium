using Dexarium.Application;
using Dexarium.Completion;
using Dexarium.Presentation;
using Dexarium.SpriteCatalog;

public class RecentArchivesTests
{
    [Fact]
    public void RecentFilesPersistReorderDeduplicateAndStayBounded()
    {
        string folder=Directory.CreateTempSubdirectory().FullName;
        try{
            var recent=new RecentArchives(folder);
            Assert.Empty(recent.Load());
            for(int i=0;i<15;i++)recent.Remember(Path.Combine(folder,$"{i}.dexarium"));
            var reopened=new RecentArchives(folder);
            Assert.Equal(12,reopened.Load().Length);
            Assert.Equal(Path.Combine(folder,"14.dexarium"),reopened.Load()[0]);
            reopened.Remember(Path.Combine(folder,"5.dexarium"));
            Assert.Equal(Path.Combine(folder,"5.dexarium"),reopened.Load()[0]);
            Assert.Equal(12,reopened.Load().Distinct().Count());
            reopened.Remember(Path.Combine(folder,"unrelated.sav"));
            Assert.Equal(12,reopened.Load().Length);
            Assert.Empty(Directory.GetFiles(folder,"*.tmp"));
        }finally{Directory.Delete(folder,true);}
    }

    [Fact]
    public void CorruptPreferencesAndWriteFailureDoNotTouchArchives()
    {
        string folder=Directory.CreateTempSubdirectory().FullName;
        try{
            File.WriteAllText(Path.Combine(folder,"recent-archives.json"),"invalid json");
            var recent=new RecentArchives(folder);
            Assert.Empty(recent.Load());
            Assert.NotNull(recent.Error);
            string archive=Path.Combine(folder,"safe.dexarium");
            File.WriteAllBytes(archive,[1,2,3]);
            string blocked=Path.Combine(folder,"blocked");
            File.WriteAllText(blocked,"file");
            var unavailable=new RecentArchives(blocked);
            unavailable.Remember(archive);
            Assert.NotNull(unavailable.Error);
            Assert.Equal(new byte[]{1,2,3},File.ReadAllBytes(archive));
            recent.Remember(archive);
            Assert.Null(recent.Error);
            Assert.Equal(archive,Assert.Single(new RecentArchives(folder).Load()));
        }finally{Directory.Delete(folder,true);}
    }

    [Fact]
    public void FailedRecentOpenKeepsWorkspaceUnloaded()
    {
        string folder=Directory.CreateTempSubdirectory().FullName;
        try{
            var library=new Library(Fixture.Store,Fixture.Adapter);
            var workspace=new Workspace(library,new Kanto(),new Catalog());
            workspace.Run(()=>workspace.Open(Path.Combine(folder,"missing.dexarium"),false));
            Assert.Null(workspace.PathName);
            Assert.False(workspace.DevicesAvailable);
            Assert.StartsWith("Could not complete",workspace.Status);
        }finally{Directory.Delete(folder,true);}
    }
}
