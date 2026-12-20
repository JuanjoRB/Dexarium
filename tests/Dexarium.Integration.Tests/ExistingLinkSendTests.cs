using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Dexarium.Application;
using Dexarium.Domain;
using Dexarium.Engine;
using Dexarium.Link;
using Dexarium.SaveAdapters;

public class ExistingLinkSendTests
{
    const string Red="0004000000171000";
    static byte[] Frame(byte role,byte[] key,byte[] nonce,byte[] data,byte[]? binding=null){
        var f=new byte[data.Length+28];nonce.CopyTo(f,0);using var c=new ChaCha20Poly1305(SHA256.HashData([role,..key]));
        c.Encrypt(nonce,data,f.AsSpan(12,data.Length),f.AsSpan(^16),binding??[]);return f;
    }
    [Theory]
    [InlineData("valid")] [InlineData("wrong title")] [InlineData("wrong format")] [InlineData("no destination")]
    public void ExistingSourceNeedsNoLinkHistoryButMustMatchExplicitDestination(string scenario){
        var folder=Directory.CreateTempSubdirectory();try{
            var engine=new PkhexEngine();var lib=new Library(Fixture.Store,new GameBoy(engine,Registry.Default),engine);
            string archive=Path.Combine(folder.FullName,"send.dexarium"),file=Path.Combine(folder.FullName,"existing.sav");var raw=Fixture.Make();File.WriteAllBytes(file,raw);lib.Open(archive,true);lib.Import(file);
            var save=Assert.Single(lib.Current!.Saves);lib.Label(save,"Red");save=Assert.Single(lib.Current.Saves);Assert.Null(save.Info.LinkHistory);Assert.Null(save.WorkingBytes);
            var previous=File.ReadAllBytes(archive);
            string target=scenario switch{"wrong title"=>"0004000000171100","wrong format"=>"0004000000172700","no destination"=>"",_=>Red};
            if(scenario=="valid"){
                var copy=lib.PrepareLinkSend(save.Info.Id,target);Assert.False(copy.OriginalKnown);Assert.Empty(copy.BaselineHash);Assert.Equal(raw,copy.CopyBytes());Assert.NotEmpty(copy.Trainer);
                Assert.Throws<InvalidOperationException>(()=>lib.PrepareLinkReturn(save.Info.Id));
            }else Assert.Throws<InvalidDataException>(()=>lib.PrepareLinkSend(save.Info.Id,target));
            Assert.Equal(previous,File.ReadAllBytes(archive));Assert.Equal(raw,File.ReadAllBytes(file));Assert.Equal(raw,save.Bytes);
        }finally{folder.Delete(true);}
    }
    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task ExtendedReceiveBindsUnknownConsoleBaselineAndAuthenticatedMetadata(bool knownOriginal){
        await using var server=await Server.Start(IPAddress.Loopback,0,native:true);
        using var client=new HttpClient(new HttpClientHandler{UseProxy=false}){BaseAddress=new Uri($"http://127.0.0.1:{server.Port}/")};
        byte[] raw=Fixture.Make(),baseline=SHA256.HashData(knownOriginal?raw:new byte[32768]);
        var copy=knownOriginal?new LinkReturnCopy(Red,Convert.ToHexStringLower(baseline),raw):LinkReturnCopy.Existing(Red,raw);
        server.QueueReturn(copy);var key=Convert.FromHexString(server.PairCode);var binding=new byte[12];binding[0]=1;
        Assert.True((await client.PostAsync("link/pair",new ByteArrayContent(Frame(1,key,binding,[])))).IsSuccessStatusCode);
        byte[] request=new byte[54];Encoding.ASCII.GetBytes(Red).CopyTo(request,0);request[17]=9;BinaryPrimitives.WriteInt32LittleEndian(request.AsSpan(18),32768);baseline.CopyTo(request,22);
        var nonce=new byte[12];nonce[0]=2;var wire=Frame(5,key,nonce,request,binding);
        if(!knownOriginal)Assert.Equal(HttpStatusCode.Conflict,(await client.PostAsync("link/return",new ByteArrayContent(wire))).StatusCode);
        var response=await (await client.PostAsync("link/receive",new ByteArrayContent(wire))).EnsureSuccessStatusCode().Content.ReadAsByteArrayAsync();
        byte[] plain=new byte[response.Length-28];using(var c=new ChaCha20Poly1305(SHA256.HashData([6,..key])))c.Decrypt(response.AsSpan(0,12),response.AsSpan(12,plain.Length),response.AsSpan(^16),plain,binding);
        Assert.Equal(raw.Length+224,plain.Length);Assert.Equal(raw,plain[224..]);Assert.Equal(baseline,plain[42..74]);
        Assert.Equal(knownOriginal?1:0,plain[114]);Assert.Equal(1,plain[180]);Assert.True(plain[115]>0 && plain[115]<=64);
        var timestamp=DateTimeOffset.FromUnixTimeSeconds(BinaryPrimitives.ReadInt64LittleEndian(plain.AsSpan(106)));Assert.InRange(timestamp,DateTimeOffset.UtcNow.AddMinutes(-1),DateTimeOffset.UtcNow.AddMinutes(1));
        Assert.Equal(response,await (await client.PostAsync("link/receive",new ByteArrayContent(wire))).Content.ReadAsByteArrayAsync());
        var proof=plain[4..20].Concat(plain[74..106]).Concat(baseline).ToArray();nonce[0]=3;
        Assert.True((await client.PostAsync("link/staged",new ByteArrayContent(Frame(7,key,nonce,proof,binding)))).IsSuccessStatusCode);Assert.True(server.ReturnStaged);
        Assert.Equal(raw,copy.CopyBytes());Assert.False(LinkReturnLayouts.LiveRestoreEnabled);
    }
}
