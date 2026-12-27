namespace WoWCharacterTracker.Tests;

public class BlizzardArmoryTests
{
    [Fact]
    public void The_picture_comes_from_the_number_in_the_guid()
    {
        // A real character, its picture checked on the armory.
        Assert.Equal("https://render.worldofwarcraft.com/forever-eu/character/6948/189/4017085-avatar.jpg",
            BlizzardArmory.AvatarUrl("forever", "eu", "Player-6948-003D4BBD"));
    }

    // Before December 2026 the address had no realm; some characters have only that picture.
    [Fact]
    public void The_old_address_has_no_realm()
    {
        Assert.Equal("https://render.worldofwarcraft.com/forever-eu/character/189/4017085-avatar.jpg",
            BlizzardArmory.AvatarUrl("forever", "eu", "Player-6948-003D4BBD", oldAddress: true));
        Assert.Equal("https://render.worldofwarcraft.com/forever-eu/character/189/4017085-main-raw.png#crop4-55",
            BlizzardArmory.HeadUrl("forever", "eu", "Player-6948-003D4BBD", "Gnome", oldAddress: true));
    }

    [Fact]
    public void The_old_models_have_their_own_picture() =>
        Assert.Equal("https://render.worldofwarcraft.com/forever-eu/character/6948/189/4017085-avatar-sd.jpg",
            BlizzardArmory.AvatarUrl("forever", "eu", "Player-6948-003D4BBD", sd: true));

    // A friend's sharper picture: the big see-through render, marked to be cut down to the head.
    [Fact]
    public void The_head_shot_comes_from_the_big_render()
    {
        var url = BlizzardArmory.HeadUrl("forever", "eu", "Player-6948-003D4BBD", "Gnome");
        Assert.Equal("https://render.worldofwarcraft.com/forever-eu/character/6948/189/4017085-main-raw.png#crop4-55", url);
        Assert.Equal(0.55, BlizzardArmory.HeadShareOf(url!));
        Assert.Equal(0.34, BlizzardArmory.HeadShareOf(BlizzardArmory.HeadUrl("forever", "eu", "Player-6948-003D4BBD", "Human")!));
        Assert.True(BlizzardArmory.IsHeadShot(url!));
        Assert.Equal(0, BlizzardArmory.HeadDropOf(url!));
        var tauren = BlizzardArmory.HeadUrl("forever", "eu", "Player-6948-003D4BBD", "Tauren")!;
        Assert.EndsWith("#crop4-52d3", tauren);
        Assert.Equal(0.52, BlizzardArmory.HeadShareOf(tauren));
        Assert.Equal(0.03, BlizzardArmory.HeadDropOf(tauren));
        Assert.False(BlizzardArmory.IsHeadShot(BlizzardArmory.AvatarUrl("forever", "eu", "Player-6948-003D4BBD")!));
    }

    // The head shot: a square from the top of the drawn body, centered on the head, at most 256 px.
    [Fact]
    public void A_head_shot_is_a_square_around_the_head()
    {
        // A 1600x1200 render: a "body" 160 wide from y 100 to 1100, its "head" 80 wide at x 900-980, and a
        // shoulder pad on one side only (x 980-1300) from y 150 that must neither widen the square nor pull it off the head.
        const int w = 1600, h = 1200;
        var px = new byte[w * h * 4];
        for (var y = 100; y < 1100; y++)
        {
            var (x0, x1) = y < 200 ? (900, 980) : (860, 1020);
            for (var x = x0; x < x1; x++) px[(y * w + x) * 4 + 3] = 255;
            if (y is >= 150 and < 230) for (var x = 980; x < 1300; x++) px[(y * w + x) * 4 + 3] = 255;
        }
        var head = CharacterArt.HeadShot(Png(px, w, h), 0.26);
        Assert.NotNull(head);
        var img = System.Windows.Media.Imaging.BitmapFrame.Create(new MemoryStream(head!));
        Assert.Equal(256, img.PixelWidth);
        Assert.Equal(256, img.PixelHeight);
        var cut = new byte[256 * 256 * 4];
        new System.Windows.Media.Imaging.FormatConvertedBitmap(img, System.Windows.Media.PixelFormats.Bgra32, null, 0).CopyPixels(cut, 256 * 4, 0);
        // 260 px of render (26% of 1000, more than 1.8 x the 80 px head; the pad left out) from y 84: the head in the middle, clear above it and at the sides.
        Assert.True(cut[(40 * 256 + 128) * 4 + 3] > 128); // the head
        Assert.True(cut[(2 * 256 + 128) * 4 + 3] < 128);  // above it
        Assert.True(cut[(40 * 256 + 4) * 4 + 3] < 128);   // beside it
        Assert.True(cut[(40 * 256 + 178) * 4 + 3] < 128); // and on the pad's side: the head stays in the middle
        Assert.Null(CharacterArt.HeadShot(Png(new byte[64 * 64 * 4], 64, 64), 0.34)); // nothing drawn

        // In the addon it keeps its whole square (AddonPortraits.FromPicture): the head's top row is
        // where it is in the head shot, not cut off with the clear room a picture taken in game has.
        img.Freeze();
        var tga = AddonPortraits.FromPicture(img, headShot: true);
        Assert.True(AddonPortraits.IsWhole(tga));
        int Alpha(int x, int y) => tga[18 + ((AddonPortraits.Size - 1 - y) * AddonPortraits.Size + x) * 4 + 3];
        Assert.True(Alpha(64, 4) < 128);
        Assert.True(Alpha(64, 12) > 128);
        Assert.True(Alpha(40, 12) < 128); // the head is 40 of 128 px wide, not wider
    }

