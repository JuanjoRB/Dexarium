using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using QRCoder;

namespace Dexarium.App;

internal sealed class PairingQr(string payload) : Control
{
    readonly QRCodeData code=QRCodeGenerator.GenerateQrCode(payload,QRCodeGenerator.ECCLevel.M);
    public override void Render(DrawingContext context)
    {
        var rows=code.ModuleMatrix;
        double cell=Math.Floor(Math.Min(Bounds.Width,Bounds.Height)/rows.Count);
        context.FillRectangle(Brushes.White,new Rect(Bounds.Size));
        double offset=(Bounds.Width-rows.Count*cell)/2;
        double top=(Bounds.Height-rows.Count*cell)/2;
        for(int y=0;y<rows.Count;y++)
            for(int x=0;x<rows.Count;x++)
                if(rows[y][x])context.FillRectangle(Brushes.Black,new Rect(offset+x*cell,top+y*cell,cell,cell));
    }
}
