using System.Globalization;

namespace Dexarium.Domain;

public static class LinkTitles
{
    // Native Link sends the four-byte DS cartridge code in the low title-ID bytes.
    // The last byte is the region. Treat this as sender provenance, not proof of origin.
    public static string? Game(LinkReceipt receipt,string format)
    {
        if(receipt.TitleId.Length!=16 || !ulong.TryParse(receipt.TitleId,NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture,out ulong id) || (byte)id is not
            ((byte)'E' or (byte)'S' or (byte)'K' or (byte)'J' or (byte)'I' or (byte)'D' or (byte)'F' or (byte)'O'))return null;
        string? game=(id>>8) switch {0x49504B=>"HeartGold",0x495047=>"SoulSilver",_=>null};
        if(game!=null && format!="ds-hgss")
            throw new InvalidDataException("The cartridge title and HGSS save layout disagree.");
        return game;
    }
}
