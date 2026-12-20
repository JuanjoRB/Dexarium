namespace Dexarium.Domain;

// Fixed diagnostics only. Never attach names, entity fields or binary data.
public enum Gen2ReadCheck
{
    G2_CHECKSUM, G2_CURRENT_BOX, G2_PARTY_COUNT, G2_TRAINER_MISSING,
    G2_PLAYTIME_MINUTES, G2_PLAYTIME_SECONDS, G2_OCCUPIED_SPECIES, G2_OCCUPIED_VALIDITY,
    G2_LIST_COUNT, G2_LIST_TERMINATOR, G2_LIST_OCCUPANCY, G2_SLOT_IDENTITY
}
public static class Gen2ReadFailure
{
    public const string Key="Gen2 read check";
    public const string Message="Generation II read validation failed.";
    public static InvalidDataException Create(Gen2ReadCheck check)
    {
        var error=new InvalidDataException(Message);error.Data[Key]=check;return error;
    }
    public static string Explain(Gen2ReadCheck check)=>check switch {
        Gen2ReadCheck.G2_CHECKSUM=>"The save checksum failed.",
        Gen2ReadCheck.G2_CURRENT_BOX=>"The current PC box index is outside the supported range.",
        Gen2ReadCheck.G2_PARTY_COUNT=>"The party count is outside 1–6.",
        Gen2ReadCheck.G2_TRAINER_MISSING=>"The decoded trainer name is empty.",
        Gen2ReadCheck.G2_PLAYTIME_MINUTES=>"The play-time minutes exceed 59.",
        Gen2ReadCheck.G2_PLAYTIME_SECONDS=>"The play-time seconds exceed 59.",
        Gen2ReadCheck.G2_OCCUPIED_SPECIES=>"An occupied slot has an invalid Generation II species.",
        Gen2ReadCheck.G2_OCCUPIED_VALIDITY=>"An occupied slot failed PKHeX validity checks.",
        Gen2ReadCheck.G2_LIST_COUNT=>"A party or PC list exceeds its capacity.",
        Gen2ReadCheck.G2_LIST_TERMINATOR=>"A party or PC list has an invalid end marker.",
        Gen2ReadCheck.G2_LIST_OCCUPANCY=>"A list count disagrees with its extracted occupied slots.",
        Gen2ReadCheck.G2_SLOT_IDENTITY=>"An occupied record disagrees with its slot entry.",
        _=>"Unknown validation check."};
}
