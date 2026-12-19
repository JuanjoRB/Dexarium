using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using Dexarium.Application;
using Dexarium.Domain;
using Dexarium.Engine;
using Dexarium.Link;
using Dexarium.SaveAdapters;

public class LinkTests
{
    [Theory]
    [InlineData("0000000049504B45","HeartGold")]
    [InlineData("0000000049504B4A","HeartGold")]
    [InlineData("0000000049504745","SoulSilver")]
    [InlineData("000000004950474A","SoulSilver")]
    [InlineData("0000000049504b46","HeartGold")]
    [InlineData("000000004950474B","SoulSilver")]
    [InlineData("000000004950474F","SoulSilver")]
    [InlineData("0004000000000001",null)]
    [InlineData("0000000049504758",null)]
    public async Task CartridgeIdentitySurvivesImportAndReopening(string titleId,string? game)
    {
        var raw=GenerationFourTests.Make(game??"HeartGold");
        await using var server=await Server.Start(IPAddress.Loopback,0);
        using var client=Client(server);
        Assert.Equal(200,await Send(client,server,raw,titleId:titleId));
        var offer=Assert.IsType<Offer>(server.Pending);
        Assert.Equal(game,LinkTitles.Game(offer.Receipt,offer.Report.Format));
        var folder=Directory.CreateTempSubdirectory();
        try{
            var path=Path.Combine(folder.FullName,"identity.dexarium");
            var engine=new PkhexEngine();
            var lib=new Library(Fixture.Store,new GameBoy(engine,Registry.Default),engine);
            lib.Open(path,true);
            Assert.Null(lib.ImportReceived(offer.Filename,offer.Save,offer.Receipt));
            lib.Open(path,false);
            var saved=Assert.Single(lib.Current!.Saves);
            Assert.Equal(game,saved.Info.Game);
            Assert.Equal(raw,saved.Bytes);
            Assert.Equal(titleId,Assert.Single(saved.Info.LinkHistory!).TitleId);
        }finally{folder.Delete(true);}
    }

    [Theory]
    [InlineData("0000000049504B45")]
    [InlineData("0000000049504745")]
    public async Task CartridgeIdentityMismatchIsRejectedBeforeImport(string titleId)
    {
        var raw=GenerationFourTests.Make("Platinum");
        var before=raw.ToArray();
        await using var server=await Server.Start(IPAddress.Loopback,0);
        using var client=Client(server);
        Assert.Equal(400,await Send(client,server,raw,titleId:titleId));
        Assert.Null(server.Pending);
        Assert.Contains("The cartridge title and HGSS save layout disagree.",server.DiagnosticLog);
        Assert.Equal(before,raw);
        var receipt=new LinkReceipt(titleId,"","","","",DateTimeOffset.UtcNow,Digest.Hash(raw),Digest.Hash(raw),false);
        var folder=Directory.CreateTempSubdirectory();
        try{
            var path=Path.Combine(folder.FullName,"mismatch.dexarium");
            var engine=new PkhexEngine();
            var lib=new Library(Fixture.Store,new GameBoy(engine,Registry.Default),engine);
            lib.Open(path,true);
            var archive=File.ReadAllBytes(path);
            Assert.Throws<InvalidDataException>(()=>lib.ImportReceived("main",raw,receipt));
            Assert.Empty(lib.Current!.Saves);
            Assert.Equal(archive,File.ReadAllBytes(path));
        }finally{folder.Delete(true);}
    }

