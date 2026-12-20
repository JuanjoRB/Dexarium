using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Dexarium.Application;
using Dexarium.Domain;
using Dexarium.Engine;
using Dexarium.Link;
using Dexarium.SaveAdapters;
using PKHeX.Core;

public class LinkReturnTests
{
    static readonly string Title="0004000000055D00";
    static byte[] Encrypt(byte role,Server server,byte[] nonce,byte[] data,byte[]? binding=null)
    {
        byte[] frame=new byte[data.Length+28];nonce.CopyTo(frame,0);
        using var cipher=new ChaCha20Poly1305(SHA256.HashData([role,..Convert.FromHexString(server.PairCode)]));
        cipher.Encrypt(nonce,data,frame.AsSpan(12,data.Length),frame.AsSpan(^16),binding??[]);return frame;
    }
    static byte[] Decrypt(byte role,Server server,byte[] frame,byte[] binding)
    {
        var data=new byte[frame.Length-28];using var cipher=new ChaCha20Poly1305(SHA256.HashData([role,..Convert.FromHexString(server.PairCode)]));
        cipher.Decrypt(frame.AsSpan(0,12),frame.AsSpan(12,data.Length),frame.AsSpan(^16),data,binding);return data;
    }
    static HttpClient Client(Server server)=>new(new HttpClientHandler{UseProxy=false}){BaseAddress=new Uri($"http://127.0.0.1:{server.Port}/")};
    static byte[] Request(LinkReturnCopy copy)
    {
        var bytes=new byte[54];Encoding.ASCII.GetBytes(copy.TitleId).CopyTo(bytes,0);bytes[17]=copy.Layout.Code;
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(18),copy.Layout.Size);Convert.FromHexString(copy.BaselineHash).CopyTo(bytes,22);return bytes;
    }
    static byte[] Nonce(byte value){var n=new byte[12];n[0]=value;return n;}
    static async Task Pair(Server s,HttpClient client,byte[] binding)=>Assert.Equal(HttpStatusCode.OK,
        (await client.PostAsync("link/pair",new ByteArrayContent(Encrypt(1,s,binding,[])))).StatusCode);

    [Theory]
    [InlineData("wrong title",0)] [InlineData("wrong media",16)] [InlineData("wrong format",17)]
    [InlineData("wrong size",18)] [InlineData("changed since import",22)]
    public async Task MismatchedReturnCannotLeaveDesktop(string scenario,int field)
    {
        await using var server=await Server.Start(IPAddress.Loopback,0,native:true);using var client=Client(server);var binding=Nonce(1);await Pair(server,client,binding);
        var raw=GenerationSixTests.Make(GameVersion.X);var copy=new LinkReturnCopy(Title,Digest.Hash(raw),raw);server.QueueReturn(copy);
        var request=Request(copy);request[field]^=1;
        Assert.Equal(HttpStatusCode.Conflict,(await client.PostAsync("link/return",new ByteArrayContent(Encrypt(5,server,Nonce(2),request,binding)))).StatusCode);
        Assert.False(server.ReturnStaged);Assert.Null(server.Pending);Assert.Contains(scenario.StartsWith("changed")?"changed since import":"Wrong title",server.DiagnosticLog);
    }
    [Theory]
    [InlineData("no pairing")] [InlineData("bad tag")] [InlineData("short frame")] [InlineData("no queue")]
    public async Task UnauthenticatedCorruptOrTruncatedRequestsRejected(string mode)
    {
        await using var server=await Server.Start(IPAddress.Loopback,0,native:true);using var client=Client(server);var binding=Nonce(1);
        if(mode!="no pairing")await Pair(server,client,binding);
        var raw=GenerationSixTests.Make(GameVersion.X);var copy=new LinkReturnCopy(Title,Digest.Hash(raw),raw);
        if(mode!="no queue")server.QueueReturn(copy);
        var frame=Encrypt(5,server,Nonce(2),Request(copy),binding);
        if(mode=="bad tag")frame[^1]^=1;if(mode=="short frame")frame=frame[..^1];
        Assert.False((await client.PostAsync("link/return",new ByteArrayContent(frame))).IsSuccessStatusCode);Assert.False(server.ReturnStaged);
    }
    [Theory]
    [InlineData("0004000000171000","Red")] [InlineData("0004000000171100","Blue")]
    [InlineData("0004000000171200","Yellow")] [InlineData("0004000000172600","Gold")]
    [InlineData("0004000000172700","Silver")] [InlineData("0004000000172800","Crystal")]
    [InlineData("0004000000055D00","X")]
    public async Task CompleteEncryptedReturnAndIdempotentReceiptPreserveOriginal(string title,string game)
    {
        var raw=game=="X"?GenerationSixTests.Make(GameVersion.X):game is "Red" or "Blue" or "Yellow"?Fixture.Make():[..TransferTests.Second(game=="Crystal"),..new byte[16]];
        if(game=="Yellow"){raw[0x29C3]=84;Fixture.Checksum(raw);}
        var original=(byte[])raw.Clone();var working=(byte[])raw.Clone();
        // Valid distinct working fixture: remove one boxed entity using the existing adapter.
        var engine=new PkhexEngine();var adapter=new GameBoy(engine,Registry.Default);var report=adapter.Read(raw);
        var folder=Directory.CreateTempSubdirectory();
        try{
            var lib=new Library(Fixture.Store,adapter,engine);lib.Open(Path.Combine(folder.FullName,"return.dexarium"),true);
            lib.ImportReceived(game=="X"?"main":"sav.dat",raw,new(title,"Dexarium Link 3DS","Installed","127.0.0.1","",DateTimeOffset.UtcNow,Digest.Hash(raw),Digest.Hash(raw),false));
            var saved=Assert.Single(lib.Current!.Saves);var box=lib.CreateBox("Return staging");
            var capture=lib.WorkingSource(saved.Info.Id).First(c=>c.Source!.Box>0).Capture!.Value;lib.MoveFromSave([capture],box);
            var copy=lib.PrepareLinkReturn(saved.Info.Id);working=copy.CopyBytes();Assert.NotEqual(Digest.Hash(original),copy.WorkingHash);
            var snapshot=copy.CopyBytes();snapshot[0]^=1;Assert.Equal(working,copy.CopyBytes());
            await using var server=await Server.Start(IPAddress.Loopback,0,native:true);using var client=Client(server);var binding=Nonce(1);await Pair(server,client,binding);server.QueueReturn(copy);
            var request=Encrypt(5,server,Nonce(2),Request(copy),binding);var response=await client.PostAsync("link/return",new ByteArrayContent(request));
            var wire=await response.EnsureSuccessStatusCode().Content.ReadAsByteArrayAsync();var plain=Decrypt(6,server,wire,binding);
            Assert.Equal("DXR1",Encoding.ASCII.GetString(plain,0,4));Assert.Equal(working,plain[106..]);Assert.Equal(original.Length,plain.Length-106);
            Assert.Equal(Convert.FromHexString(Digest.Hash(original)),plain[42..74]);Assert.Equal(Convert.FromHexString(copy.WorkingHash),plain[74..106]);
            Assert.Equal(wire,await (await client.PostAsync("link/return",new ByteArrayContent(request))).Content.ReadAsByteArrayAsync());
            Assert.Equal(HttpStatusCode.Conflict,(await client.PostAsync("link/return",new ByteArrayContent(Encrypt(5,server,Nonce(3),Request(copy),binding)))).StatusCode);
            var receipt=plain[4..20].Concat(plain[74..106]).Concat(plain[42..74]).ToArray();
            var bad=(byte[])receipt.Clone();bad[16]^=1;
            Assert.Equal(HttpStatusCode.Conflict,(await client.PostAsync("link/staged",new ByteArrayContent(Encrypt(7,server,Nonce(4),bad,binding)))).StatusCode);
            var proof=Encrypt(7,server,Nonce(5),receipt,binding);
            foreach(var _ in Enumerable.Range(0,2)){
                var ack=await (await client.PostAsync("link/staged",new ByteArrayContent(proof))).EnsureSuccessStatusCode().Content.ReadAsByteArrayAsync();
                using var cipher=new ChaCha20Poly1305(SHA256.HashData([8,..Convert.FromHexString(server.PairCode)]));
                cipher.Decrypt(Nonce(5).AsSpan(),[],ack.AsSpan(),[],binding.AsSpan());
            }
            Assert.True(server.ReturnStaged);Assert.Null(server.Pending);Assert.False(LinkReturnLayouts.LiveRestoreEnabled);
            Assert.Equal(original,lib.Current!.Saves.Single().Bytes);Assert.Equal(report.Format,adapter.Read(working).Format);
            if(original.Length==32784)Assert.Equal(original[32768..],working[32768..]);
            Assert.Throws<InvalidOperationException>(()=>server.QueueReturn(copy));
        }finally{folder.Delete(true);}
    }
    [Fact]
    public void UnknownTitlesAndUnexpectedSizesBlocked()
    {
        Assert.Throws<InvalidDataException>(()=>new LinkReturnCopy("0004000000000000",new string('0',64),new byte[32768]));
        Assert.Throws<InvalidDataException>(()=>new LinkReturnCopy("0004000000172700",new string('0',64),new byte[32768]));
        Assert.False(LinkReturnLayouts.LiveRestoreEnabled);
    }
}
