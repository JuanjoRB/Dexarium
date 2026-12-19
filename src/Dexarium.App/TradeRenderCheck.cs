using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Dexarium.Application;

namespace Dexarium.App;

public sealed partial class Shell
{
    // Package smoke check. No archive, save access, screenshot files or trade callbacks.
    internal async Task VerifyTradeRender()
    {
        var left=new TradeLeg("Ada","Red",new(64,"Kadabra","",0,1),new(65,"Alakazam","",0,2),"");
        var right=new TradeLeg("Lin","Blue",new(93,"Haunter","",0,1),new(94,"Gengar","",0,2),"");
        Window? modal=null;
        Canvas? canvas=null;
        Button? finish=null;
        var playback=PlayTrade(left,right,false,true,(window,stage,done)=>(modal,canvas,finish)=(window,stage,done));
        await Task.Delay(600);
        if(playback.IsCompleted)await playback;
        if(modal is not {IsVisible:true} || canvas==null || finish==null)throw new InvalidOperationException("Trade modal missing.");
        modal.Close();
        if(!modal.IsVisible || finish.IsVisible)throw new InvalidOperationException("Playback skipped.");
        var images=canvas.Children.OfType<Image>().ToArray();
        // Sample the two sprite lanes above their link rails, ignoring the center effects.
        (int top,int bottom) Sample()
        {
            using var target=new RenderTargetBitmap(new PixelSize(528,224));
            target.Render(canvas);
            var pixels=new int[528*224];
            var pin=GCHandle.Alloc(pixels,GCHandleType.Pinned);
            try { target.CopyPixels(new PixelRect(0,0,528,224),pin.AddrOfPinnedObject(),pixels.Length*4,528*4); }
            finally { pin.Free(); }
            int Center(int row)
            {
                int count=0,sum=0;
                for(int y=row;y<row+94;y++)
                for(int x=0;x<528;x++)
                    if(pixels[y*528+x]!=pixels[0]){sum+=x;count++;}
                if(count<50)throw new InvalidOperationException("Empty sprite lane.");
                return sum/count;
            }
            return (Center(0),Center(112));
        }
        var start=Sample();
        await Task.Delay(2400);
        var middle=Sample();
        await Task.Delay(2600);
        var end=Sample();
        Console.WriteLine($"Rendered lane centers {start} → {middle} → {end}");
        if(!(start.top+80<middle.top && middle.top+80<end.top &&
            start.bottom-80>middle.bottom && middle.bottom-80>end.bottom))
            throw new InvalidOperationException("Missing opposing sprite travel.");
        await Task.Delay(2400);
        if(images[0].IsVisible || !images[1].IsVisible || !images[2].IsVisible || images[3].IsVisible || finish.IsVisible)
            throw new InvalidOperationException("First evolution missing.");
        Sample();
        await Task.Delay(3500);
        if(!finish.IsVisible || !images[2].IsVisible || !images[3].IsVisible || images[1].IsVisible)
            throw new InvalidOperationException("Second evolution or completion missing.");
        Sample();
        modal.Close();
        await playback;
        Console.WriteLine("Trade render passed · close guard, exchange, sequential evolutions and completion");
    }
}
