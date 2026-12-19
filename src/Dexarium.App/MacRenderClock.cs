using System.Runtime.InteropServices;

namespace Dexarium.App;

internal static class MacRenderClock
{
    const string CoreVideo = "/System/Library/Frameworks/CoreVideo.framework/CoreVideo";
    [DllImport(CoreVideo)] static extern int CVDisplayLinkCreateWithActiveCGDisplays(out IntPtr link);
    [DllImport(CoreVideo)] static extern void CVDisplayLinkRelease(IntPtr link);

    internal static void Configure()
    {
        if (CVDisplayLinkCreateWithActiveCGDisplays(out var link) == 0)
        {
            CVDisplayLinkRelease(link);
            return;
        }
        // Avalonia 11.3.23 issue #18895. Keep the native window and use its managed
        // frame clock when macOS cannot supply display ticks. Recheck on upgrades.
        var assembly = typeof(Avalonia.Visual).Assembly;
        Type Service(string name) => assembly.GetType("Avalonia." + name, true)!;
        var locator = Service("AvaloniaLocator");
        var instance = locator.GetProperty("CurrentMutable")!.GetValue(null);
        var loopType = Service("Rendering.RenderLoop");
        var timer = Activator.CreateInstance(Service("Rendering.DefaultRenderTimer"), 60);
        var loop = Activator.CreateInstance(loopType, timer);
        var binding = locator.GetMethod("Bind")!.MakeGenericMethod(Service("Rendering.IRenderLoop")).Invoke(instance,null)!;
        binding.GetType().GetMethod("ToConstant")!.MakeGenericMethod(loopType).Invoke(binding,[loop]);
    }
}
