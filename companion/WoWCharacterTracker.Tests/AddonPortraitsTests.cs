using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WoWCharacterTracker.Tests;

// The characters' pictures for the addon window: slot files in the addon's Portraits folder and
// the Portraits.lua index (AddonPortraits).
public class AddonPortraitsTests
{
    const string A = "Player-1-0000000A", B = "Player-1-0000000B", C = "Player-1-0000000C";

    // A character keeps its slot (the game may only see a changed file on /reload), new ones take
    // the lowest free slots, and there are never more than the slots.
    [Fact]
    public void Characters_keep_their_slots_and_new_ones_take_free_ones()
    {
        var first = AddonPortraits.AssignSlots([A, B], new Dictionary<string, int>(), 3);
        Assert.Equal(1, first[A]);
        Assert.Equal(2, first[B]);

        var next = AddonPortraits.AssignSlots([C, B], first, 3);
        Assert.Equal(2, next[B]);
        Assert.Equal(1, next[C]); // A's slot was free again
        Assert.False(next.ContainsKey(A));

        var full = AddonPortraits.AssignSlots([A, B, C, "Player-1-0000000D"], new Dictionary<string, int>(), 3);
        Assert.Equal(3, full.Count);
        Assert.False(full.ContainsKey("Player-1-0000000D"));
    }

    [Fact]
    public void The_index_reads_back_what_was_written()
    {
        var slots = new Dictionary<string, int> { [A] = 3, [B] = 1 };
        var lua = AddonPortraits.IndexLua(slots);
        Assert.Contains("WoWCharacterTrackerPortraits = {", lua);
        Assert.Equal(slots, AddonPortraits.ReadIndex(lua));
        Assert.Empty(AddonPortraits.ReadIndex(File.ReadAllText(AddonLuaTests.AddonFile("Portraits.lua"))));
    }

    // A see-through picture goes to the addon whole, like in the app: trimmed to the character, with
    // slightly rounded corners, and marked in the index so the addon draws it without its ring.
    [Fact]
    public void A_see_through_picture_goes_whole_and_marked()
    {
        const int n = 100;
        var px = new byte[n * n * 4];
        for (var y = 20; y < 90; y++)
            for (var x = 25; x < 75; x++)
                (px[(y * n + x) * 4 + 1], px[(y * n + x) * 4 + 3]) = (200, 255); // the character, clear room around it
        var pic = BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgra32, null, px, n * 4);
        pic.Freeze();
        var tga = AddonPortraits.FromPicture(pic);
        Assert.True(AddonPortraits.IsWhole(tga));
        int Alpha(int x, int y) => tga[18 + ((AddonPortraits.Size - 1 - y) * AddonPortraits.Size + x) * 4 + 3];
        Assert.Equal(0, Alpha(0, 0)); // a rounded corner
        Assert.Equal(255, Alpha(AddonPortraits.Size / 2, AddonPortraits.Size / 2)); // the character
        Assert.Equal(0, Alpha(2, AddonPortraits.Size / 2)); // framed as drawn, not trimmed: clear room at the sides
        Assert.Equal(0, Alpha(AddonPortraits.Size / 2, 2)); // and above

