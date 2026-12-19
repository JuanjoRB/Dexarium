using Dexarium.Domain;

namespace Dexarium.Presentation;

public sealed record AtlasGame(Capability Title,Original[] Saves)
{
    public bool Owned=>Saves.Length>0;
}

public sealed class SaveAtlas
{
    static readonly Capability[] titles=Registry.Default.Games.Where(g=>g.Recognized && g.Readable).ToArray();
    public AtlasGame[] Games {get;}
    public Original[] Unlabeled {get;}
    public int Collected=>Games.Count(g=>g.Owned);

    public static string[] Candidates(Metadata info)=>titles
        .Where(g=>g.Format==info.Format && (info.Game==null || info.Game==g.Game))
        .Select(g=>g.Game).ToArray();

    public SaveAtlas(IEnumerable<Original> saves)
    {
        // A shared layout is evidence for a family, never for both titles.
        var groups=saves.ToLookup(s=>Candidates(s.Info) is [var game]?game:null);
        Games=titles.Select(g=>new AtlasGame(g,groups[g.Game].ToArray())).ToArray();
        Unlabeled=groups[null].ToArray();
    }
}
