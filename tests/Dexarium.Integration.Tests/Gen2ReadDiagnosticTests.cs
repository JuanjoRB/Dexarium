using System.Net;
using System.Security.Cryptography;
using System.Text;
using Dexarium.Domain;
using Dexarium.Engine;
using Dexarium.Link;
using Dexarium.SaveAdapters;
using PKHeX.Core;

public class Gen2ReadDiagnosticTests
{
    const string PrivateName="HUSH";
    static byte[] Seal(byte[] raw)
    {
        // Synthetic GS fixture only. Runtime received data is never resealed.
        ushort sum=unchecked((ushort)raw.AsSpan(0x2009,0x2D69-0x2009).ToArray().Sum(b=>(int)b));
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(0x2D69),sum);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(raw.AsSpan(0x7E6D),sum);
        return [..raw.AsSpan(0,32768),..Enumerable.Range(0,16).Select(i=>(byte)(0xB0+i))];
    }
    static SAV2 Parsed(byte[] raw){Assert.True(SaveUtil.TryGetSaveFile(raw,out var save));return Assert.IsType<SAV2>(save);}
    static byte[] Broken(Gen2ReadCheck check)
    {
        var raw=TransferTests.Second(trainer:PrivateName);
        var save=Parsed(raw);
        switch(check){
            case Gen2ReadCheck.G2_CHECKSUM:raw[0x2D69]^=1;return [..raw,..new byte[16]];
            case Gen2ReadCheck.G2_CURRENT_BOX:
                var before=save.Data.ToArray();save.CurrentBox=1;var after=save.Data.ToArray();
                int offset=Assert.Single(Enumerable.Range(0,before.Length),i=>before[i]!=after[i]);
                raw[offset]=14;break;
            case Gen2ReadCheck.G2_PARTY_COUNT:raw[0x288A]=0;raw[0x288B]=255;break;
            case Gen2ReadCheck.G2_TRAINER_MISSING:save.OT="";raw=save.Data.ToArray();break;
            case Gen2ReadCheck.G2_PLAYTIME_MINUTES:save.PlayedMinutes=60;raw=save.Data.ToArray();break;
            case Gen2ReadCheck.G2_PLAYTIME_SECONDS:save.PlayedSeconds=60;raw=save.Data.ToArray();break;
            case Gen2ReadCheck.G2_OCCUPIED_SPECIES:raw[0x288B]=252;raw[0x2892]=252;break;
            case Gen2ReadCheck.G2_LIST_COUNT:raw[0x4000]=21;break;
            case Gen2ReadCheck.G2_LIST_TERMINATOR:raw[0x4002]=0;break;
            case Gen2ReadCheck.G2_LIST_OCCUPANCY:raw[0x4000]=2;raw[0x4002]=0;raw[0x4003]=255;break;
            case Gen2ReadCheck.G2_SLOT_IDENTITY:raw[0x4001]=26;break;
            default:throw new ArgumentOutOfRangeException(nameof(check));
        }
        return Seal(raw);
    }
    public static IEnumerable<object[]> Checks()=>Enum.GetValues<Gen2ReadCheck>()
        .Where(c=>c!=Gen2ReadCheck.G2_OCCUPIED_VALIDITY).Select(c=>new object[]{c});
    static byte[] Frame(byte role,byte[] code,byte[] nonce,byte[] data,byte[]? binding=null)
    {
        var frame=new byte[data.Length+28];nonce.CopyTo(frame,0);
        using var cipher=new ChaCha20Poly1305(SHA256.HashData([role,..code]));
        cipher.Encrypt(nonce,data,frame.AsSpan(12,data.Length),frame.AsSpan(^16),binding??[]);return frame;
    }
    [Theory]
    [MemberData(nameof(Checks))]
    public async Task NativeSilverUploadReportsExactFailureWithoutLeakingOrChangingBytes(Gen2ReadCheck check)
    {
        var raw=Broken(check);var snapshot=(byte[])raw.Clone();
        var engine=new PkhexEngine();var adapter=new GameBoy(engine,Registry.Default);
        var error=Assert.Throws<InvalidDataException>(()=>adapter.Read(raw));
        Assert.Equal(check,error.Data[Gen2ReadFailure.Key]);Assert.Equal(snapshot,raw);
        Assert.Equal(Gen2ReadFailure.Message,error.Message);
        await using var server=await Server.Start(IPAddress.Loopback,0,native:true);
        using var client=new HttpClient(new HttpClientHandler{UseProxy=false}){BaseAddress=new Uri($"http://127.0.0.1:{server.Port}/")};
        var code=Convert.FromHexString(server.PairCode);var binding=new byte[12];binding[0]=1;
        Assert.Equal(HttpStatusCode.OK,(await client.PostAsync("link/pair",new ByteArrayContent(Frame(1,code,binding,[])))).StatusCode);
        var nonce=new byte[12];nonce[0]=2;
        var payload=Encoding.ASCII.GetBytes("0004000000172700").Concat(new byte[]{0}).Concat(raw).ToArray();
        Assert.Equal(HttpStatusCode.BadRequest,(await client.PostAsync("link/save",new ByteArrayContent(Frame(3,code,nonce,payload,binding)))).StatusCode);
        Assert.Null(server.Pending);Assert.Contains($"code={check}",server.DiagnosticLog);
        Assert.DoesNotContain(PrivateName,server.DiagnosticLog);Assert.DoesNotContain("BUD",server.DiagnosticLog);
        Assert.DoesNotContain("species=",server.DiagnosticLog);Assert.DoesNotContain(Convert.ToHexString(raw),server.DiagnosticLog);
        Assert.Equal(snapshot,raw);Assert.Equal(32784,raw.Length);
    }
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void ValidMaximumClockAndLastBoxRemainAcceptedWithoutMutation(bool crystal)
    {
        var save=Parsed(TransferTests.Second(crystal,trainer:PrivateName));
        save.CurrentBox=13;save.PlayedMinutes=59;save.PlayedSeconds=59;
        var raw=save.Write().Span[..32768].ToArray();raw=[..raw,..Enumerable.Range(0,16).Select(i=>(byte)(0xD0+i))];
        var snapshot=(byte[])raw.Clone();var report=new GameBoy(new PkhexEngine(),Registry.Default).Read(raw);
        Assert.Equal(14,report.ActiveBox);Assert.Equal(PrivateName,report.Trainer);Assert.Equal(snapshot,raw);
    }
    public static IEnumerable<object[]> Codes()=>Enum.GetValues<Gen2ReadCheck>().Select(c=>new object[]{c});
    static string Explain(Exception error)=>(string)typeof(Server).GetMethod("Reason",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)!.Invoke(null,[error])!;
    [Theory]
    [MemberData(nameof(Codes))]
    public void FixedDiagnosticCodesNeverExposeAttachedPrivateData(Gen2ReadCheck check)
    {
        var error=Gen2ReadFailure.Create(check);error.Data["Trainer"]=PrivateName;error.Data["Pokemon"]="BUD";error.Data["Bytes"]=new byte[]{0xDE,0xAD};
        var result=Explain(error);Assert.Contains($"code={check}",result);Assert.Contains(Gen2ReadFailure.Explain(check),result);
        Assert.DoesNotContain(PrivateName,result);Assert.DoesNotContain("BUD",result);Assert.DoesNotContain("DEAD",result);
    }
    [Fact]
    public void UntrustedReasonStringsAndUnknownCodesAreNotEchoed()
    {
        foreach(object check in new object[]{PrivateName+"\nG2_CHECKSUM",(Gen2ReadCheck)999}){
            var error=new InvalidDataException(Gen2ReadFailure.Message);error.Data[Gen2ReadFailure.Key]=check;
            var result=Explain(error);Assert.DoesNotContain("code=",result);Assert.DoesNotContain(PrivateName,result);
        }
    }
    [Fact]
    public void UnoccupiedPcPayloadIsNotMistakenForAnOccupiedPokemonOrRewritten()
    {
        var raw=TransferTests.Second();raw[0x4000]=0;raw[0x4001]=255;raw=Seal(raw);
        var snapshot=(byte[])raw.Clone();var report=new GameBoy(new PkhexEngine(),Registry.Default).Read(raw);
        Assert.DoesNotContain(report.Pokemon,m=>m.Box==1);Assert.Equal(snapshot,raw);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public void ValidPrimaryButInvalidSecondaryChecksumIsRejectedWithoutChangingEitherCopy(bool virtualConsole)
    {
        // Synthetic reproduction of the supplied file's checksum state only.
        // Never include its trainer, Pokemon, footer or binary payload in fixtures.
        var raw=TransferTests.Second();
        raw[0x7E6D]^=1;
        if(virtualConsole)raw=[..raw,..Enumerable.Range(0,16).Select(i=>(byte)(0xE0+i))];
        var snapshot=(byte[])raw.Clone();var parsed=Parsed((byte[])raw.Clone());
        Assert.Equal("Checksum 1 Valid, Checksum 2 Invalid.",parsed.ChecksumInfo);
        Assert.False(parsed.ChecksumsValid);
        ushort primary=unchecked((ushort)raw.AsSpan(0x2009,0x2D69-0x2009).ToArray().Sum(b=>(int)b));
        Assert.Equal(primary,System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(0x2D69)));
        Assert.NotEqual(primary,System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(raw.AsSpan(0x7E6D)));
        foreach(var read in new Action[]{()=>new PkhexEngine().Analyze(raw),()=>new GameBoy(new PkhexEngine(),Registry.Default).Read(raw)}){
            var error=Assert.Throws<InvalidDataException>(read);Assert.Equal(Gen2ReadCheck.G2_CHECKSUM,error.Data[Gen2ReadFailure.Key]);
            Assert.Equal(snapshot,raw);
        }
    }

}