    [Theory]
    [InlineData("valid")]
    [InlineData("party count")]
    [InlineData("current box")]
    [InlineData("play-time fields")]
    [InlineData("missing trainer name")]
    [InlineData("general")]
    [InlineData("storage")]
    public async Task SoulSilverValidationReportsSpecificCheck(string check)
    {
        var save=new PKHeX.Core.SAV4HGSS(GenerationFourTests.Make("SoulSilver"));
        switch(check){
            case "party count":save.General[save.GetPartyOffset(0)-4]=0;break;
            case "current box":save.CurrentBox=18;break;
            case "play-time fields":save.PlayedMinutes=60;break;
            case "missing trainer name":save.OT="";break;
        }
        var bytes=save.Write().ToArray();
        // Damage both copies without altering their layout markers or counters.
        if(check is "general" or "storage"){
            int offset=check=="general"?0x100:0xf800;
            bytes[offset]^=1;bytes[offset+0x40000]^=1;
        }
        var original=bytes.ToArray();
        await using var server=await Server.Start(IPAddress.Loopback,0);
        using var client=Client(server);
        Assert.Equal(check=="valid"?200:400,await Send(client,server,bytes));
        if(check=="valid")Assert.Equal(original,server.Pending!.Save);
        else{
            Assert.Null(server.Pending);
            Assert.Equal(ReceptionState.Failed,server.State);
            if(check is "general" or "storage"){
                Assert.Contains($"Generation IV {check} block rejected",server.DiagnosticLog);
                Assert.Contains("checksumValid=False",server.DiagnosticLog);
            }else Assert.Contains("check="+check,server.DiagnosticLog);
            Assert.DoesNotContain("TRAINER",server.DiagnosticLog);
        }
        Assert.Equal(original,bytes);
    }

    [Theory]
    [InlineData("valid")]
    [InlineData("zero")]
    [InlineData("erased")]
    [InlineData("headers")]
    public async Task PlatinumLayoutDiagnosticsPreserveIncomingBytes(string kind)
    {
        var bytes=GenerationFourTests.Make("Platinum");
        if(kind=="zero")Array.Clear(bytes);
        if(kind=="erased")Array.Fill(bytes,(byte)255);
        if(kind=="headers")
            foreach(int end in new[]{0xcf2c,0x1f110,0x4cf2c,0x5f110})
                bytes.AsSpan(end-8,4).Clear();
        var original=bytes.ToArray();
        await using var server=await Server.Start(IPAddress.Loopback,0);
        using var client=Client(server);
        Assert.Equal(kind=="valid"?200:400,await Send(client,server,bytes));
        if(kind=="valid")Assert.Equal(original,server.Pending!.Save);
        else{
            Assert.Null(server.Pending);
            Assert.Equal(ReceptionState.Failed,server.State);
            Assert.Contains("Unsupported Nintendo DS save structure",server.DiagnosticLog);
            Assert.Contains("bytes=524288",server.DiagnosticLog);
            Assert.Contains("Platinum general A [size=",server.DiagnosticLog);
            Assert.Contains("allZero="+(kind=="zero"),server.DiagnosticLog);
            Assert.Contains("allFF="+(kind=="erased"),server.DiagnosticLog);
            Assert.DoesNotContain("TRAINER",server.DiagnosticLog);
        }
        Assert.Equal(original,bytes);
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(true,false)]
    [InlineData(false,true)]
    [InlineData(true,true)]
    public async Task Empty3dsSlotImportAndCorruptionDiagnostics(bool corrupt,bool seventh)
    {
        PKHeX.Core.SaveFile save=seventh?new PKHeX.Core.SAV7USUM(GenerationSevenTests.Make(PKHeX.Core.GameVersion.UM)):
            new PKHeX.Core.SAV6XY(GenerationSixTests.Make(PKHeX.Core.GameVersion.Y));
        PKHeX.Core.PKM record=seventh?new PKHeX.Core.PK7():new PKHeX.Core.PK6();
        record.EncryptionConstant=1234567;
        record.PID=4321;
        record.RefreshChecksum();
        var bytes=new byte[232];
        record.WriteDecryptedDataStored(bytes);
        PKHeX.Core.PokeCrypto.Encrypt67(bytes);
        if(corrupt)bytes[20]^=1;
        bytes.CopyTo(save.Data.Slice(save.GetBoxSlotOffset(2,22),232));
        var original=save.Write().ToArray();
        await using var server=await Server.Start(IPAddress.Loopback,0);
        using var client=Client(server);
        Assert.Equal(corrupt?400:200,await Send(client,server,original));
        if(corrupt){
            Assert.Contains("Box 3, slot 23",server.DiagnosticLog);
            Assert.Contains("checksumValid=False",server.DiagnosticLog);
            Assert.Null(server.Pending);
        }else{
            Assert.Equal(original,server.Pending!.Save);
            Assert.Equal(3,server.Pending.Report.Pokemon.Length);
        }
        Assert.Equal(original,save.Write().ToArray());
    }

