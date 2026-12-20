using System.Diagnostics;

namespace Dexarium.Link;

public sealed partial class Server
{
    readonly Queue<string> diagnostics=new();
    void Trace(string message)
    {
        lock(diagnostics)
        {
            if(diagnostics.Count==96)diagnostics.Dequeue();
            diagnostics.Enqueue($"{DateTimeOffset.UtcNow:HH:mm:ss.fff}Z  {message}");
        }
    }
    public string DiagnosticLog
    {
        get {lock(diagnostics)return string.Join(Environment.NewLine,diagnostics);}
    }

    static string Reason(Exception ex)
    {
        // Only fixed validator messages can be included. Other exception text can
        // contain paths, attacker-controlled metadata or trainer names.
        if(ex is InvalidDataException)
        {
            if(ex.Message==Dexarium.Domain.Gen2ReadFailure.Message &&
               ex.Data[Dexarium.Domain.Gen2ReadFailure.Key] is Dexarium.Domain.Gen2ReadCheck gen2 && Enum.IsDefined(gen2))
                return $"Generation II rejected · code={gen2} · {Dexarium.Domain.Gen2ReadFailure.Explain(gen2)} Nothing repaired or truncated.";
            if(ex.Data["VC title"] is string title && Dexarium.Domain.LinkTitles.VirtualConsole(title) is {} vc &&
                ex.Data["VC received bytes"] is int received && received>=0)
                return $"{vc.Game} Virtual Console requires the complete {vc.Size}-byte {vc.Filename}; received {received}. Nothing truncated or imported.";
            if(ex.Message=="The Virtual Console title and save layout disagree.")return ex.Message;
            if(ex.Message=="The cartridge title and HGSS save layout disagree.")return ex.Message;
            if(ex.Message=="Generation IV save validation failed." && ex.Data["DS check"] is string dsCheck &&
               dsCheck is ("active general block selection" or "current box" or "party count" or "missing trainer name" or "play-time fields")){
                string Number(string key)=>ex.Data[key] is int value?value.ToString(System.Globalization.CultureInfo.InvariantCulture):"?";
                string Flag(string key)=>ex.Data[key] is bool value?value.ToString():"?";
                return $"Generation IV save rejected · check={dsCheck}, generalMatches={Flag("DS general matches")}, "+
                    $"partyCount={Number("DS party count")}, currentBox={Number("DS current box")}, "+
                    $"minutes={Number("DS minutes")}, seconds={Number("DS seconds")}, trainerPresent={Flag("DS trainer present")}";
            }
            if(ex.Message=="Active DS block header or checksum failed." && ex.Data["DS block"] is string dsBlock &&
               dsBlock is ("general" or "storage")){
                string Number(string key)=>ex.Data[key] is int value?value.ToString(System.Globalization.CultureInfo.InvariantCulture):"?";
                string Flag(string key)=>ex.Data[key] is bool value?value.ToString():"?";
                return $"Generation IV {dsBlock} block rejected · offset={Number("DS block offset")}, "+
                    $"length={Number("DS block length")}, expectedLength={Number("DS expected length")}, "+
                    $"magicValid={Flag("DS magic valid")}, checksumValid={Flag("DS checksum valid")}";
            }
            if(ex.Message=="Unsupported Nintendo DS save structure." && ex.Data["DS bytes"] is int dsBytes)
            {
                string Flag(string key)=>ex.Data[key] is bool value?value.ToString():"?";
                string Footer(int end,string field)=>ex.Data[$"DS footer {end} {field}"] is uint value?$"0x{value:X8}":"?";
                string Block(int end)=>$"size={Footer(end,"size")}, magic={Footer(end,"magic")}";
                return $"Unsupported Nintendo DS save structure · bytes={dsBytes}, allZero={Flag("DS all zero")}, "+
                    $"allFF={Flag("DS all FF")}, halvesIdentical={Flag("DS halves identical")} · "+
                    $"Platinum general A [{Block(0xcf2c)}], storage A [{Block(0x1f110)}], "+
                    $"general B [{Block(0x4cf2c)}], storage B [{Block(0x5f110)}]";
            }
            if(ex.Message is "Expected 512 KiB raw DS data or a DeSmuME footer." or "Unsupported DS layout.")
                return ex.Message;
            if(ex.Message=="Generation VI save validation failed." &&
               ex.Data["Gen6 check"] is string check && check is
                   ("block checksums" or "party count" or "current box" or "play-time fields" or "missing trainer name")){
                string Number(string key)=>ex.Data[key] is int value?value.ToString(System.Globalization.CultureInfo.InvariantCulture):"?";
                string Flag(string key)=>ex.Data[key] is bool value?value.ToString():"?";
                return $"Generation VI save rejected · check={check}, bytes={Number("Gen6 bytes")}, "+
                    $"checksumsValid={Flag("Gen6 checksums")}, partyCount={Number("Gen6 party count")}, "+
                    $"currentBox={Number("Gen6 current box")}, minutes={Number("Gen6 minutes")}, "+
                    $"seconds={Number("Gen6 seconds")}, trainerPresent={Flag("Gen6 trainer present")}";
            }
            if(ex.Message is "Unexpected Generation VI main size." or "Unable to identify the Generation VI main layout.")
                return ex.Message;
            if(ex.Data["PK5 slot"] is string fifthSlot && ex.Message is ("Invalid PK5 checksum or sanity." or "Invalid PK5 species." or "Invalid PK5 validity flags." or "PK5 serialization changed record bytes."))
            {
                string details=ex.Data["PK5 species"] is int species &&
                    ex.Data["PK5 checksum valid"] is bool checksum &&
                    ex.Data["PK5 sanity"] is int sanity &&
                    ex.Data["PK5 record bytes"] is int length &&
                    ex.Data["PK5 raw all zero"] is bool rawZero &&
                    ex.Data["PK5 decrypted all zero"] is bool clearZero
                    ? $"species={species}, checksumValid={checksum}, sanity={sanity}, bytes={length}, rawAllZero={rawZero}, decryptedAllZero={clearZero}"
                    : "Record details unavailable";
                return $"{fifthSlot} · {ex.Message} · {details}";
            }
            if(ex.Data["PK6 slot"] is string slot && ex.Message is ("Invalid PK6 checksum or sanity." or "Invalid PK6 species." or "Incompatible PK6 game or move." or "PK6 serialization changed record bytes."))
            {
                string details=ex.Data["PK6 species"] is int species &&
                    ex.Data["PK6 checksum valid"] is bool checksum &&
                    ex.Data["PK6 sanity"] is int sanity &&
                    ex.Data["PK6 record bytes"] is int length &&
                    ex.Data["PK6 raw all zero"] is bool rawZero &&
                    ex.Data["PK6 decrypted all zero"] is bool clearZero
                    ? $"species={species}, checksumValid={checksum}, sanity={sanity}, bytes={length}, rawAllZero={rawZero}, decryptedAllZero={clearZero}"
                    : "Record details unavailable";
                return $"{slot} · {ex.Message} · {details}";
            }
            if(ex.Data["PK7 slot"] is string seventhSlot && ex.Message is ("Invalid PK7 checksum or sanity." or "Invalid PK7 species." or "Incompatible PK7 game or move." or "PK7 serialization changed record bytes."))
            {
                string details=ex.Data["PK7 species"] is int species &&
                    ex.Data["PK7 checksum valid"] is bool checksum &&
                    ex.Data["PK7 sanity"] is int sanity &&
                    ex.Data["PK7 record bytes"] is int length &&
                    ex.Data["PK7 raw all zero"] is bool rawZero &&
                    ex.Data["PK7 decrypted all zero"] is bool clearZero
                    ? $"species={species}, checksumValid={checksum}, sanity={sanity}, bytes={length}, rawAllZero={rawZero}, decryptedAllZero={clearZero}"
                    : "Record details unavailable";
                return $"{seventhSlot} · {ex.Message} · {details}";
            }
            if(ex.Message.StartsWith("Invalid Alola block:",StringComparison.Ordinal))return "Alola block checksum mismatch";
            if(ex.Message is "Unexpected Alola main size." or "Unable to identify the Alola main layout."
                or "Alola signature does not cover this block table." or "Invalid Alola main signature."
                or "Invalid trainer, party, clock or box in Alola main." or "Invalid Alola registration."
                or "The title and Generation VII save layout disagree.")return ex.Message;
        }
        var method=new StackTrace(ex).GetFrame(0)?.GetMethod();
        return $"{ex.GetType().Name} in {method?.DeclaringType?.Name}.{method?.Name}";
    }
}