        var lua = AddonPortraits.IndexLua(new Dictionary<string, int> { [A] = 3, [B] = 1 }, new HashSet<string> { A });
        Assert.Contains($"WoWCharacterTrackerPortraitsWhole = {{\n  [\"{A}\"] = true,\n}}", lua);
        Assert.Equal(2, AddonPortraits.ReadIndex(lua).Count);
    }

    // Every picture is cut round for the addon, a see-through one (the character alone) too, so its
    // square edges don't show inside the addon's circle.
    [Fact]
    public void A_see_through_picture_is_cut_round_too()
    {
        const int n = 32;
        var px = new byte[n * n * 4];
        for (var y = 0; y < n; y++)
            for (var x = 0; x < n; x++)
                if (x < n / 2) (px[(y * n + x) * 4 + 1], px[(y * n + x) * 4 + 3]) = (200, 255); // drawn on the left half only
        var pic = BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgra32, null, px, n * 4);
        pic.Freeze();
        var tga = AddonPortraits.FromPicture(pic);
        int Alpha(int x, int y) => tga[18 + ((AddonPortraits.Size - 1 - y) * AddonPortraits.Size + x) * 4 + 3];
        Assert.Equal(0, Alpha(0, 0)); // the drawn corner is cut off
        Assert.Equal(255, Alpha(4, AddonPortraits.Size / 2)); // the drawn side's middle stays
        Assert.Equal(0, Alpha(AddonPortraits.Size - 4, AddonPortraits.Size / 2)); // still see-through where nothing was drawn
    }

    // A see-through picture (the character alone) is told apart from the game's round portrait, so a
    // round fallback at login doesn't replace a kept see-through picture (CharacterArt.KeepSeeThrough).
    [Fact]
    public void A_see_through_picture_is_told_from_the_round_portrait()
    {
        static byte[] Png(Func<int, int, byte> alpha)
        {
            const int n = 64;
            var px = new byte[n * n * 4];
            for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                    (px[(y * n + x) * 4 + 2], px[(y * n + x) * 4 + 3]) = (180, alpha(x, y));
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgra32, null, px, n * 4)));
            using var ms = new MemoryStream();
            enc.Save(ms);
            return ms.ToArray();
        }
        var round = new byte[64 * 64 * 4];
        Array.Fill(round, (byte)255);
        AddonPortraits.RoundOff(round, 64);
        Assert.False(CharacterArt.IsSeeThrough(Png((x, y) => round[(y * 64 + x) * 4 + 3])));
        Assert.False(CharacterArt.IsSeeThrough(Png((_, _) => 255))); // an old square one
        // A round crop of the game world with stray clear specks all over (about 6% inside the circle): not see-through.
        Assert.False(CharacterArt.IsSeeThrough(Png((x, y) => (byte)((y * 64 + x) % 17 == 0 ? 0 : round[(y * 64 + x) * 4 + 3]))));
        Assert.True(CharacterArt.IsSeeThrough(Png((x, y) => (byte)(x > 20 && x < 44 && y > 10 ? 255 : 0)))); // a bust
        Assert.Null(CharacterArt.IsSeeThrough([1, 2, 3]));
    }

    // A see-through picture is shown as framed in game: the square inside the clear room
    // GridDecoder leaves around it. A sliver of a character (a model that only partly drew) isn't one.
    [Fact]
    public void A_see_through_picture_is_shown_as_framed()
    {
        var f = CharacterArt.Framed;
        Assert.Equal(0.115, f.X, 3);
        Assert.Equal(0.769, f.Width, 3);
        Assert.Equal(1, f.X * 2 + f.Width, 6);

        const int n = 100;
        var px = new byte[n * n * 4];
        for (var y = 40; y < 50; y++)
            for (var x = 40; x < 50; x++)
                px[(y * n + x) * 4 + 3] = 255;
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgra32, null, px, n * 4)));
        using var sliver = new MemoryStream();
        enc.Save(sliver);
        Assert.False(CharacterArt.IsSeeThrough(sliver.ToArray()));
    }

    // A Discord thumbnail is tiny, so a see-through picture goes cut to a square around the character
    // (with a little room), not with the clear room around it. A round portrait goes as it is.
    [Fact]
    public void A_see_through_thumbnail_is_cut_to_the_character()
    {
        const int n = 130;
        var px = new byte[n * n * 4];
        for (var y = 30; y < 115; y++) // a character 40 wide and 85 tall, low in the picture
            for (var x = 45; x < 85; x++)
                (px[(y * n + x) * 4 + 2], px[(y * n + x) * 4 + 3]) = (200, 255);
        Assert.Equal((22, 28, 86), CharacterArt.ThumbnailSquare(px, n, n)); // 1-2 lines a side cut (3% of what is drawn), not the top
        Assert.Null(CharacterArt.ThumbnailSquare(new byte[n * n * 4], n, n));
        // A thin weapon sticking out to the left doesn't widen the square.
        var spear = (byte[])px.Clone();
        for (var x = 5; x < 45; x++) spear[(60 * n + x) * 4 + 3] = 255;
        Assert.Equal((21, 28, 86), CharacterArt.ThumbnailSquare(spear, n, n)); // the spear is cut, one more column kept

        static byte[] Png(byte[] px, int n) => WoWCharacterTracker.Ui.ImageRender.Png(BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgra32, null, px, n * 4));
        var cut = BitmapDecoder.Create(new MemoryStream(CharacterArt.ForThumbnail(Png(px, n))), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
        Assert.Equal(86, cut.PixelWidth);
        Assert.Equal(86, cut.PixelHeight);

        var round = new byte[64 * 64 * 4];
        Array.Fill(round, (byte)255);
        AddonPortraits.RoundOff(round, 64);
        var roundPng = Png(round, 64);
        Assert.Equal(roundPng, CharacterArt.ForThumbnail(roundPng));
        Assert.Equal(new byte[] { 1, 2, 3 }, CharacterArt.ForThumbnail([1, 2, 3]));
    }

    // Plain 32-bit TGA, rows from the bottom; round, so the corners are see-through and the middle isn't.
    [Fact]
    public void A_portrait_is_a_round_tga()
    {
        const int size = 4;
        var pixels = new byte[size * size * 4];
        for (var i = 0; i < pixels.Length; i += 4) (pixels[i], pixels[i + 3]) = ((byte)(i / 16), 255); // blue = row
        AddonPortraits.RoundOff(pixels, size);
        Assert.Equal(0, pixels[3]); // top left corner
        Assert.Equal(255, pixels[(1 * size + 1) * 4 + 3]); // the middle

        var tga = AddonPortraits.Tga(pixels, size);
        Assert.Equal(18 + size * size * 4, tga.Length);
        Assert.Equal(2, tga[2]);
        Assert.Equal(size, tga[12]);
        Assert.Equal(size, tga[14]);
        Assert.Equal(32, tga[16]);
        Assert.Equal(8, tga[17]);
        Assert.Equal(3, tga[18]); // the first stored row is the bottom one
        Assert.Equal(0, tga[18 + 3 * size * 4]);
        Assert.True(AddonPortraits.Blank.Length < 1000, "unused slots take next to no space");
    }

    // Every slot is there from the first write (a running game only finds files it saw at start),
    // unused ones blank, and a reinstall of the addon keeps the index.
    [Fact]
    public void Writing_fills_every_slot_and_survives_an_addon_update()
    {
        var dir = Path.Combine(Path.GetTempPath(), "wct-portraits-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "Interface"));
        try
        {
            Assert.False(AddonPortraits.Write(dir, [(A, [1, 2, 3])])); // no addon: nothing
            AddonInstaller.Install(dir, 16001);
            var face = AddonPortraits.Tga(new byte[16 * 4], 4);
            Assert.True(AddonPortraits.Write(dir, [(A, face)]));
            var folder = AddonPortraits.Dir(dir);
            Assert.Equal(AddonPortraits.SlotCount, Directory.GetFiles(folder, "*.tga").Length);
            Assert.Equal(face, File.ReadAllBytes(Path.Combine(folder, "1.tga")));
            Assert.Equal(AddonPortraits.Blank, File.ReadAllBytes(Path.Combine(folder, "2.tga")));

            Assert.False(AddonPortraits.Write(dir, [(B, face), (A, face)])); // all there already
            var index = File.ReadAllText(Path.Combine(AddonInstaller.TargetDir(dir), AddonPortraits.IndexFile));
            Assert.Equal(new Dictionary<string, int> { [A] = 1, [B] = 2 }, AddonPortraits.ReadIndex(index));

            Assert.True(AddonInstaller.MatchesBundled(dir)); // the app's index isn't a changed addon file
            AddonInstaller.Install(dir, 16001);
            Assert.Equal(index, File.ReadAllText(Path.Combine(AddonInstaller.TargetDir(dir), AddonPortraits.IndexFile)));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    // The Class colors look's race crests: a file for every race from the first write, blank until a
    // character of that race is shown, and the index names the ones that are there.
    [Fact]
    public void Race_crests_are_written_and_listed_for_the_shown_races()
    {
        var dir = Path.Combine(Path.GetTempPath(), "wct-portraits-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "Interface"));
        try
        {
            AddonInstaller.Install(dir, 16001);
            var crest = AddonPortraits.Tga(new byte[16 * 4], 4);
            Assert.True(AddonPortraits.Write(dir, [], crests: new Dictionary<string, byte[]> { ["NightElf"] = crest }));
            var folder = AddonPortraits.CrestsDir(dir);
            Assert.Equal(RaceCrests.Races.Count, Directory.GetFiles(folder, "*.tga").Length);
            Assert.Equal(crest, File.ReadAllBytes(Path.Combine(folder, "NightElf.tga")));
            Assert.Equal(AddonPortraits.Blank, File.ReadAllBytes(Path.Combine(folder, "Orc.tga")));
            var index = File.ReadAllText(Path.Combine(AddonInstaller.TargetDir(dir), AddonPortraits.IndexFile));
            Assert.Contains("WoWCharacterTrackerCrests = {\n  NightElf = true,\n}", index);

            Assert.True(AddonInstaller.MatchesBundled(dir)); // not changed addon files
            AddonInstaller.Install(dir, 16001);
            Assert.Equal(crest, File.ReadAllBytes(Path.Combine(folder, "NightElf.tga"))); // kept by an addon update
            Assert.False(AddonPortraits.Write(dir, [])); // all there already, now without a Night Elf
            Assert.Equal(AddonPortraits.Blank, File.ReadAllBytes(Path.Combine(folder, "NightElf.tga")));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    // A crest keeps its shape, in the middle of the square.
    [Fact]
    public void A_crest_goes_whole_in_the_middle_of_a_clear_square()
    {
        const int w = 100, h = 200;
        var pic = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, Enumerable.Repeat((byte)255, w * h * 4).ToArray(), w * 4);
        var tga = AddonPortraits.FromCrest(pic);
        const int size = AddonPortraits.CrestSize;
        Assert.Equal(18 + size * size * 4, tga.Length);
        int Alpha(int x, int y) => tga[18 + ((size - 1 - y) * size + x) * 4 + 3];
        Assert.Equal(255, Alpha(size / 2, size / 2));
        Assert.Equal(255, Alpha(size / 2, 2));
        Assert.Equal(0, Alpha(10, size / 2));
        Assert.Equal(0, Alpha(size - 10, size / 2));
    }

    // A sync that changes nothing reads nothing: what each slot holds is remembered from the last
    // write, so the 128 slot files (about 2 MB) aren't read again to compare. A slot file changed
    // behind the app's back stays as it is, which shows nobody read it; a changed picture is written.
    [Fact]
    public void A_second_write_with_the_same_pictures_reads_no_slot_files()
    {
        var dir = Path.Combine(Path.GetTempPath(), "wct-portraits-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(dir, "Interface"));
        try
        {
            AddonInstaller.Install(dir, 16001);
            var face = AddonPortraits.Tga(new byte[16 * 4], 4);
            AddonPortraits.Write(dir, [(A, face)]);
            var folder = AddonPortraits.Dir(dir);
            File.WriteAllBytes(Path.Combine(folder, "2.tga"), [9]);

            Assert.False(AddonPortraits.Write(dir, [(A, face)]));
            Assert.Equal([9], File.ReadAllBytes(Path.Combine(folder, "2.tga")));

            var other = AddonPortraits.Tga([.. Enumerable.Repeat((byte)255, 16 * 4)], 4);
            AddonPortraits.Write(dir, [(A, other)]);
            Assert.Equal(other, File.ReadAllBytes(Path.Combine(folder, "1.tga")));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    // A portrait file is rewritten at every check-in: its new conversion replaces the old one instead
    // of adding another (16 KB each) for the rest of the session. (Decodes with WPF: Windows only.)
    [Fact]
    public async Task A_rewritten_portrait_replaces_its_old_conversion()
    {
        var file = Path.Combine(Path.GetTempPath(), "wct-portrait-" + Guid.NewGuid().ToString("N") + ".png");
        File.WriteAllBytes(file, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg=="));
        try
        {
            var before = AddonPortraits.ConvertedCount;
            Assert.NotNull(await AddonPortraits.ConvertAsync(file));
            File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(1)); // a check-in wrote it again
            Assert.NotNull(await AddonPortraits.ConvertAsync(file));
            Assert.Equal(before + 1, AddonPortraits.ConvertedCount);
        }
        finally { File.Delete(file); }
    }
}