    [Theory]
    [InlineData("block checksums")]
    [InlineData("party count")]
    [InlineData("current box")]
    [InlineData("play-time fields")]
    [InlineData("missing trainer name")]
    public async Task OmegaRubyParseFailureReportsSpecificCheck(string check)
    {
        var bytes=GenerationSixTests.Make(PKHeX.Core.GameVersion.OR);
        var save=new PKHeX.Core.SAV6AO(bytes);
        switch(check){
            case "party count":save.Data[save.GetPartyOffset(0)+6*260]=0;break;
            case "current box":save.CurrentBox=31;break;
            case "play-time fields":save.PlayedMinutes=60;break;
            case "missing trainer name":save.OT="";break;
        }
        bytes=save.Write().ToArray();
        if(check=="block checksums")bytes[0x14212]^=1;
        var original=bytes.ToArray();
        await using var server=await Server.Start(IPAddress.Loopback,0);
        using var client=Client(server);
        Assert.Equal(400,await Send(client,server,bytes));
        Assert.Contains("check="+check,server.DiagnosticLog);
        Assert.Contains("bytes=483328",server.DiagnosticLog);
        Assert.Equal(Dexarium.Link.ReceptionState.Failed,server.State);
        Assert.Null(server.Pending);
        Assert.Equal(original,bytes);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task White2EmptySlotAndCorruptionDiagnostics(bool corrupt)
    {
        var save=new PKHeX.Core.SAV5B2W2(GenerationFiveTests.Make("White 2"));
        var empty=new PKHeX.Core.PK5{PID=1234567};empty.RefreshChecksum();
        var bytes=new byte[136];empty.WriteDecryptedDataStored(bytes);PKHeX.Core.PokeCrypto.Encrypt45(bytes);
        if(corrupt)bytes[20]^=1;
        bytes.CopyTo(save.Data.Slice(save.GetBoxSlotOffset(2,22),136));
        var original=save.Write().ToArray();
        await using var server=await Server.Start(IPAddress.Loopback,0);
        using var client=Client(server);
        Assert.Equal(corrupt?400:200,await Send(client,server,original));
        if(corrupt){
            Assert.Contains("Box 3, slot 23",server.DiagnosticLog);
            Assert.Contains("checksumValid=False",server.DiagnosticLog);
            Assert.Null(server.Pending);
        }else{
            Assert.Equal(original,server.Pending!.Save);
            Assert.Equal(2,server.Pending.Report.Pokemon.Length);
        }
    }

    static HttpClient Client(Server server)=>new(new HttpClientHandler{UseProxy=false}){
        BaseAddress=new Uri($"http://127.0.0.1:{server.Port}/transfer/"),Timeout=TimeSpan.FromSeconds(5)};

    static async Task<int> Send(HttpClient client,Server server,byte[] data,bool zip=false,string? pin=null,
        string type="save",string filename="main",long? length=null,bool broken=false,string titleId="0004000000000001")
    {
        var meta=JsonSerializer.Serialize(new {titleId,titleName="Pokémon",dataType=type,
            backupName="Link test",isZip=zip,fileBytesTotal=length??data.Length,fileName=filename,timestamp="2026-01-01"});
        const string boundary="----checkpoint-boundary-100";
        var head=$"--{boundary}\r\nContent-Disposition: form-data; name=\"meta\"\r\nContent-Type: application/json\r\n\r\n{meta}\r\n"+
            $"--{boundary}\r\nContent-Disposition: form-data; name=\"file\"; filename=\"{filename}\"\r\nContent-Type: application/octet-stream\r\n\r\n";
        byte[] tail=broken?[]:Encoding.ASCII.GetBytes($"\r\n--{boundary}--\r\n");
        using var req=new HttpRequestMessage(HttpMethod.Post,"upload"){
            Content=new ByteArrayContent([..Encoding.UTF8.GetBytes(head),..data,..tail])};
        if(data.Length>Server.Maximum)req.Headers.ExpectContinue=true;
        req.Headers.Add("X-Cp-Token",pin??server.Pin);
        req.Content.Headers.TryAddWithoutValidation("Content-Type","multipart/form-data; boundary="+boundary);
        using var response=await client.SendAsync(req);
        if(response.IsSuccessStatusCode)
            Assert.True(JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("ok").GetBoolean());
        return (int)response.StatusCode;
    }

    static byte[] Zip(byte[] raw,params string[] paths)
    {
        using var output=new MemoryStream();
        using(var z=new ZipArchive(output,ZipArchiveMode.Create,true))
        foreach(var name in paths)
        {
            var entry=z.CreateEntry(name,raw.Length>Server.Maximum?CompressionLevel.Fastest:CompressionLevel.NoCompression);
            using var stream=entry.Open();
            stream.Write(raw);
        }
        return output.ToArray();
    }

    [Fact]
    public async Task ProtocolAndApproval()
    {
        await using var server=await Server.Start(IPAddress.Loopback,0);
        using var client=Client(server);
        var info=JsonDocument.Parse(await client.GetStringAsync("info")).RootElement;
        Assert.Equal(Server.Maximum,info.GetProperty("maxUploadBytes").GetInt32());
        Assert.False(info.TryGetProperty("pin",out _));
        Assert.Matches("^[0-9]{4}$",server.Pin);
        var raw=GenerationSevenTests.Make(PKHeX.Core.GameVersion.SN);
        var zip=Zip(raw,"保存/main","保存/notes.txt");
        Assert.Equal(403,await Send(client,server,raw,pin:"xxxx"));
        Assert.Null(server.Pending);
        Assert.Equal(200,await Send(client,server,zip,true,filename:"backup.zip"));
        var offer=Assert.IsType<Offer>(server.Pending);
        Assert.Equal(raw,offer.Save);
        Assert.Equal(zip,offer.Payload);
        Assert.Equal(1,offer.ExtraFiles);
        Assert.Equal(200,await Send(client,server,zip,true,filename:"backup.zip"));
        Assert.Same(offer,server.Pending);
        Assert.Equal(409,await Send(client,server,Fixture.Make()));
        Assert.Equal(HttpStatusCode.NotFound,(await client.GetAsync("restore")).StatusCode);
        var folder=Directory.CreateTempSubdirectory();
        try
        {
            var path=Path.Combine(folder.FullName,"collection.dexarium");
            var engine=new PkhexEngine();
            var lib=new Library(Fixture.Store,new GameBoy(engine,Registry.Default),engine);
            lib.Open(path,true);
            var original=File.ReadAllBytes(path);
            Assert.Throws<InvalidDataException>(()=>lib.ImportReceived("main",Fixture.Make(),offer.Receipt));
            Assert.Equal(original,File.ReadAllBytes(path));
            Assert.Null(lib.ImportReceived("main",offer.Save,offer.Receipt));
            lib.Open(path,false);
            var saved=Assert.Single(lib.Current!.Saves);
            Assert.Equal(raw,saved.Bytes);
            Assert.Equal(offer.Receipt,Assert.Single(saved.Info.LinkHistory!));
            Assert.NotNull(lib.ImportReceived("main",offer.Save,offer.Receipt));
            lib.CancelImport();
            Assert.Single(lib.Current!.Saves);
            var alias=lib.ImportReceived("copy.sav",offer.Save,offer.Receipt);
            lib.Associate(alias!);
            Assert.True(Assert.Single(lib.Current!.Saves).Info.HasFilename("copy.sav"));
            Assert.Equal(2,lib.Current.Saves[0].Info.LinkHistory!.Length);
            lib.ImportReceived("main",offer.Save,offer.Receipt);
            lib.Overwrite(saved.Info.Id);
            Assert.Equal(raw,Assert.Single(lib.Current!.Retained).Bytes);
            Assert.Single(lib.Current!.Saves);
        }
        finally {folder.Delete(true);}
    }

    [Fact]
    public async Task InvalidUploadsLeaveSessionUsable()
    {
        await using var server=await Server.Start(IPAddress.Loopback,0);
        using var client=Client(server);
        var raw=Fixture.Make();
        Assert.Equal(400,await Send(client,server,raw,broken:true));
        Assert.Equal(400,await Send(client,server,raw,length:10));
        Assert.Equal(400,await Send(client,server,raw,type:"extdata"));
        Assert.Equal(400,await Send(client,server,new byte[32768]));
        Assert.Equal(400,await Send(client,server,raw,filename:"../main"));
        Assert.Equal(413,await Send(client,server,new byte[Server.Maximum+20000]));
        foreach(var paths in new string[][]{["../main"],["/main"],["a\\main"],["main","MAIN"],["one/main","two/main"],["photo.png"]})
            Assert.Equal(400,await Send(client,server,Zip(raw,paths),true));
        var corrupt=Zip(raw,"main");
        corrupt[60]^=1;
        Assert.Equal(400,await Send(client,server,corrupt,true));
        Assert.Equal(400,await Send(client,server,Zip(new byte[Server.Maximum+1],"main"),true));
        Assert.Null(server.Pending);
        Assert.Equal(200,await Send(client,server,raw));
        Assert.Equal(raw,server.Pending!.Save);
    }

    [Fact]
    public async Task PrivateOnlyAndExpiration()
    {
        foreach(var ip in new[]{IPAddress.Any,IPAddress.IPv6Any,IPAddress.Parse("8.8.8.8")})
            await Assert.ThrowsAsync<ArgumentException>(()=>Server.Start(ip));
        await using var server=await Server.Start(IPAddress.Loopback,0,lifetime:TimeSpan.FromMilliseconds(300));
        using var client=Client(server);
        await Task.Delay(550);
        Assert.False(server.Active);
        await Assert.ThrowsAsync<HttpRequestException>(()=>client.GetAsync("info"));
    }

    [Fact]
    public async Task InterruptedUploadAndConcurrentRetry()
    {
        await using var server=await Server.Start(IPAddress.Loopback,0);
        using var client=Client(server);
        using(var partial=new System.Net.Sockets.TcpClient())
        {
            await partial.ConnectAsync(IPAddress.Loopback,server.Port);
            var header=$"POST /transfer/upload HTTP/1.1\r\nHost: localhost\r\nContent-Length: 50000\r\nX-CP-Token: {server.Pin}\r\nContent-Type: multipart/form-data; boundary=unfinished\r\n\r\n--unfinished\r\n";
            await partial.GetStream().WriteAsync(Encoding.ASCII.GetBytes(header));
            for(int i=0;i<100 && !server.Status.StartsWith("Receiving");i++)await Task.Delay(10);
            Assert.Equal(409,await Send(client,server,Fixture.Make()));
        }
        for(int i=0;i<100 && server.Status.StartsWith("Receiving");i++)await Task.Delay(10);
        Assert.Null(server.Pending);
        Assert.Equal(200,await Send(client,server,Fixture.Make()));
        var first=server.Pending;
        Assert.Equal(200,await Send(client,server,Fixture.Make()));
        Assert.Same(first,server.Pending);
    }

    [Fact]
    public async Task PinLockout()
    {
        await using var server=await Server.Start(IPAddress.Loopback,0);
        using var client=Client(server);
        for(int i=0;i<5;i++)Assert.Equal(403,await Send(client,server,Fixture.Make(),pin:"nope"));
        Assert.False(server.Active);
        Assert.Null(server.Pending);
    }
}
