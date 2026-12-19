using Dexarium.Domain;
using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Dexarium.SpriteCatalog;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum Orientation { Front, Back }
public record Asset(string Id, int Species, string? Form, [property:JsonRequired] bool Shiny, [property:JsonRequired] Orientation Orientation,
    string Path, string Source, string? Creator, string License, string Version, string Sha256, string? Gender=null);
public record Sprite(Asset Asset, byte[] Bytes, int Width, int Height)
{
    public int Scale(int available) => Math.Max(1, available / Math.Max(Width, Height));
}
public interface ISpriteCatalog
{
    Sprite GetSprite(int species, string? form = null, bool shiny = false, Orientation orientation = Orientation.Front,string? gender=null);
}

public sealed class Catalog : ISpriteCatalog
{
    readonly Dictionary<(int,string?,bool,Orientation,string?),Sprite> cache = [];
    readonly Sprite fallback;
    public int Count => cache.Count;

    public Catalog(string? pack = null)
    {
        static Stream Resource(string name) => typeof(Catalog).Assembly.GetManifestResourceStream(name)!;
        using var manifest = Resource("manifest.json");
        var placeholder = JsonSerializer.Deserialize<Asset[]>(manifest)!.Single();
        using var png = Resource(placeholder.Path);
        fallback = Load(placeholder,png);
        if (pack == null) return;
        using var file = File.OpenRead(Path.Combine(pack,"manifest.json"));
        if (file.Length > 4_000_000) throw new InvalidDataException("Pack index too large.");
        var ids = new HashSet<string>();
        var keys = new HashSet<(int,string?,bool,Orientation,string?)>();
        long budget = 128 * 1024 * 1024;
        foreach (var a in JsonSerializer.Deserialize<Asset[]>(file) ?? throw new InvalidDataException())
        {
            if (a is null || string.IsNullOrWhiteSpace(a.Id) || !ids.Add(a.Id) || string.IsNullOrWhiteSpace(a.Version)
                || !keys.Add((a.Species,a.Form,a.Shiny,a.Orientation,a.Gender))
                || !Enum.IsDefined(a.Orientation) || a.Sha256 is not {Length:64} || !a.Sha256.All(char.IsAsciiHexDigitUpper)
                || a.Species <= 0 || string.IsNullOrWhiteSpace(a.Path) || a.Path.Contains((char)92) || a.Path != Path.GetFileName(a.Path) || !a.Path.EndsWith(".png")
                || string.IsNullOrWhiteSpace(a.License) || (string.IsNullOrWhiteSpace(a.Source) && string.IsNullOrWhiteSpace(a.Creator)))
                throw new InvalidDataException("Invalid sprite entry.");
            string path = Path.Combine(pack,a.Path);
            if (!File.Exists(path)) continue;
            if (new FileInfo(path).LinkTarget != null) throw new InvalidDataException("Sprite links are unsupported.");
            using var image = File.OpenRead(path);
            if ((budget -= image.Length) < 0) throw new InvalidDataException("Pack too large.");
            cache.Add((a.Species,a.Form,a.Shiny,a.Orientation,a.Gender), Load(a,image));
        }
    }
    static Sprite Load(Asset a, Stream file)
    {
        if (file.Length is < 33 or > 1048576) throw new InvalidDataException("Invalid PNG length.");
        byte[] bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        int w = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16));
        int h = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20));
        if (w is < 1 or > 512 || h is < 1 or > 512 || Digest.Hash(bytes) != a.Sha256
            || !bytes.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})
            || !bytes.AsSpan(12,4).SequenceEqual("IHDR"u8) || !bytes.AsSpan(bytes.Length-8,4).SequenceEqual("IEND"u8))
            throw new InvalidDataException("Invalid sprite dimensions or hash.");
        return new(a,bytes,w,h);
    }
    public Sprite GetSprite(int species, string? form = null, bool shiny = false, Orientation orientation = Orientation.Front,string? gender=null)
    {
        // Custom packs may deliberately use the original spelling.
        if(cache.TryGetValue((species,form,shiny,orientation,gender),out var exact))return exact;
        if(cache.TryGetValue((species,form,shiny,orientation,null),out exact))return exact;
        var key=SpriteNames.Canonical(species,form);
        return cache.GetValueOrDefault((species,key,shiny,orientation,gender))
            ?? cache.GetValueOrDefault((species,key,shiny,orientation,null),fallback);
    }
}
