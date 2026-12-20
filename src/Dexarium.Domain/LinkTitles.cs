using System.Globalization;

namespace Dexarium.Domain;

public static class LinkTitles
{
    public record VcLayout(string Game,string Format,int Size,string Filename="sav.dat");
    public static VcLayout? VirtualConsole(string titleId)=>titleId.ToUpperInvariant() switch {
        "0004000000171000"=>new("Red","gb-rb",32768),"0004000000171100"=>new("Blue","gb-rb",32768),
        "0004000000171200"=>new("Yellow","gb-y",32768),"0004000000172600"=>new("Gold","gb-gs",32784),
        "0004000000172700"=>new("Silver","gb-gs",32784),"0004000000172800"=>new("Crystal","gb-c",32784),_=>null};
    public static void ValidateVirtualConsoleSize(LinkReceipt receipt,int size)
    {
        if(VirtualConsole(receipt.TitleId) is {} vc && size!=vc.Size){
            var error=new InvalidDataException($"{vc.Game} Virtual Console requires the complete {vc.Size}-byte {vc.Filename}; received {size}. Nothing was truncated or imported.");
            error.Data["VC title"]=receipt.TitleId;error.Data["VC received bytes"]=size;
            throw error;
        }
    }
    // Native Link sends the four-byte DS cartridge code in the low title-ID bytes.
    // The last byte is the region. Treat this as sender provenance, not proof of origin.
    public static string? Game(LinkReceipt receipt,string format)
    {
        if(VirtualConsole(receipt.TitleId) is {} vc){
            if(format!=vc.Format)throw new InvalidDataException("The Virtual Console title and save layout disagree.");
            return vc.Game;
        }
        if(receipt.TitleId.Length!=16 || !ulong.TryParse(receipt.TitleId,NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture,out ulong id) || (byte)id is not
            ((byte)'E' or (byte)'S' or (byte)'K' or (byte)'J' or (byte)'I' or (byte)'D' or (byte)'F' or (byte)'O'))return null;
        string? game=(id>>8) switch {0x49504B=>"HeartGold",0x495047=>"SoulSilver",_=>null};
        if(game!=null && format!="ds-hgss")
            throw new InvalidDataException("The cartridge title and HGSS save layout disagree.");
        return game;
    }
}
