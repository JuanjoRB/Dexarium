using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Dexarium.App;

// Original pixel panorama. Coordinates follow the right edge so the tower survives a narrow crop.
internal sealed class Landscape : Control
{
    static readonly IBrush[] Paint = new[]{"#F3AD75","#FFD493","#FFEFBE","#CB7461","#945857",
        "#604852","#38454B","#22373B","#16282E","#64918A","#96BBA1","#D74632","#7B3130",
        "#E7D5A7","#F37646","#315756","#F49D65"}.Select(x=>Brush.Parse(x)).ToArray<IBrush>();
    public Landscape(int height)
    {
        Height=height;
        ClipToBounds=true;
        RenderOptions.SetEdgeMode(this,EdgeMode.Aliased);
    }
    public override void Render(DrawingContext c)
    {
        const int s=2;
        int w=(int)Bounds.Width/s+1,h=(int)Bounds.Height/s, sea=h-22;
        void Fill(int x,int y,int width,int height,int color)
        {
            if(width>0 && height>0)c.FillRectangle(Paint[color],new Rect(x*s,y*s,width*s,height*s));
        }
        Fill(0,0,w,h,0);
        Fill(0,0,w,sea/4,16);
        Fill(0,sea/2,w,sea,1);
        var r=new Random(407);
        for(int i=0;i<w/10;i++)
            Fill(r.Next(w),r.Next(sea/2-3,sea/2+4),r.Next(4,26),1,r.Next(2));
        int sun=w-148;
        for(int y=-16;y<=16;y++)
        {
            int radius=(int)Math.Sqrt(272-y*y);
            Fill(sun-radius,sea-24+y,2*radius+1,1,2);
        }
        for(int i=0;i<w/36;i++)
        {
            int x=r.Next(w),y=r.Next(4,sea/2);
            Fill(x,y,28,2,1);Fill(x+6,y-2,12,2,1);Fill(x+10,y-3,5,1,1);Fill(x-4,y+3,14,1,2);
        }
        for(int i=0;i<3;i++)
        {
            int x=sun+24+8*i,y=sea-37-(i==1?4:0);
            Fill(x,y,2,1,5);Fill(x+2,y+1,2,1,5);Fill(x+4,y,2,1,5);
        }
        // Overlapping ridges and their sunlit faces.
        for(int k=0;k<3;k++)
        {
            for(int x=0;x<w;x+=2)
            {
                double d=w-x;
                int peak=(int)((11+6*Math.Sin(d*.063+k*4)+4*Math.Cos(d*.11+k)+4*Math.Sin(d*.021))* (1.45-k*.4));
                int y=sea-peak-5+k*2+r.Next(2);
                Fill(x,y,2,sea-y,3+k);
                if(k==0 && peak>16) Fill(x,y,2,Math.Min(3,peak-16),1);
            }
        }
        Fill(0,sea,w,22,9);
        Fill(0,sea,w,2,10);
        for(int i=0;i<w/2;i++)
        {
            int x=r.Next(w),y=r.Next(21);
            Fill(x,sea+y,r.Next(2,14),1,Math.Abs(x-sun)<r.Next(5,27)?2:r.Next(2)==0?10:15);
        }
        void Pine(int x,int y,int height,int col)
        {
            Fill(x,y-height,1,height,col);
            for(int j=3;j<height-1;j+=3)
            {
                int b=j/5+1;
                Fill(x-b,y-height+j,b*2+1,2,col);
                Fill(x-b-1,y-height+j+1,b*2+3,1,col);
            }
        }
        for(int i=0;i<w;i+=3)if(Math.Abs(i-sun)>42)Pine(i,sea,r.Next(3,11),6);
        for(int x=w-118;x<w;x++)
        {
            int y=sea+13-Math.Min(17,(x-w+118)/2)+r.Next(2);
            Fill(x,y,1,h-y,7);Fill(x,y,1,3,15);
        }
        for(int i=0;i<20;i++)Pine(w-r.Next(3,48),sea,r.Next(12,40),7);
        int t=w-73,b=sea-5;
        // Hilltop archive, antenna, tiled roof, uplink light and lit windows.
        Fill(t-22,b-13,45,14,6);Fill(t-21,b-12,42,12,13);
        Fill(t+7,b-12,14,12,4);
        for(int j=0;j<9;j++)
        {
            Fill(t-26+j,b-13-j,52-2*j,1,12);
            Fill(t-24+j,b-14-j,32-2*j,1,j%3==0?14:11);
        }
        Fill(t-6,b-35,14,30,6);Fill(t-5,b-34,8,29,13);
        Fill(t,b-49,1,13,7);Fill(t-1,b-50,3,3,11);
        Fill(t-9,b-37,20,9,7);Fill(t-10,b-38,22,2,11);Fill(t-7,b-40,16,2,12);
        for(int j=0;j<4;j++)Fill(t-7+4*j,b-35,3,4,j<3?2:0);
        Fill(t-9,b-29,20,2,11);Fill(t-5,b-25,8,2,11);
        for(int j=0;j<3;j++)Fill(t-4,b-21+5*j,4,3,15);
        for(int x=-18;x<=18;x+=6)if(Math.Abs(x)>6)Fill(t+x,b-10,3,5,7);
        Fill(t-25,b-3,49,4,7);
        for(int x=0;x<w;x+=3)
        {
            int height=(int)(12+7*Math.Cos(x*.05));
            if(x<36||x>w-36)Pine(x,h,r.Next(12,38),8);
            if(x<w-196||x>w-106)Pine(x,h,r.Next(3,height+4),8);
        }
    }
}
