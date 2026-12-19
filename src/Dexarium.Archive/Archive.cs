using Dexarium.Domain;
using System.IO.Compression;
using System.Text.Json;

namespace Dexarium.Archive;

public sealed class ZipStore(ICatalog catalog) : IArchive, IRecovery
{
    record Item(string Path, int Size, string Sha256);
    record Manifest(int Version, Guid ArchiveId, int Schema, Item[] Files);
    static readonly JsonSerializerOptions Strict = new()
    {
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
    };
    const string Graph = "collection.json";
    static string Entity(string hash) => $"entities/{hash}.bin";
    static string Working(Guid id) => $"saves/{id:D}/working.bin";
    const string Index = "database/catalog.sqlite";
    const int Limit = 64 * 1024 * 1024;
    static string Blob(Guid id) => $"saves/{id:D}/original.bin";

    static byte[] Read(ZipArchiveEntry entry, int max)
    {
        if (entry.Length > max) throw new InvalidDataException("Entry exceeds limit.");
        using var stream = entry.Open();
        var data = new byte[entry.Length];
        stream.ReadExactly(data);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Length mismatch.");
        return data;
    }

    static bool ValidName(string name) => !string.IsNullOrWhiteSpace(name)
        && name is not "." and not ".." && name == Path.GetFileName(name)
        && !name.Contains((char)92) && !name.Contains((char)0);

    public Collection Open(string path)
    {
        try { return Decode(path); }
        catch (Exception e) when (e is JsonException or ArgumentException or NullReferenceException or EndOfStreamException)
        {
            throw new InvalidDataException("Malformed archive or unsupported metadata.",e);
        }
    }

    static Collection Decode(string path)
    {
        if (new FileInfo(path).Length > Limit) throw new InvalidDataException("Archive exceeds 64 MiB.");
        using var zip = ZipFile.OpenRead(path);
        var entries = zip.Entries.ToDictionary(e => e.FullName);
        byte[] Take(string name, int max) => entries.Remove(name, out var e) ? Read(e, max)
            : throw new InvalidDataException($"Missing {name}.");
        var manifest = Take("manifest.json", 4 * 1024 * 1024);
        if (Digest.Hash(manifest) != zip.Comment) throw new InvalidDataException("Manifest checksum failed.");
        var m = JsonSerializer.Deserialize<Manifest>(manifest,Strict);
        if (m is not { Version: 1 or 2, Files: not null } || m.Schema!=m.Version || m.ArchiveId == Guid.Empty
            || m.Files.Length > (m.Version==1 ? 1026 : 16000))
            throw new InvalidDataException("Unsupported manifest.");
        var files = new Dictionary<string,byte[]>();
        long remaining = Limit;
        foreach (var item in m.Files)
        {
            int cap = item.Path switch
            {
                Graph or Index => 24 * 1024 * 1024,
                "catalog.json" => 1024 * 1024,
                _ => m.Version == 1 ? 32768 : 16 * 1024 * 1024
            };
            var data = Take(item.Path,cap);
            if ((remaining -= data.Length) < 0 || data.Length != item.Size || Digest.Hash(data) != item.Sha256)
                throw new InvalidDataException($"Inventory check failed for {item.Path}.");
            files.Add(item.Path, data);
        }
        if (!files.Remove(Index, out var db) || !db.AsSpan().StartsWith("SQLite format 3\0"u8))
            throw new InvalidDataException("Missing SQLite catalog.");
        if (!files.Remove("catalog.json", out var catalogBytes)) throw new InvalidDataException("Missing save catalog.");
        var saves = JsonSerializer.Deserialize<Metadata[]>(catalogBytes,Strict) ?? throw new InvalidDataException();
        if (saves.Length>1024) throw new InvalidDataException("Too many saves.");
        var originals = new List<Original>();
        var ids = new HashSet<Guid>();
        var hashes = new HashSet<string>();
        foreach (var info in saves)
        {
            if (info.Id == Guid.Empty || !ids.Add(info.Id) || !files.Remove(Blob(info.Id), out var data)
                || info.Hash != Digest.Hash(data) || !info.SeparateProfile && !hashes.Add(info.Hash)
                || info.RetainedAs is not (null or "Removed" or "Previous")
                || !ValidName(info.Filename)
                || (info.Aliases is {} names && (names.Any(n => !ValidName(n) || n == info.Filename)
                    || names.Distinct().Count() != names.Length)))
                throw new InvalidDataException("Invalid save metadata.");
            byte[]? working = null;
            if (m.Version==2 && files.Remove(Working(info.Id),out working) && working.Length==0)
                throw new InvalidDataException("Empty working save.");
            originals.Add(new(info,data,working));
        }
        var collection = new Collection(m.ArchiveId, originals.Where(s=>s.Info.RetainedAs==null).ToArray(),m.Version)
        {
            SourceCatalog=catalogBytes,
            Retained=originals.Where(s=>s.Info.RetainedAs!=null).ToArray()
        };
        if (m.Version==2)
        {
            if (!files.Remove(Graph,out var graphBytes)) throw new InvalidDataException("Missing collection.");
            var graph = JsonSerializer.Deserialize<CollectionData>(graphBytes,Strict) ?? throw new InvalidDataException();
            foreach (var hash in graph.Representations.Select(r=>r.Sha256).Distinct())
            {
                if (!files.Remove(Entity(hash),out var binary)) throw new InvalidDataException("Missing Pokémon bytes.");
                graph.Binaries.Add(hash,binary);
            }
            graph.Validate(collection.AllSaves);
            collection = collection with { Data=graph };
        }
        if (files.Count + entries.Count != 0) throw new InvalidDataException("Unexpected entries.");
        return collection;
    }

