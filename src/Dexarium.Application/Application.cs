using Dexarium.Domain;
namespace Dexarium.Application;

public sealed partial class Library(IArchive store, ISaveAdapter adapter, IEntityCodec? codec=null)
{
    public string? PathName { get; private set; }
    public Collection? Current { get; private set; }
    string? revision;

    public void Open(string path, bool create)
    {
        if (!path.EndsWith(".dexarium", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Select a .dexarium archive.");
        if (create) store.Publish(path, new(Guid.NewGuid(), []), null);
        if (new FileInfo(path).Length > 64 * 1024 * 1024) throw new InvalidDataException("Archive too large.");
        var hash = Digest.Hash(File.ReadAllBytes(path));
        var next = store.Open(path);
        foreach (var s in next.AllSaves)
        {
            if(s.WorkingBytes!=null)
            {
                var original=adapter.Read(s.Bytes);
                if(original.Trainer!=s.Info.Trainer || original.TrainerId!=s.Info.TrainerId || original.Format!=s.Info.Format)
                    throw new InvalidDataException("Original trainer metadata mismatch.");
            }
            if(next.Data is {} graph && adapter is IWorkingSave writer)
            {
                if((s.Info.TradeDex!=null || HasWorkingHistory(graph,s.Info.Id))
                    && !(s.WorkingBytes??s.Bytes).AsSpan().SequenceEqual(Rebuild(writer,graph,s)))
                    throw new InvalidDataException("Working save disagrees with Bank history.");
            }
            var report = Analyze(s);
            adapter.CheckTitle(report, s.Info.Game);
            if (report.Trainer != s.Info.Trainer || report.TrainerId != s.Info.TrainerId || report.Format != s.Info.Format)
                throw new InvalidDataException("Trainer metadata mismatch.");
        }
        if (hash != Digest.Hash(File.ReadAllBytes(path))) throw new IOException("File changed during verification.");
        (Current, PathName, revision) = (next, path, hash);
        CancelImport();
    }

    public void Close()
    {
        CancelImport();
        (Current, PathName, revision) = (null,null,null);
    }
    public Analysis Analyze(Original s) => adapter.Read(s.WorkingBytes??s.Bytes);
    public void Associate(Duplicate duplicate)
    {
        var item = Current!.Saves.Single(s => s.Info.Id == duplicate.SaveId && s.Info.Hash == duplicate.Hash);
        if (item.Info.HasFilename(duplicate.Filename)){CancelImport();return;}
        var receipts=Conflict?.Incoming is {} incoming && incoming.Hash==duplicate.Hash && incoming.Filename==duplicate.Filename
            ?incoming.LinkHistory:null;
        var updated = item.Info with { Aliases = [..item.Info.Aliases ?? [], duplicate.Filename],
            LinkHistory=receipts==null?item.Info.LinkHistory:[..item.Info.LinkHistory??[],..receipts] };
        Commit(Current.Saves.Select(s => s == item ? s with { Info = updated } : s).ToArray());
    }

    public void Label(Original save, string? game)
    {
        adapter.CheckTitle(Analyze(save), game);
        Commit(Current!.Saves.Select(s => s.Info.Id == save.Info.Id ? s with { Info = s.Info with { Game = game } } : s).ToArray());
    }

    void Commit(Original[] saves) => Publish(Current! with { Saves=saves });

    public void Migrate(string source, string destination)
    {
        if (!destination.EndsWith(".dexarium",StringComparison.OrdinalIgnoreCase) || File.Exists(destination))
            throw new IOException("Choose a new .dexarium destination. Migration never overwrites a file.");
        var session=new Library(store,adapter);
        session.Open(source,false);
        var old=session.Current!;
        if (old.Version!=1) throw new InvalidDataException("Expected a version 1 archive.");
        var graph=new CollectionData();
        graph.Migrations.Add(new(DateTimeOffset.UtcNow,1,2,session.revision!));
        if (adapter is IEntityCapture capture)
            foreach (var save in old.AllSaves) capture.Capture(save,session.Analyze(save),graph);
        if (Digest.Hash(File.ReadAllBytes(source))!=session.revision)
            throw new IOException("Migration source changed.");
        store.Publish(destination,new Collection(old.Id,old.Saves){Retained=old.Retained,Data=graph,SourceCatalog=old.SourceCatalog},null);
    }

    void Publish(Collection next)
    {
        store.Publish(PathName!, next, revision);
        Open(PathName!, false);
    }

    public int Cleanup() => ((IRecovery)store).Cleanup(PathName!,revision!);

    public void ExportWorking(Guid id,string path)
    {
        var save=Current!.Saves.Single(s=>s.Info.Id==id);
        var bytes=save.WorkingBytes??throw new InvalidOperationException("No working changes.");
        adapter.Read(bytes);
        Export(new(save.Info with {Hash=Digest.Hash(bytes)},bytes),path);
    }

    public void Export(Original s, string path)
    {
        if (Digest.Hash(s.Bytes) != s.Info.Hash) throw new InvalidDataException("Original checksum mismatch.");
        string temp = path + "." + Guid.NewGuid() + ".tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            {
                file.Write(s.Bytes);
                file.Flush(true);
            }
            if (Digest.Hash(File.ReadAllBytes(temp)) != s.Info.Hash)
                throw new IOException("Export verification failed.");
            File.Move(temp,path);
        }
        finally { File.Delete(temp); }
    }
}