    static byte[] Png(byte[] px, int w, int h) => WoWCharacterTracker.Ui.ImageRender.Png(
        System.Windows.Media.Imaging.BitmapSource.Create(w, h, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, px, w * 4));

    [Theory]
    [InlineData("", "eu", "Player-6948-003D4BBD")]
    [InlineData("forever", "", "Player-6948-003D4BBD")]
    [InlineData("forever", "eu", "")]
    [InlineData("forever", "eu", "Creature-0-6948-0-1-2")]
    [InlineData("forever", "eu", "Player-6948-XYZ")]
    [InlineData("forever", "eu", "Player--003D4BBD")]
    public void No_picture_without_game_region_or_player_guid(string game, string region, string guid) =>
        Assert.Null(BlizzardArmory.AvatarUrl(game, region, guid));

    [Fact]
    public void The_page_is_found_by_name_and_surname() =>
        Assert.Equal("https://worldofwarcraft.blizzard.com/en-us/forever/eu/armory/character/zeb-drygbeck",
            BlizzardArmory.ProfileUrl("forever", "eu", "Zeb", "Drygbeck"));

    [Fact]
    public void No_page_without_a_surname() =>
        Assert.Null(BlizzardArmory.ProfileUrl("forever", "eu", "Zeb", ""));

    static CharacterRow FriendRow()
    {
        var snap = Snapshot.Of(new Entry { Kind = "snapshot", Guid = "Player-6948-003D4BBD", Char = "Zeb", Surname = "Drygbeck", Realm = "R", Level = 60, At = 1, Region = "eu" });
        var row = CharacterRow.Build(new TrackerData([], [snap]), Flavors.Forever, new GameLookup(Flavors.Forever, () => { })).Single();
        row.IsFriend = true;
        return row;
    }

    [Fact]
    public void A_characters_own_model_wins_until_the_switch_matches_it()
    {
        var row = FriendRow();
        bool? saved = null;
        row.SetArmoryChoice(sdDefault: false, sdOverride: null, choice => saved = choice);
        Assert.True(row.UseArmoryHd);

        row.UseArmorySd = true; // differs from the switch: kept
        Assert.Equal((true, true), (row.ArmorySd, saved));

        row.SetArmoryDefault(true); // the switch now says the same: follows it
        row.SetArmoryDefault(false);
        Assert.False(row.ArmorySd);
    }

    [Fact]
    public void Picking_the_switchs_model_saves_no_override()
    {
        var row = FriendRow();
        bool? saved = true;
        var standard = true;
        row.SetPortraitChoice(true, s => standard = s);
        row.SetArmoryChoice(sdDefault: true, sdOverride: null, choice => saved = choice);
        Assert.True(row.UseStandardPortrait);

        row.UseArmorySd = true; // from Standard back to the armory, as the switch has it
        Assert.Equal((false, (bool?)null), (standard, saved));
        Assert.True(row.UseArmorySd);
    }

    [Fact]
    public void Only_Forever_has_this_armory()
    {
        Assert.Equal("forever", Flavors.Forever.ArmoryGame);
        Assert.Equal("", Flavors.Retail.ArmoryGame);
    }
}
