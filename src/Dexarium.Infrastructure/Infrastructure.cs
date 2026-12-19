using Dexarium.Domain;
using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace Dexarium.Infrastructure;

public sealed class SqliteCatalog : ICatalog
{
    const string V1 = """
        CREATE TABLE saves(id TEXT PRIMARY KEY, filename TEXT, game TEXT, format TEXT, trainer TEXT, trainerId INTEGER, sha256 TEXT, retainedAs TEXT);
        PRAGMA user_version=1;
        """;
    const string V2 = """
        ALTER TABLE saves RENAME TO SaveFile;
        ALTER TABLE SaveFile ADD COLUMN WorkingHash TEXT;
        CREATE TABLE ArchiveMetadata(Id TEXT PRIMARY KEY, Created TEXT NOT NULL, SchemaVersion INTEGER NOT NULL);
        CREATE TABLE MigrationHistory(At TEXT, FromVersion INTEGER, ToVersion INTEGER, SourceHash TEXT);
        CREATE TABLE BackupHistory(At TEXT, Sha256 TEXT);
        CREATE TABLE Pokemon(
            Id TEXT PRIMARY KEY, Created TEXT NOT NULL, Status TEXT NOT NULL, Preferred TEXT NOT NULL,
            Tags TEXT, Favorite INTEGER NOT NULL,
            FOREIGN KEY(Preferred,Id) REFERENCES PokemonRepresentation(Id,PokemonId) DEFERRABLE INITIALLY DEFERRED);
        CREATE TABLE PokemonBinaryData(Sha256 TEXT PRIMARY KEY, Size INTEGER NOT NULL CHECK(Size>0), Path TEXT UNIQUE NOT NULL);
        CREATE TABLE PokemonRepresentation(
            Id TEXT PRIMARY KEY, PokemonId TEXT NOT NULL REFERENCES Pokemon(Id),
            Kind TEXT NOT NULL, ParentId TEXT, Format TEXT NOT NULL, Generation INTEGER, Game TEXT, Species TEXT, Form TEXT,
            Attributes TEXT NOT NULL, Sha256 TEXT NOT NULL REFERENCES PokemonBinaryData(Sha256),
            SaveId TEXT REFERENCES SaveFile(id), SourceBox INTEGER, SourceSlot INTEGER,
            UNIQUE(Id,PokemonId), FOREIGN KEY(ParentId,PokemonId) REFERENCES PokemonRepresentation(Id,PokemonId));
        CREATE UNIQUE INDEX one_original ON PokemonRepresentation(PokemonId) WHERE Kind='Original';
        CREATE INDEX by_species ON PokemonRepresentation(Species,Form);
        CREATE INDEX by_source ON PokemonRepresentation(SaveId,SourceBox,SourceSlot);
        CREATE TABLE StorageBox(Id TEXT PRIMARY KEY, Name TEXT NOT NULL, Capacity INTEGER NOT NULL CHECK(Capacity>0), Retired INTEGER NOT NULL DEFAULT 0);
        CREATE TABLE StorageSlot(Id TEXT PRIMARY KEY, BoxId TEXT NOT NULL REFERENCES StorageBox(Id),
            Position INTEGER NOT NULL CHECK(Position>0), UNIQUE(BoxId,Position));
        CREATE TABLE PokemonLocation(
            Id TEXT PRIMARY KEY, PokemonId TEXT NOT NULL REFERENCES Pokemon(Id), Kind TEXT NOT NULL,
            Since TEXT NOT NULL, Until TEXT, SlotId TEXT REFERENCES StorageSlot(Id), SaveId TEXT REFERENCES SaveFile(id),
            UNIQUE(Id,PokemonId), CHECK((Kind='Bank')=(SlotId IS NOT NULL)));
        CREATE UNIQUE INDEX one_current ON PokemonLocation(PokemonId) WHERE Until IS NULL;
        CREATE UNIQUE INDEX one_occupant ON PokemonLocation(SlotId) WHERE Until IS NULL AND SlotId IS NOT NULL;
        CREATE TABLE PokemonHistory(
            Id TEXT PRIMARY KEY, PokemonId TEXT NOT NULL REFERENCES Pokemon(Id), RepresentationId TEXT NOT NULL,
            Action TEXT NOT NULL, At TEXT NOT NULL, Source TEXT, Destination TEXT,
            DestinationSave TEXT REFERENCES SaveFile(id), DestinationBox INTEGER, DestinationSlot INTEGER, Warning TEXT,
            FOREIGN KEY(RepresentationId,PokemonId) REFERENCES PokemonRepresentation(Id,PokemonId),
            FOREIGN KEY(Source,PokemonId) REFERENCES PokemonLocation(Id,PokemonId),
            FOREIGN KEY(Destination,PokemonId) REFERENCES PokemonLocation(Id,PokemonId));
        CREATE INDEX history_by_identity ON PokemonHistory(PokemonId,At);
        PRAGMA user_version=2;
        """;

