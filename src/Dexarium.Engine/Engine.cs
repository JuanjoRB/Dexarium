using Dexarium.Domain;
using PKHeX.Core;

namespace Dexarium.Engine;

public sealed partial class PkhexEngine : IPokemonEngine, IEntityCodec, ITransferCodec
{
    public Analysis Analyze(byte[] input)
    {
        if(input.Length is not (32768 or 32784))return SparseSave.Open(input).Report;
        if (!SaveUtil.TryGetSaveFile(input.ToArray(), out var parsed))
            throw new InvalidDataException("Select an international 32 KiB Red, Blue, Yellow, Gold, Silver or Crystal save.");
        if(parsed is SAV2 second && !second.Japanese && !second.Korean)return ReadSecond(second);
        if(input.Length==32784)throw new InvalidDataException("The 16-byte clock suffix is supported only for Generation II VC saves; Generation I VC expects 32768 bytes.");
        if(parsed is not SAV1 save || save.Japanese || save.Version is not (GameVersion.RB or GameVersion.YW))
            throw new InvalidDataException("This game or regional layout is unsupported.");
        if (!save.ChecksumsValid) throw new InvalidDataException("Main save checksum failed.");
        if (save.CurrentBox >= save.BoxCount || string.IsNullOrWhiteSpace(save.OT)
            || save.PlayedMinutes > 59 || save.PlayedSeconds > 59)
            throw new InvalidDataException("Invalid trainer, clock or box index.");

        var members = new List<Monster>();
        string Name(int id) => SpeciesName.GetSpeciesName((ushort)id, 2);
        void Add(PKM p, int box, int slot)
        {
            if (!p.Valid || p.Species is 0 or >151) throw new InvalidDataException("Invalid species in occupied slot.");
            members.Add(new Monster(p.Species, Name(p.Species), p.Nickname, box, slot + 1, Shiny: p.IsShiny)
            {
                Training = Training(p),
                Observations = new Attributes(p.Species.ToString(), Trainer:p.OriginalTrainerName,
                    TrainerId:p.TID16.ToString("D5"), Nickname:p.Nickname, Level:p.CurrentLevel, Shiny:p.IsShiny,
                    Moves:[p.Move1.ToString(),p.Move2.ToString(),p.Move3.ToString(),p.Move4.ToString()])
            });
        }
        for (int i = 0; i < save.PartyCount; i++) Add(save.GetPartySlotAtIndex(i), 0, i);
        for (int box = 0; box < save.BoxCount; box++)
        {
            if (box != save.CurrentBox && !save.BoxesInitialized) continue;
            for (int i = 0; i < save.BoxSlotCount; i++)
            {
                var p = save.GetBoxSlotAtIndex(box, i);
                if (p.Species != 0) Add(p, box + 1, i);
            }
        }
        var dex = Enumerable.Range(1, 151).Select(i =>
            new DexEntry(i, Name(i), save.GetSeen((ushort)i), save.GetCaught((ushort)i))).ToArray();
        return new(save.Version==GameVersion.YW?"gb-y":"gb-rb", save.OT, save.TID16,
            $"{save.PlayedHours}:{save.PlayedMinutes:00}:{save.PlayedSeconds:00}", members.ToArray(),
            dex, save.Badges, save.HallOfFameCount, save.IsDaycareOccupied(0),
            Enumerable.Range(0, save.EventFlagCount).Where(save.GetEventFlag).ToArray(), save.CurrentBox + 1);
    }
}
