using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Dexarium.Application;
using Dexarium.Archive;
using Dexarium.Completion;
using Dexarium.Domain;
using Dexarium.Engine;
using Dexarium.Infrastructure;
using Dexarium.Presentation;
using Dexarium.SaveAdapters;
using Dexarium.SpriteCatalog;

namespace Dexarium.App;

public class Program : Avalonia.Application
{
    [STAThread]
    public static void Main(string[] args)
    {
        if(args.FirstOrDefault()=="--link")
        {
            Environment.ExitCode=Link.ReceiveCommand.Run(args).GetAwaiter().GetResult();
            return;
        }
        if (args.FirstOrDefault()=="--migrate")
        {
            try
            {
                if (args.Length!=3) throw new ArgumentException("Usage: --migrate input.dexarium output.dexarium");
                CreateLibrary().Migrate(args[1],args[2]);
                Console.WriteLine("Verified and published a new v2 archive.");
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e.Message);
                Environment.ExitCode=1;
            }
            return;
        }
        if (OperatingSystem.IsMacOS()) MacRenderClock.Configure();

        AppBuilder.Configure<Program>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
    }

    static Library CreateLibrary() => new(new ZipStore(new SqliteCatalog()),
        new GameBoy(new PkhexEngine(),Registry.Default), new PkhexEngine());

    // Print a digest of the full report without writing trainer or Pokémon identifiers to logs.
    static void PrintEvidence(Workspace vm)
    {
        var info = vm.Saves.Single().Info;
        var report = vm.Report ?? throw new InvalidDataException("Missing report.");
        Console.WriteLine($"PID={Environment.ProcessId} profile={info.Id} aliases={info.Aliases?.Length ?? 0}");
        Console.WriteLine($"analysis={Digest.Hash(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(report))}");
        Console.WriteLine($"time={report.PlayTime} party={report.Pokemon.Count(x=>x.Box==0)} PC={report.Pokemon.Count(x=>x.Box>0)} badges={System.Numerics.BitOperations.PopCount((uint)report.Badges)} seen={report.Dex.Count(x=>x.Seen)} owned={report.Dex.Count(x=>x.Owned)}");
    }

    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        // Include popups and dialogs, which can have their own visual roots.
        Styles.Add(new Style(x=>x.Is<TemplatedControl>())
        {
            Setters={
                new Setter(TemplatedControl.FontFamilyProperty,ReadableUi.BodyFont),
                new Setter(TemplatedControl.FontSizeProperty,16d)
            }
        });
        RequestedThemeVariant = ThemeVariant.Dark;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var pack = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".dexarium","sprites");
            Catalog catalog;
            string status;
            try
            {
                catalog = new Catalog(File.Exists(Path.Combine(pack,"manifest.json")) ? pack : null);
                status = $"{catalog.Count} local sprites · built-in fallback";
            }
            catch (Exception e)
            {
                catalog = new Catalog();
                status = "Using built-in fallback · " + e.Message;
            }
            var library = CreateLibrary();
            var vm = new Workspace(library,new Kanto(),catalog);
            var window = new Shell(vm,status);
            desktop.MainWindow = window;
            if (desktop.Args is ["--verify-trade-render"])
                window.Opened+=async (_,_)=>{
                    try { await window.VerifyTradeRender(); }
                    catch(Exception ex) { Console.Error.WriteLine(ex); desktop.Shutdown(1); return; }
                    window.Close();
                };
            if (desktop.Args is ["--smoke", string sample])
            {
                vm.Open(sample,false);
                if (vm.Report == null && !(vm.Bank.Enabled && vm.Bank.Entries().Length>0))
                    throw new InvalidDataException("Smoke fixture missing.");
            }
            if (desktop.Args?.Contains("--smoke") == true)
                window.Opened += (_,_) => Avalonia.Threading.DispatcherTimer.RunOnce(() =>
                {
                    if (desktop.Args is ["--smoke", "capture", string archive, string first, string second])
                    {
                        vm.Open(archive,true);
                        vm.Import(first);
                        vm.Run(()=>vm.Import(second));
                        if (vm.Pending == null || vm.Saves.Length != 1) throw new InvalidDataException("Expected duplicate.");
                        Console.WriteLine(vm.Status);
                        vm.Run(vm.Associate);
                        if (vm.Pending != null) throw new InvalidDataException(vm.Status);
                        PrintEvidence(vm);
                    }
                    else if (desktop.Args is ["--smoke", "recover", string path, string output])
                    {
                        vm.Run(()=>vm.Open(path,false));
                        PrintEvidence(vm);
                        vm.Export(output);
                    }
                    Console.WriteLine(status);
                    window.VerifyRendering();
                    Console.WriteLine("Dexarium desktop smoke passed · " + System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture);
                    window.Close();
                }, TimeSpan.FromSeconds(1));
        }
        base.OnFrameworkInitializationCompleted();
    }
}
