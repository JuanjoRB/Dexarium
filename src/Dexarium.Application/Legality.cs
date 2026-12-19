using Dexarium.Domain;

namespace Dexarium.Application;

public sealed partial class Library
{
    public LegalityResult CheckLegality(string format,byte[] bytes)=>
        codec is ILegalityEngine engine?engine.CheckLegality(format,bytes):
            LegalityResult.Unavailable("Legality checks are unavailable.");

    public LegalityResult CheckSlot(Original save,Analysis report,Monster member)
    {
        if(adapter is not ILegalitySource source || report.Format!=save.Info.Format || !report.Pokemon.Contains(member))
            return LegalityResult.Unavailable("Unsupported save or slot.");
        try
        {
            var slot=source.ReadSlot(save.WorkingBytes??save.Bytes,report,member);
            return CheckLegality(slot.Format,slot.Bytes);
        }
        catch(InvalidDataException){return LegalityResult.Unavailable("Unsupported slot data.");}
    }

    public LegalityEntry[] ScanLegality(Original save)
    {
        var report=Analyze(save);
        if(adapter is ILegalitySource source && report.Format==save.Info.Format)
            return source.ReadAll(save.WorkingBytes??save.Bytes,report).Select(x=>new LegalityEntry(x.Member,
                new(save.Info.Id,x.Member.Box,x.Member.Slot),CheckLegality(x.Format,x.Bytes))).ToArray();
        return report.Pokemon.Select(m=>new LegalityEntry(m,new(save.Info.Id,m.Box,m.Slot),
            CheckSlot(save,report,m))).ToArray();
    }
}
