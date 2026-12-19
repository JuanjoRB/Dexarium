using System.Net;
using System.Net.Sockets;
using System.Text;
using Dexarium.Link;

public class DiscoveryTests
{
    public sealed class LanFactAttribute:FactAttribute
    {
        public LanFactAttribute()
        {
            if(Server.Addresses().Length==0)Skip="Requires an active private LAN interface";
        }
    }
    [LanFact]
    public async Task ProbeReceivesSelectedLanAddressAndPort()
    {
        var address=Assert.Single(Server.Addresses().Take(1));
        await using var receiver=await Server.Start(address,18016,native:true);
        using var probe=new UdpClient(new IPEndPoint(address,0));
        await probe.SendAsync("DX3/1 DISCOVER"u8.ToArray(),new IPEndPoint(address,35817));
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(3));
        var reply=await probe.ReceiveAsync(timeout.Token);
        Assert.Equal(address,reply.RemoteEndPoint.Address);
        Assert.Equal("DX3/1 18016",Encoding.ASCII.GetString(reply.Buffer));
    }
}
