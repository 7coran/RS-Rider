using Sapien.Abilities;
using Sapien.Loot;
using System.Diagnostics;
using Sapien.Engine;
using Sapien.Interface;
using Silk.NET.Vulkan;
using StbImageWriteSharp;
using Picture = Sapien.Engine.Picture;

namespace Sapien.Game;

/// <summary>`Sapien interface OUT`: finished screens drawn as the game draws them, without a window or a world, to look at and to time.</summary>
sealed unsafe class InterfacePictures(Gpu gpu, string dir)
{
    const uint Width = 1920, Height = 1080;

    public int Run(string? only, string? back, bool bench)
    {
        string look = Path.Combine(AppContext.BaseDirectory, "look");
        var pages = new Pages(Path.Combine(AppContext.BaseDirectory, "pages.zip"));
        var onto = gpu.Canvas(Width, Height, Format.R8G8B8A8Unorm, ImageUsageFlags.ColorAttachmentBit | ImageUsageFlags.TransferSrcBit | ImageUsageFlags.TransferDstBit);
        var read = gpu.Room(Width * Height * 4, true);
        var behind = gpu.Room(Width * Height * 4, true);
        byte[]? ground = back == null ? null : StbImageSharp.ImageResult.FromMemory(File.ReadAllBytes(back), StbImageSharp.ColorComponents.RedGreenBlueAlpha) is { Width: (int)Width, Height: (int)Height } b ? b.Data : throw new InvalidDataException("The picture behind must be 1920 by 1080");
        var under = new Span<byte>((void*)behind.Mapped, (int)(Width * Height * 4));
        if (ground != null) ground.CopyTo(under); else under.Fill(12);
        foreach (string name in pages.Names)
        {
            if (!Wanted(name)) continue;
            var stage = new Stage(look);
            pages.Build(name, stage);
            stage.Frame(0, (int)Width, (int)Height);
            Take(name, stage);
        }
        foreach (string name in new[] { "live_gear", "live_tip", "live_bench", "live_loot", "live_find", "live_find_other", "live_find_worse", "live_find_early", "live_find_core", "live_find_taken", "live_prize", "live_locker", "live_dungeon", "live_bank", "live_market_buy", "live_market_find", "live_market_sell", "live_market_own", "live_market_post", "live_board", "live_board_sign" })
            if (Wanted(name)) Take(name, Live(look, name));
        foreach (string name in FightPictures.Names) if (Wanted(name)) Take(name, FightPictures.Live(look, name));
        foreach (string name in PeoplePictures.Names) if (Wanted(name)) Take(name, PeoplePictures.Live(look, name));
        return 0;

        bool Wanted(string name) => only == null || only.Split(',').Any(name.Contains);
        void Take(string name, Stage stage)
        {
            var flats = new Flats(gpu, stage, 0);
            void Frame() => gpu.Once(c =>
            {
                var copy = new BufferImageCopy { ImageSubresource = new(ImageAspectFlags.ColorBit, 0, 0, 1), ImageExtent = new(Width, Height, 1) };
                gpu.Vk.CmdCopyBufferToImage(c, behind.Buffer, onto.Image, ImageLayout.General, 1, &copy);
                gpu.Wait(c);
                flats.Draw(c, onto);
                gpu.Vk.CmdCopyImageToBuffer(c, onto.Image, ImageLayout.General, read.Buffer, 1, &copy);
            });
            Frame();
            if (bench) { var watch = Stopwatch.StartNew(); for (int i = 0; i < 20; i++) Frame(); Console.WriteLine($"{name}: {20 / watch.Elapsed.TotalSeconds:0} FPS with copying"); }
            var pixels = new Span<byte>((void*)read.Mapped, (int)(Width * Height * 4)).ToArray();
            for (int i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
            using var f = File.Create(Path.Combine(dir, name + ".png"));
            new ImageWriter().WritePng(pixels, (int)Width, (int)Height, ColorComponents.RedGreenBlueAlpha, f);
            Console.WriteLine($"{name}: {stage.Count} shapes, {stage.Letters} letters");
        }
    }

    /// <summary>The inventory at work on the game's own rules.</summary>
    static Stage Live(string look, string name)
    {
        var stage = new Stage(look, name.StartsWith("live_find") ? "Line" : "");
        Art.Open(stage, look);
        var stand = new Stand();
        if (name.StartsWith("live_board")) return Board(stage, name == "live_board");
        if (name.StartsWith("live_market")) return Market(stage, stand, name);
        var bags = new Bags(stage.Screen(20, "Inventory", "Raid"), stand.Gear, stand.Raid, null, stand.Bank);
        Hands hands = default;
        void Wait(int n) { for (int i = 0; i < n; i++) { stand.Step(); bags.Frame(in hands, 1 / 60f); stage.Frame(1 / 60f, (int)Width, (int)Height); } }
        void Point(int id) { Wait(30); if (bags.TryFind(id, out var at)) hands.At = at; Wait(30); }
        switch (name)
        {
            case "live_gear": bags.SetOpen(true); Wait(30); break;
            case "live_tip": bags.SetOpen(true); Point(4); break;
            case "live_bench": stand.ToBench(); bags.OpenBench(); Point(128); hands.Down = hands.Up = true; Wait(1); hands = default; Wait(30); break;
            case "live_bank": stand.ToBank(); bags.OpenBank(); Point(501); break;
            case "live_loot": stand.AtLoot(); Wait(60); break;
            case "live_find": bags.FindAt(new(560f, 850f)); stand.AtFind(Item.Gear(ItemCatalog.WeaponId(WeaponKind.Rifle), 25, Rarity.Epic, (Trait)3), Item.Gear(ItemCatalog.ArmourId((ArmourSet)1, GearSlot.Head), 24, Rarity.Rare, Trait.Braced), Item.Gear(ItemCatalog.ArmourId((ArmourSet)2, GearSlot.Boots), 19, Rarity.Common)); Wait(60); break;
            case "live_find_other": bags.FindAt(new(560f, 850f)); stand.AtFind(Item.Gear(ItemCatalog.WeaponId(WeaponKind.Pistol), 26, Rarity.Legendary, (Trait)5)); Wait(60); break;
            case "live_find_worse": bags.FindAt(new(560f, 850f)); stand.AtFind(Item.Gear(ItemCatalog.ArmourId((ArmourSet)1, GearSlot.Chest), 15, Rarity.Uncommon)); Wait(60); break;
            case "live_find_early": bags.FindAt(new(560f, 850f)); stand.AtFind(Item.Gear(ItemCatalog.WeaponId(WeaponKind.Greatsword), 38, Rarity.Rare, (Trait)1), Item.Stack(ItemCatalog.EmberCore, 1)); Wait(60); break;
            case "live_find_core": bags.FindAt(new(560f, 850f)); stand.AtFind(Item.Stack(ItemCatalog.EmberCore, 1)); Wait(60); break;
            case "live_find_taken": bags.FindAt(new(560f, 850f)); stand.AtFind(Item.Gear(ItemCatalog.WeaponId(WeaponKind.Rifle), 25, Rarity.Epic, (Trait)3)); Wait(30); bags.TakeUp(); Wait(20); break;
            case "live_prize": stand.AtFind(Item.Gear(ItemCatalog.WeaponId(WeaponKind.Bellringer), 20, Rarity.Epic, Trait.Slipstream)); Wait(30); bags.TakeUp(); Wait(120); bags.SetOpen(true); Wait(30); Point(12); break;
            case "live_locker": bags.OpenLocker(); Point(1000 + Sapien.Loot.RaidDesk.LockerAt + 1); break;
            case "live_dungeon": stand.IntoTheDungeon(); bags.SetOpen(true); Wait(200); break;
        }
        return stage;
    }

    /// <summary>The board at the gate with everything it can show, or its sign with the strikes at a rock.</summary>
    static Stage Board(Stage stage, bool open)
    {
        var board = new BoardScreen(stage.Screen(23, "Hud", "Tasks", "Board"), stage.Screen(4, "Hud", "Board"), 3, 3);
        var strikes = new StrikeMeter(stage.Screen(3, "Hud", "Doings", "Board"), 6);
        board.SetOrders(true, true, "Pick one. It pays when you come out alive with it done. 2 wait, one after the other.");
        board.SetOffer(0, "See the Drowned Chapel, the Bone Library and the Salt Cellar", "260", true, 1, 3);
        board.SetOffer(1, "Bring out treasure worth 400 marks and never light your lantern", "240", false, 0, 0);
        board.SetOffer(2, "Make a truce with a stranger and leave by the same exit", "350", false, 0, 1);
        board.SetWanted(true, true);
        board.SetHead(0, "Harrow", "640", true); board.SetHead(1, "Old Ferro", "215", false);
        board.SetScore("Harrow killed you. Bring out their tag.", "120", true);
        board.SetOwn("180", "Come out alive 3 times without another murder and it is paid back to you.");
        board.SetSign(!open, "Your order: See the Drowned Chapel, the Bone Library and the Salt Cellar");
        strikes.Set(!open, "Strike the bright flaw", "The more strikes meet it, the better the ore", 2, 3, false);
        board.SetOpen(open);
        for (int i = 0; i < 60; i++)
        {
            Hands hands = new() { At = open ? board.At(1) : default };
            board.Frame(in hands);
            stage.Frame(1 / 60f, (int)Width, (int)Height);
        }
        return stage;
    }

    /// <summary>The auction hall's pages, pressed as a hand would.</summary>
    static Stage Market(Stage stage, Stand stand, string name)
    {
        var hall = new StandHall(stand);
        var window = new TradingWindow(stage.Screen(26, "Inventory", "Raid", "People", "Together", "Menu", "Market"), hall, stand.Gear);
        stand.Player.Goods.Goods.Wallet.AddCores(140);
        Hands hands = default;
        void Wait(int n) { for (int i = 0; i < n; i++) { stand.Step(); hall.Step(); window.Frame(in hands, false, 1 / 60f); stage.Frame(1 / 60f, (int)Width, (int)Height); } }
        void Press(string what) { Wait(20); if (!window.TryFind(what, out hands.At)) throw new InvalidOperationException("Nothing is called " + what); hands.Down = hands.Up = true; Wait(1); hands = new() { At = hands.At }; Wait(20); }
        void Sell(int at) { Press("bag" + at); Press("sell"); }
        window.Open();
        switch (name)
        {
            case "live_market_buy": Press("shelf1"); Press("row2"); break;
            case "live_market_find": Press("find"); hands.Typed = "pal"; Wait(1); hands = default; break;
            case "live_market_sell": Press("Sell"); Press("bag3"); Press("offers"); break;
            case "live_market_own": Press("shelf33"); Press("row0"); if (window.TryFind("offer", out _)) Press("offer"); Press("Sell"); Sell(2); Sell(6); Press("Your sales"); Press("own1"); break;
            case "live_market_post": Press("Post"); break;
        }
        Wait(40);
        return stage;
    }
}
