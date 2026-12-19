using Dexarium.Domain;
using System.Numerics;

namespace Dexarium.Completion;

public interface IProfile
{
    string Id { get; }
    string[] Report(Analysis save);
}

public sealed class Kanto : IProfile
{
    public string Id => "kanto-rb";
    public string[] Report(Analysis s)
    {
        int badges = BitOperations.PopCount((uint)s.Badges);
        string[] names = ["Boulder","Cascade","Thunder","Rainbow","Soul","Marsh","Volcano","Earth"];
        return [
            $"Badges    {badges}/8 · {badges / 8d:P1}    {string.Join(", ", names.Where((_,i) => (s.Badges & (1 << i)) != 0))}",
            $"Pokédex    {s.Dex.Count(x => x.Seen)} seen · {s.Dex.Count(x => x.Owned)} caught / {s.Dex.Length}",
            $"Collection    {s.Pokemon.Select(p => p.Species).Distinct().Count()} unique species in party and PC",
            $"Story    {s.HallEntries} Hall of Fame entries · overall progress unverified",
            "Postgame    Unverified",
            $"Day care    {(s.Daycare ? "Occupied" : "Empty")} · Active box {s.ActiveBox}",
            $"Set event flags (hex)    {string.Join(" ", s.SetFlags.Select(x => x.ToString("X3")))}"
        ];
    }
}