    public byte[] Build(Collection archive)
    {
        string path = Path.GetTempFileName();
        try
        {
            using (var db = new SqliteConnection(new SqliteConnectionStringBuilder
                   { DataSource=path, Pooling=false, ForeignKeys=true }.ToString()))
            {
                db.Open();
                using var tx=db.BeginTransaction();
                using var cmd=db.CreateCommand();
                cmd.Transaction=tx;
                void Execute(string sql, params object?[] values)
                {
                    cmd.CommandText=sql;
                    cmd.Parameters.Clear();
                    for(int i=0;i<values.Length;i++)
                        cmd.Parameters.AddWithValue("$"+i,values[i] switch
                        {
                            Guid id => id.ToString(),
                            DateTimeOffset time => time.ToString("O"),
                            null => DBNull.Value,
                            _ => values[i]!
                        });
                    cmd.ExecuteNonQuery();
                }
                Execute(V1);
                foreach(var s in archive.AllSaves)
                {
                    var m=s.Info;
                    Execute("INSERT INTO saves VALUES ($0,$1,$2,$3,$4,$5,$6,$7)",
                        m.Id,m.Filename,m.Game,m.Format,m.Trainer,m.TrainerId,m.Hash,m.RetainedAs);
                }
                if (archive.Version==2 && archive.Data is {} graph)
                {
                    Execute(V2);
                    // Historical foreign keys retain only the ID and game, never a save payload.
                    foreach(var s in graph.DeletedSaves??[])
                        Execute("INSERT INTO SaveFile(id,game,retainedAs) VALUES ($0,$1,'Deleted')",s.Id,s.Game);
                    foreach(var s in archive.AllSaves)
                        Execute("UPDATE SaveFile SET WorkingHash=$0 WHERE id=$1",
                            Digest.Hash(s.WorkingBytes??s.Bytes),s.Info.Id);
                    Execute("INSERT INTO ArchiveMetadata VALUES ($0,$1,2)",archive.Id,graph.Created);
                    foreach(var m in graph.Migrations)
                        Execute("INSERT INTO MigrationHistory VALUES ($0,$1,$2,$3)",m.At,m.From,m.To,m.SourceHash);
                    foreach(var b in graph.Backups)
                        Execute("INSERT INTO BackupHistory VALUES ($0,$1)",b.At,b.Sha256);
                    foreach(var (hash,bytes) in graph.Binaries)
                        Execute("INSERT INTO PokemonBinaryData VALUES ($0,$1,$2)",hash,bytes.Length,$"entities/{hash}.bin");
                    foreach(var p in graph.Pokemon)
                        Execute("INSERT INTO Pokemon VALUES ($0,$1,$2,$3,$4,$5)",
                            p.Id,p.Created,p.Status,p.Preferred,JsonSerializer.Serialize(p.Tags),p.Favorite);
                    foreach(var r in graph.Representations)
                        Execute("INSERT INTO PokemonRepresentation VALUES ($0,$1,$2,$3,$4,$5,$6,$7,$8,$9,$10,$11,$12,$13)",
                            r.Id,r.PokemonId,r.Kind,r.ParentId,r.Format.Id,r.Format.Generation,r.Format.Game,
                            r.Attributes.Species,r.Attributes.Form,JsonSerializer.Serialize(r.Attributes),r.Sha256,
                            r.Source?.SaveId,r.Source?.Box,r.Source?.Slot);
                    foreach(var b in graph.Boxes)
                    {
                        Execute("INSERT INTO StorageBox VALUES ($0,$1,$2,$3)",b.Id,b.Name,b.Slots.Length,b.Retired);
                        foreach(var s in b.Slots)
                            Execute("INSERT INTO StorageSlot VALUES ($0,$1,$2)",s.Id,b.Id,s.Position);
                    }
                    foreach(var l in graph.Locations)
                        Execute("INSERT INTO PokemonLocation VALUES ($0,$1,$2,$3,$4,$5,$6)",
                            l.Id,l.PokemonId,l.Kind,l.Since,l.Until,l.SlotId,l.SaveId);
                    foreach(var h in graph.History)
                        Execute("INSERT INTO PokemonHistory VALUES ($0,$1,$2,$3,$4,$5,$6,$7,$8,$9,$10)",
                            h.Id,h.PokemonId,h.RepresentationId,h.Action,h.At,h.From,h.To,
                            h.Destination?.SaveId,h.Destination?.Box,h.Destination?.Slot,h.Warning);
                }
                cmd.CommandText="PRAGMA foreign_key_check";
                cmd.Parameters.Clear();
                if (cmd.ExecuteScalar()!=null) throw new InvalidDataException("Catalog relationship failure.");
                tx.Commit();
            }
            return File.ReadAllBytes(path);
        }
        finally { File.Delete(path); }
    }
}