    static byte[] CatalogBytes(Collection value)
    {
        var normalized=JsonSerializer.SerializeToUtf8Bytes(value.AllSaves.Select(s=>s.Info));
        if (value.SourceCatalog is not {} source) return normalized;
        // Keep legacy optional fields absent and preserve original JSON spelling on migration.
        var stored=JsonSerializer.Deserialize<Metadata[]>(source,Strict);
        return normalized.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(stored)) ? source : normalized;
    }

    public void Publish(string path, Collection value, string? expectedHash)
    {
        if (value.Saves.Any(s=>s.Info.RetainedAs!=null) || value.Retained.Any(s=>s.Info.RetainedAs==null))
            throw new InvalidDataException("Inconsistent recovery metadata.");
        if (value.Version is not (1 or 2) || (value.Version==2) != (value.Data!=null)
            || (value.Version==1 && value.AllSaves.Any(s=>s.WorkingBytes!=null)))
            throw new InvalidDataException("Incompatible archive data.");
        if (expectedHash != null && Digest.Hash(File.ReadAllBytes(path))!=expectedHash)
            throw new IOException("Archive changed externally. Reopen it first.");
        if (!value.ExportOnly && expectedHash != null && value.Data is {} current)
            value = value with { Data = current with { Backups = [..current.Backups,new(DateTimeOffset.UtcNow,expectedHash)] } };
        value.Data?.Validate(value.AllSaves);
        string temp = path + "." + Guid.NewGuid() + ".tmp";
        using var guard = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
            {
                using (var zip = new ZipArchive(file, ZipArchiveMode.Create, true))
                {
                    var inventory = new List<Item>();
                    void Write(string name, byte[] data)
                    {
                        using var output = zip.CreateEntry(name).Open();
                        output.Write(data);
                        inventory.Add(new(name, data.Length, Digest.Hash(data)));
                    }
                    Write("catalog.json", CatalogBytes(value));
                    Write(Index, catalog.Build(value));
                    foreach (var s in value.AllSaves)
                    {
                        Write(Blob(s.Info.Id),s.Bytes);
                        if (s.WorkingBytes != null && !s.Bytes.AsSpan().SequenceEqual(s.WorkingBytes))
                            Write(Working(s.Info.Id),s.WorkingBytes);
                    }
                    if (value.Data is {} graph)
                    {
                        Write(Graph,JsonSerializer.SerializeToUtf8Bytes(graph));
                        foreach (var (hash,bytes) in graph.Binaries) Write(Entity(hash),bytes);
                    }
                    var manifest = JsonSerializer.SerializeToUtf8Bytes(new Manifest(value.Version, value.Id, value.Version, inventory.ToArray()));
                    Write("manifest.json", manifest);
                    zip.Comment = Digest.Hash(manifest);
                }
                file.Flush(true);
            }
            var check = Open(temp);
            if (check.Id != value.Id || check.Version!=value.Version
                || !CatalogBytes(value).AsSpan().SequenceEqual(check.SourceCatalog)
                || !JsonSerializer.SerializeToUtf8Bytes(check.Data).AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(value.Data))
                || !check.AllSaves.Zip(value.AllSaves).All(pair=>pair.First.Bytes.AsSpan().SequenceEqual(pair.Second.Bytes)
                    && (pair.First.WorkingBytes??pair.First.Bytes).AsSpan().SequenceEqual(pair.Second.WorkingBytes??pair.Second.Bytes))
                || !JsonSerializer.SerializeToUtf8Bytes(check.AllSaves.Select(s => s.Info))
                .AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(value.AllSaves.Select(s => s.Info))))
                throw new InvalidDataException("Staged archive mismatch.");
            if (expectedHash == null) File.Move(temp, path);
            else
            {
                if (Digest.Hash(File.ReadAllBytes(path)) != expectedHash)
                    throw new IOException("Archive changed externally. Reopen it first.");
                // Check immutable evidence before either revision can be published.
                var prior = Open(path);
                if (prior.Id != value.Id || prior.Version!=value.Version) throw new IOException("Archive identity or version changed.");
                if(value.Deletion is {} deletion)
                {
                    // Only accept the exact deletion replayed from the verified previous revision.
                    var expected=deletion.Apply(prior);
                    var graph=value.Data==null?null:value.Data with {Backups=expected.Data!.Backups};
                    if(value.ExportOnly || !CatalogBytes(expected).AsSpan().SequenceEqual(CatalogBytes(value))
                        || JsonSerializer.Serialize(expected.Data)!=JsonSerializer.Serialize(graph)
                        || !expected.AllSaves.Zip(value.AllSaves).All(pair=>
                            (pair.First.WorkingBytes??pair.First.Bytes).AsSpan().SequenceEqual(pair.Second.WorkingBytes??pair.Second.Bytes)))
                        throw new InvalidDataException("Deletion changed unrelated data.");
                    prior=expected;
                }
                var nextSaves=value.AllSaves.ToDictionary(s=>s.Info.Id);
                foreach (var s in prior.AllSaves)
                {
                    if (!nextSaves.TryGetValue(s.Info.Id,out var next))
                    {
                        throw new InvalidDataException("Original save cannot be removed without confirmation.");
                    }
                    if(next.Info.Hash!=s.Info.Hash)
                        throw new InvalidDataException("Original save cannot be replaced.");
                    if((next.Info.RetainedAs!=null || s.Info.RetainedAs!=null) &&
                        !(s.WorkingBytes??s.Bytes).AsSpan().SequenceEqual(next.WorkingBytes??next.Bytes))
                        throw new InvalidDataException("Recovery save changed.");
                }
                if (prior.Data is {} previous)
                {
                    var nextReps=value.Data!.Representations.ToDictionary(r=>r.Id);
                    foreach (var r in previous.Representations)
                        if (!nextReps.TryGetValue(r.Id,out var next) || JsonSerializer.Serialize(r)!=JsonSerializer.Serialize(next))
                            throw new InvalidDataException("Existing representations are immutable.");
                    if (!(previous.DeletedSaves??[]).SequenceEqual(value.Data.DeletedSaves??[])
                        || !(previous.ReleasedSlots??[]).SequenceEqual(value.Data.ReleasedSlots??[])
                        || previous.Created!=value.Data.Created
                        || !value.Data.Migrations.SequenceEqual(previous.Migrations)
                        || !value.Data.Backups.SkipLast(value.ExportOnly?0:1).SequenceEqual(previous.Backups)
                        || !value.Data.History.Take(previous.History.Count).SequenceEqual(previous.History))
                        throw new InvalidDataException("Provenance is append-only.");
                }
                bool SameSaves()=>prior.AllSaves.Length==value.AllSaves.Length &&
                    prior.AllSaves.Zip(value.AllSaves).All(pair=>pair.First.Info.Id==pair.Second.Info.Id &&
                        (pair.First.WorkingBytes??pair.First.Bytes).AsSpan().SequenceEqual(pair.Second.WorkingBytes??pair.Second.Bytes)) &&
                    CatalogBytes(prior).AsSpan().SequenceEqual(CatalogBytes(value));
                if(value.ExportOnly)
                {
                    var old=prior.Data??throw new InvalidDataException();
                    if(JsonSerializer.Serialize(value.Data! with {History=old.History})!=JsonSerializer.Serialize(old)
                        || !value.Data!.History.Skip(old.History.Count).All(h=>h.Action is "ExportEK7" or "ExportPK7" or "ExportEK6" or "ExportPK6" or "ExportEK5" or "ExportPK5" or "ExportEK4" or "ExportPK4" or "ExportPK3" or "ExportPK1" or "ExportOriginal")
                        || !SameSaves())
                        throw new InvalidDataException("Export may only append export events.");
                    if(HashFile(path)!=expectedHash)throw new IOException("Archive changed externally.");
                    File.Move(temp,path,true);
                    return;
                }
                if(value.Deletion==null && (prior.Data==null || JsonSerializer.Serialize(value.Data! with {Backups=prior.Data.Backups})==
                    JsonSerializer.Serialize(prior.Data)) && SameSaves())return;
                Rotate(path,temp,prior,expectedHash);
            }
        }
        finally { File.Delete(temp); }
    }

    static string HashFile(string path)=>Digest.Hash(File.ReadAllBytes(path));

    void Rotate(string path,string temp,Collection prior,string expected)
    {
        var backup=Path.ChangeExtension(path,"previous.dexarium");
        if(new FileInfo(backup).LinkTarget!=null || Directory.Exists(backup))
            throw new IOException("Recovery path is occupied.");
        string? previous=null;
        if(File.Exists(backup))
        {
            var old=Open(backup);
            previous=HashFile(backup);
            if(old.Id!=prior.Id || old.Version!=prior.Version ||
                (prior.Data!=null && !prior.Data.Backups.Any(b=>b.Sha256==previous)))
                throw new IOException("Unrelated recovery file. Choose another archive name.");
        }
        string stage=temp+".recovery.dexarium";
        bool committed=false;
        try
        {
            using(var output=new FileStream(stage,FileMode.CreateNew,FileAccess.Write))
            using(var input=File.OpenRead(path))
            {
                input.CopyTo(output);
                output.Flush(true);
            }
            if(HashFile(stage)!=expected || HashFile(path)!=expected)
                throw new IOException("Recovery verification failed.");
            var verified=HashFile(temp);
            File.Move(temp,path,true);
            committed=true;
            // An interruption leaves the verified old revision in the recovery file.
            if(HashFile(path)!=verified)throw new IOException("Archive changed after publication. Keep the recovery file.");
            try
            {
                if(previous!=null && HashFile(backup)!=previous)return;
                File.Move(stage,backup,previous!=null);
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
            {
                // Commit succeeded. Retain the staged copy separately if rotation is blocked.
                System.Diagnostics.Trace.TraceWarning($"Recovery copy retained at {stage}: {ex.Message}");
            }
        }
        finally { if(!committed)File.Delete(stage); }
    }

    public int Cleanup(string path,string revision)
    {
        using var guard=new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        var current=Open(path);
        var backup=Path.ChangeExtension(path,"previous.dexarium");
        var known=current.Data?.Backups.Select(b=>b.Sha256).ToHashSet()??[];
        if(!File.Exists(backup) || new FileInfo(backup).LinkTarget!=null || Open(backup).Id!=current.Id
            || !known.Contains(HashFile(backup)) || HashFile(path)!=revision)
            throw new IOException("A verified active archive and previous revision are required.");
        var retained=HashFile(backup);
        int count=0;
        var dir=Path.GetDirectoryName(Path.GetFullPath(path))!;
        foreach(var file in Directory.EnumerateFiles(dir,$"{current.Id}.*.previous.dexarium"))
        {
            var info=new FileInfo(file);
            if(info.LinkTarget!=null || info.Length>Limit || file==Path.GetFullPath(backup)
                || file==Path.GetFullPath(path))continue;
            var hash=HashFile(file);
            if(info.Name!=$"{current.Id}.{hash}.previous.dexarium" || !known.Contains(hash))continue;
            var candidate=Open(file);
            if(candidate.Id!=current.Id || candidate.Version!=current.Version)continue;
            if(HashFile(path)!=revision || HashFile(backup)!=retained || HashFile(file)!=hash)
                throw new IOException("Archive changed. Cleanup stopped.");
            File.Delete(file);
            count++;
        }
        return count;
    }
}
