using Dexarium.Domain;
using Dexarium.SaveAdapters;
using Dexarium.Engine;
using Dexarium.Infrastructure;
using Dexarium.Archive;

internal static class Fixture
{
    internal static RedBlue Adapter => new(new PkhexEngine(),Registry.Default);
    internal static ZipStore Store => new(new SqliteCatalog());

    // Construct list records independently from the reader. No game dump or trainer data.
    internal static byte[] Make(bool blue = false)
    {
        var data = new byte[32768];
        void Name(int off,string text)
        {
            foreach (char c in text) data[off++] = (byte)(128+c-'A');
            data[off] = 0x50;
        }
        string trainer = blue ? "BLUE" : "RED";
        Name(0x2598,trainer);
        data[0x2605] = 1;
        data[0x2606] = 2;
        data[0x2CED] = 7;
        data[0x2602] = 3;
        data[0x25A3] = 1;
        data[0x25B6] = 3;
        data[0x29C3] = 153;
        data[0x29F3] = 4;
        void List(int off,int max,int stride,byte species,string nick)
        {
            data[off] = 1;
            data[off+1] = species;
            data[off+2] = 255;
            data[off+2+max] = species;
            int names = off+2+max+max*stride;
            Name(names,trainer);
            Name(names+max*11,nick);
        }
        List(0x2F2C,6,44,153,"BUD");
        List(0x30C0,20,33,176,"TAIL");
        if (blue)
        {
            data[0x284C] = 128;
            for (int i=0;i<12;i++) data[0x4001+i/6*8192+i%6*1122]=255;
            List(0x6000,20,33,84,"SPARK");
        }
        Checksum(data);
        return data;
    }
    internal static void Checksum(byte[] data) =>
        data[0x3523] = unchecked((byte)~data[0x2598..0x3523].Sum(b => (int)b));
}
