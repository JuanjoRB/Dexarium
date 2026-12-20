using Dexarium.Domain;

namespace Dexarium.Application;

public sealed record SaveConflict(Metadata Incoming,int Generation,Original[] Matches);

public sealed partial class Library
{
    (Original Incoming,Analysis Report,string Revision)? staged;
    public SaveConflict? Conflict {get;private set;}

    static int Generation(Metadata info)=>Registry.Default.Games.First(g=>g.Format==info.Format).Generation;

    public Duplicate? Import(string path,string? game=null)
    {
        CancelImport();
        if(Current==null)throw new InvalidOperationException("Create or open an archive first.");
        using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        ValidateSize(file.Length);
        if(file.Length>32768 && Current.Data==null)throw new InvalidOperationException("Upgrade to a collection archive before importing wrapped Game Boy, GBA, DS or decrypted 3DS saves.");
        var bytes=new byte[file.Length];
        file.ReadExactly(bytes);
        return ImportBytes(Path.GetFileName(path),bytes,game,null);
    }

    static void ValidateSize(long length)
    {
        if(length is not (32768 or 32784 or 0x6BE00 or 0x6CC00 or 0x65600 or 0x76000 or 524288 or 524410) && length is <65536 or >139264)
            throw new InvalidDataException("Select a Game Boy, GBA, DS or decrypted 3DS main save.");
    }

    public Duplicate? ImportReceived(string filename,byte[] data,LinkReceipt receipt)
    {
        CancelImport();
        if(Current?.Data==null)throw new InvalidOperationException("Open a collection archive first.");
        ValidateSize(data.Length);
        LinkTitles.ValidateVirtualConsoleSize(receipt,data.Length);
        var bytes=data.ToArray();
        if(filename!=Path.GetFileName(filename) || filename.Contains('\\') || Digest.Hash(bytes)!=receipt.SaveHash)
            throw new InvalidDataException("Received save changed after review.");
        return ImportBytes(filename,bytes,null,receipt);
    }

    Duplicate? ImportBytes(string path,byte[] bytes,string? game,LinkReceipt? receipt)
    {
        if(Current==null)throw new InvalidOperationException("Open an archive first.");
        if(Path.GetExtension(path).Equals(".dsv",StringComparison.OrdinalIgnoreCase) && bytes.Length!=524410)
            throw new InvalidDataException("Expected a DeSmuME save with its footer.");
        var report=adapter.Read(bytes);
        if(receipt!=null)game=LinkTitles.Game(receipt,report.Format);
        if(game!=null)
        {
            if(!Registry.Default.Games.Any(g=>g.Game==game && g.Format==report.Format && g.Readable))
                throw new InvalidDataException($"This save matches {SaveTitles.Family(report.Format)}. Choose a {game} save.");
            adapter.CheckTitle(report,game);
        }
        var hash=Digest.Hash(bytes);
        var info=new Metadata(Guid.NewGuid(),Path.GetFileName(path),game,report.Format,report.Trainer,report.TrainerId,hash)
            {LinkHistory=receipt==null?null:[receipt],SeparateProfile=Current.AllSaves.Any(s=>s.Info.Hash==hash)};
        var incoming=new Original(info,bytes);
        int generation=Generation(info);
        var matches=Current.Saves.Where(s=>Generation(s.Info)==generation && s.Info.TrainerId==info.TrainerId
            && s.Info.Trainer==info.Trainer).OrderByDescending(s=>s.Info.Hash==hash).ToArray();
        if(matches.Length==0)
        {
            AddSave(Current,incoming,report);
            return null;
        }
        staged=(incoming,report,revision!);
        Conflict=new(info,generation,matches);
        return new(matches[0].Info.Id,info.Filename,hash);
    }

    public void CancelImport()
    {
        staged=null;
        Conflict=null;
    }

    public void KeepBoth()=>Resolve(null);
    public void Overwrite(Guid selected)=>Resolve(selected);

    void Resolve(Guid? selected)
    {
        if(staged is not {} pending || Current==null || pending.Revision!=revision)
            throw new InvalidOperationException("Import again to review the current saves.");
        var next=Current;
        if(selected is Guid id)
        {
            var target=Current.Saves.Single(s=>s.Info.Id==id);
            var info=pending.Incoming.Info;
            if(Generation(target.Info)!=Generation(info) || target.Info.TrainerId!=info.TrainerId || target.Info.Trainer!=info.Trainer)
                throw new InvalidOperationException("Select a matching trainer.");
            next=Retain(Current,target,"Previous");
        }
        AddSave(next,pending.Incoming,pending.Report);
    }

    void AddSave(Collection collection,Original incoming,Analysis report)
    {
        var next=collection with { Saves=[..collection.Saves,incoming] };
        if(collection.Data is {} existing && adapter is IEntityCapture capture)
        {
            var graph=existing.ForAppend();
            capture.Capture(incoming,report,graph);
            next=next with { Data=graph };
        }
        Publish(next);
    }

    static Collection Retain(Collection collection,Original target,string reason)=>collection with
    {
        Saves=collection.Saves.Where(s=>s.Info.Id!=target.Info.Id).ToArray(),
        Retained=[..collection.Retained,target with {Info=target.Info with {RetainedAs=reason}}]
    };

    public void RemoveSave(Guid id,bool confirmPermanent=false)
    {
        var original=Current!.Saves.Single(s=>s.Info.Id==id);
        if(Current.References(id))
        {
            Publish(Retain(Current,original,"Removed"));
            return;
        }
        if(!confirmPermanent)throw new InvalidOperationException("Confirm permanent deletion first.");
        DeleteSavePermanently(id);
    }

    public void DeleteSavePermanently(Guid id)=>Delete(new(id,[],DateTimeOffset.UtcNow));
    public void Release(Guid[] ids)=>Delete(new(null,ids.ToArray(),DateTimeOffset.UtcNow));

    void Delete(PermanentDeletion request)
    {
        var next=request.Apply(Current!);
        if(next.Data is {} graph && adapter is IWorkingSave writer)
            foreach(var save in next.AllSaves)
                if((save.Info.TradeDex!=null || HasWorkingHistory(graph,save.Info.Id))
                    && !(save.WorkingBytes??save.Bytes).AsSpan().SequenceEqual(Rebuild(writer,graph,save)))
                    throw new InvalidDataException("Deletion would change a surviving working save.");
        Publish(next);
    }

    public void RestoreSave(Guid id)
    {
        var copy=Current!.Retained.Single(s=>s.Info.Id==id);
        Publish(Current with
        {
            Saves=[..Current.Saves,copy with {Info=copy.Info with {RetainedAs=null}}],
            Retained=Current.Retained.Where(s=>s.Info.Id!=id).ToArray()
        });
    }
}
