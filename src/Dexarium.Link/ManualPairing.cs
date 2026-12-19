using System.Globalization;
using System.Net;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace Dexarium.Link;

public sealed partial class Server
{
    TimeProvider codeClock=TimeProvider.System;
    long codeStart;
    readonly string[] codes=MakeCodes();
    static string[] MakeCodes()
    {
        var codes=new List<string>();
        while(codes.Count<5)
        {
            string next=RandomNumberGenerator.GetInt32(1000000).ToString("D6",CultureInfo.InvariantCulture);
            if(!codes.Contains(next))codes.Add(next);
        }
        return codes.ToArray();
    }
    int Minute=>(int)codeClock.GetElapsedTime(codeStart).TotalMinutes;
    public string ManualCode=>Minute is int m && m<codes.Length?codes[m]:"";
    public bool Paired=>challenge!=null;
    (IPAddress Peer,int Minute,byte[] Key)? manualOffer;
    byte[]? acceptedKey;
    int offers;

    // RFC 5054 Appendix A, 2048-bit group. All group elements use fixed-width
    // big-endian encoding. DX manual pairing uses SHA-256 throughout SRP-6a.
    static readonly byte[] modulus=Convert.FromHexString("AC6BDB41324A9A9BF166DE5E1389582FAF72B6651987EE07FC3192943DB56050A37329CBB4A099ED8193E0757767A13DD52312AB4B03310DCD7F48A9DA04FD50E8083969EDB767B0CF6095179A163AB3661A05FBD5FAAAE82918A9962F0B93B855F97993EC975EEAA80D740ADBF4FF747359D041D5C33EA71D281E446B14773BCA97B43A23FB801676BD207A436C6481F1D2B9078717461A5B9D32E688F87748544523B524B0D57D5EA77A2775D2ECFA032CFBDBF52FB3786160279004E57AE6AF874E7303CE53299CCC041C7BC308D82A5698F3A8D0C38271AE35F8E9DBFBB694B5C803D89F7AE435DE236D525F54759B65E372FCD68EF20FA7111F9E4AFF73");
    static BigInteger Integer(byte[] data)=>new(data,true,true);
    static byte[] Pad(BigInteger value)
    {
        byte[] result=new byte[256], bytes=value.ToByteArray(true,true);
        bytes.CopyTo(result,256-bytes.Length);
        return result;
    }
    static BigInteger HashNumber(byte[] bytes)=>Integer(SHA256.HashData(bytes));
    byte[] BeginManual(IPAddress peer,byte[] clientPublic)
    {
        int minute=Minute;
        if(minute>=codes.Length)throw new InvalidDataException();
        var n=Integer(modulus);
        var a=Integer(clientPublic);
        if(a<=0 || a>=n)throw new InvalidDataException();
        var salt=RandomNumberGenerator.GetBytes(16);
        var password=SHA256.HashData(Encoding.ASCII.GetBytes("Dexarium:"+codes[minute]));
        var verifier=BigInteger.ModPow(2,HashNumber([..salt,..password]),n);
        var b=Integer(RandomNumberGenerator.GetBytes(32))+1;
        var multiplier=HashNumber([..modulus,..Pad(2)]);
        byte[] serverPublic=Pad((multiplier*verifier+BigInteger.ModPow(2,b,n))%n);
        var u=HashNumber([..clientPublic,..serverPublic]);
        var shared=BigInteger.ModPow(a*BigInteger.ModPow(verifier,u,n)%n,b,n);
        manualOffer=(peer,minute,SHA256.HashData(Pad(shared))[..16]);
        return [..salt,..serverPublic];
    }
}
