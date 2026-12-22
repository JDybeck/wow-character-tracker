using System.Collections.ObjectModel;

namespace WoWCharacterTracker.ViewModels;

// Home for one game tab: the character played last (Playing now while the game runs), today's
// moments counted over every character, and a feed of the newest moments to share. The character's
// leveling numbers come from the same StreamSnapshot the stream overlay shows, so both agree.
sealed class HomeViewModel(Flavor flavor, GameLookup lookup) : Observable
{
    const int FeedSize = 30;

    CharacterRow? hero;
    public CharacterRow? Hero { get => hero; private set { Set(ref hero, value); Raise(nameof(HasHero)); Raise(nameof(ShowThisLevel)); } }
    public bool HasHero => hero is not null;

    StreamSnapshot card = StreamSnapshot.Empty;
    public StreamSnapshot Card { get => card; private set { Set(ref card, value); Raise(nameof(ThisLevelText)); Raise(nameof(ShowThisLevel)); } }
    // Played since the last ding: nothing to say right after one (or before /played answers).
    public string ThisLevelText => card.LevelPlayed is { Length: > 0 } t && t != "0s" ? t : "-";
    // Only when there's a time to show: at max level there is no "this level", and right after a ding
    // there's nothing yet. Then the tile goes and the other three share the row.
    public bool ShowThisLevel => hero is not { AtMaxLevel: true } && ThisLevelText != "-";

    // The Gold tile's label: "12,345g account", the gold of all your characters in this game tab
    // (as the addon shows it). Just "Gold" when the hero is the only one with gold.
    string goldLabel = "Gold";
    public string GoldLabel { get => goldLabel; private set => Set(ref goldLabel, value); }

    bool playing;
    public bool Playing { get => playing; private set { Set(ref playing, value); Raise(nameof(HeroTitle)); } }
    public string HeroTitle => Playing ? "PLAYING NOW" : "LAST PLAYED";

    // "Reached level 40 in 1h 12m · average 1h 40m"
    string paceText = "";
    public string PaceText { get => paceText; private set => Set(ref paceText, value); }

    // Today for the hero, and under it each other character that did something today, with what.
    public TodaySection Today { get; } = new("TODAY");
    public ObservableCollection<OtherToday> OtherToday { get; } = [];
    public bool HasOtherToday => OtherToday.Count > 0;
    public bool HasAnyToday => Today.HasItems || HasOtherToday;

    public ObservableCollection<MomentRow> Feed { get; } = [];
    public bool HasFeed => Feed.Count > 0;

    // Under your own moments, those of friends who share them.
    public ObservableCollection<MomentRow> FriendFeed { get; } = [];
    public bool HasFriendFeed => FriendFeed.Count > 0;

    // Friends who share with you, the one seen last first (when isn't Battle.net's online: friends'
    // updates reach the app through your saved file, on /reload or logout).
    const int FriendsShown = 6;
    public ObservableCollection<CharacterRow> Friends { get; } = [];
    public bool HasFriends => Friends.Count > 0;

    // The calendar in the tab row (CalendarStrip, UpcomingEvents): your characters' guild events and invites with their
    // sign-ups, then the holidays on now or soon. As fresh as the last /reload or logout of each character.
    public ObservableCollection<UpcomingEvent> Upcoming { get; } = [];
    public bool HasUpcoming => Upcoming.Count > 0;
    public ObservableCollection<HolidayRow> Holidays { get; } = [];
    public bool HasHolidays => Holidays.Count > 0;
    public bool HasCalendar => HasUpcoming || HasHolidays;
    // The strip in the tab row shows the next event, its sign-up ticked when it's settled.
    public UpcomingEvent? NextEvent => Upcoming.FirstOrDefault();
    public string NextStatus => NextEvent is { Status.Length: > 0 } e ? (e.IsDone ? "\u2713 " : "") + e.Status : "";

    public void Show(IReadOnlyList<CharacterRow> rows, IReadOnlyList<Entry> events, IReadOnlyList<DayTotals> days, IReadOnlySet<string> sent, bool gameRunning,
        IEnumerable<CharacterRow> friends, IReadOnlyList<CalendarEvent>? calendar = null)
    {
        var names = rows.GroupBy(r => r.Guid).ToDictionary(g => g.Key, g => g.First().FullName);
        var now = DateTimeOffset.Now;
        Upcoming.Become([.. UpcomingEvents.Build(calendar ?? [], names, now, zone: TimeZoneInfo.Local)]);
        Holidays.Become([.. UpcomingEvents.Holidays(calendar ?? [], names, now, TimeZoneInfo.Local)]);
        Raise(nameof(HasUpcoming));
        Raise(nameof(HasHolidays));
        Raise(nameof(NextEvent));
        Raise(nameof(NextStatus));
        Raise(nameof(HasCalendar));

        Friends.Become([.. LatestFriends(friends, FriendsShown)]);
        foreach (var f in Friends) _ = f.LoadPictureAsync(flavor);
        Raise(nameof(HasFriends));

        // Real characters first: the test ones only lead when there's nothing else.
        Hero = rows.Where(r => !r.IsTest).MaxBy(r => r.LastSeen) ?? rows.MaxBy(r => r.LastSeen);
        Playing = gameRunning && Hero is not null;
        Card = Hero is { } h ? StreamSnapshot.Build(StreamViewModel.Character(h, flavor), events, DateTimeOffset.Now) : StreamSnapshot.Empty;
        PaceText = Hero is { } p ? Pace(p) : "";
        GoldLabel = AccountGold(rows, Hero);

        ShowToday(rows, events, days, sent, DateTime.Now);

        Fill(Feed, rows.ToDictionary(r => r.Guid), events, sent);
        Raise(nameof(HasFeed));

        // Friends' moments come with their rows (the highlights and level times they share).
        var friendRows = friends.GroupBy(f => f.Guid).ToDictionary(g => g.Key, g => g.First());
        // A friend's moments of the same kind on one day (a battleground again and again) show once (MomentRuns).
        Fill(FriendFeed, friendRows, friendRows.Values.SelectMany(f => f.Events), sent);
        Raise(nameof(HasFriendFeed));
    }

    void ShowToday(IReadOnlyList<CharacterRow> rows, IReadOnlyList<Entry> events, IReadOnlyList<DayTotals> days, IReadOnlySet<string> sent, DateTime now)
    {
        var keys = flavor.HasRatings;
        var hero = Hero?.Guid;
        Today.Show(TodayStats.Build(events, days, sent, keys, now, hero));
        OtherToday.Clear();
        foreach (var other in Others(rows, TodayStats.ByCharacter(events, days, sent, keys, now), hero)) OtherToday.Add(other);
        Raise(nameof(HasOtherToday));
        Raise(nameof(HasAnyToday));
    }

    // The hero's gold plus that of the other characters with any. Test characters only count with a
    // test hero, so a real total never has made-up gold in it.
    internal static string AccountGold(IEnumerable<CharacterRow> rows, CharacterRow? hero)
    {
        if (hero is null) return "Gold";
        var others = rows.Where(r => r.Guid != hero.Guid && r.Money > 0 && r.IsTest == hero.IsTest).ToList();
        return others.Count == 0 ? "Gold" : $"{Format.Gold(hero.Money + others.Sum(r => r.Money))} account";
    }

    // The characters other than the hero that did something today, the one played last first.
    internal static IEnumerable<OtherToday> Others(IEnumerable<CharacterRow> rows, IReadOnlyDictionary<string, List<TodayCount>> done, string? hero) =>
        rows.Where(r => r.Guid != hero && done.ContainsKey(r.Guid))
            .OrderByDescending(r => r.LastSeen)
            .Select(r => new OtherToday(r, done[r.Guid]));

    // The newest level-ups and highlights of these characters, newest first. A character's moments of
    // the same kind on one day are one row ("reached levels 4 to 6", MomentRuns); your own row lists
    // each moment to share on its own. A run shown before keeps its row (its open list of moments too).
    void Fill(ObservableCollection<MomentRow> feed, Dictionary<string, CharacterRow> byGuid, IEnumerable<Entry> events, IReadOnlySet<string> sent)
    {
        var newest = events
            .Where(e => byGuid.ContainsKey(e.Guid) && (e.Kind == "level" || EventKinds.Highlights.Contains(e.Kind)))
            .Where(e => HighlightText.Of(e) is var (verb, subject) && verb.Length + subject.Length > 0)
            .OrderByDescending(e => e.At);
        var runs = MomentRuns.Of(newest);
        var shown = new Dictionary<string, MomentRow>();
        foreach (var m in feed) shown.TryAdd(m.Key, m);
        var rows = new List<MomentRow>();
        var portraits = new HashSet<CharacterRow>();
        foreach (var run in runs.Take(FeedSize))
        {
            var e = run[0];
            var key = MomentRow.KeyOf(run);
            if (shown.Remove(key, out var same) && ReferenceEquals(same.Character, byGuid[e.Guid]))
            {
                same.StillThere(sent);
                if (same.Row.Info?.CanRetry == true) _ = same.Row.LoadIconAsync(flavor);
                if (same.ShowsPortrait && portraits.Add(same.Character)) _ = same.Character.LoadPictureAsync(flavor);
                rows.Add(same);
                continue;
            }
            var row = HighlightRow.From(e);
            row.Info = row.ItemId > 0 ? lookup.For("item", row.ItemId) : null;
            var who = byGuid[e.Guid];
            // Your own run: each moment, to share one of them.
            var moments = who.IsOwn && run.Count > 1
                ? run.Select(l => new MomentRow(HighlightRow.From(l), who, sent.Contains(l.Id))).ToList()
                : null;
            rows.Add(new MomentRow(row, who, who.IsOwn && run.All(m => sent.Contains(m.Id)), run, moments));
            if (row.ItemId > 0) _ = row.LoadIconAsync(flavor);
            else if (portraits.Add(who)) _ = who.LoadPictureAsync(flavor); // once per character
        }
        feed.Become(rows);
    }

    // Each friend once, with the character they played last; the one seen last first.
    internal static IEnumerable<CharacterRow> LatestFriends(IEnumerable<CharacterRow> friends, int count) =>
        friends.GroupBy(f => f.FriendTag)
            .Select(g => g.MaxBy(f => f.LastSeen)!)
            .OrderByDescending(f => f.LastSeen)
            .Take(count);

    // Posted just now (by the tracker or a Share click): the row says so.
    public void MarkPosted(string id)
    {
        foreach (var m in Feed)
        {
            if (m.Row.Source?.Id == id && m.Moments is null) m.Posted = true;
            if (m.Moments is not { } moments) continue;
            foreach (var one in moments.Where(o => o.Row.Source?.Id == id)) one.Posted = true;
            m.Posted = moments.All(o => o.Posted);
        }
    }

    // How the leveling goes; at max level the last ding is old news, so nothing.
    static string Pace(CharacterRow c)
    {
        if (c.AtMaxLevel) return "";
        var last = c.Events.LastOrDefault(e => e.Kind == "level" && e.Seconds > 0);
        var parts = new List<string>();
        if (last is not null) parts.Add($"{last.Level - 1} to {last.Level} took {Format.Duration(last.Seconds)}");
        if (c.Leveling.AverageText.Length > 0) parts.Add($"average {c.Leveling.AverageText}");
        return string.Join(" · ", parts);
    }
}

// Another character's day on Home: its name and what it did ("2 levels · 14 quests · +3 item level").
sealed record OtherToday(CharacterRow Character, IReadOnlyList<TodayCount> Counts)
{
    public string Line => string.Join("  ·  ", Counts.Select(c => $"{c.Value} {c.What}"));
}

// A moment in Home's feed: who did what ("Kitty Pryde looted Felvine Seed"), when, and whether it went to Discord.
// run: the moments this row stands for, newest first (a friend's "won 3, lost 2 in Warsong Gulch"); the row's is the first.
// moments: your own run, a row per moment, each shared on its own from the row's list.
sealed class MomentRow(HighlightRow row, CharacterRow character, bool posted, IReadOnlyList<Entry>? run = null,
    IReadOnlyList<MomentRow>? moments = null) : Observable
{
    public HighlightRow Row { get; } = row;
    public CharacterRow Character { get; } = character;
    readonly RunLine line = run is { Count: > 1 } ? MomentRuns.Line(run) : One(row);
    static RunLine One(HighlightRow row)
    {
        var (verb, subject) = HighlightText.AfterName(row.Verb, row.Subject);
        return new(verb, "", subject, "");
    }
    public string Verb => " " + line.Verb;
    // The steps reached before the highest that day ("150, 225, "), then the highest in bold ("300 Alchemy").
    public string Steps => line.Steps;
    public string Subject => line.Subject;
    public bool SubjectBold => line.Steps.Length > 0;
    // After the subject, in the text's color: " 3 times".
    public string Tail => line.Tail;
    // "Rasmus · 1h ago" for a friend's (whose friend it is), "1h ago" for yours.
    public string When => Character.IsFriend
        ? $"{Character.FriendName} · {Format.Ago(Row.Source?.At ?? 0)}"
        : Format.Ago(Row.Source?.At ?? 0);

    // Which moments this row stands for, the same from one sync to the next.
    public string Key { get; } = KeyOf(run ?? []);
    public static string KeyOf(IReadOnlyList<Entry> run) => string.Join('|', run.Select(e => $"{e.Id}~{e.Guid}~{e.Kind}~{e.At}"));
    readonly IReadOnlyList<Entry> run = run ?? [];

    // Shown again after a sync: "5m ago" moves on, and what was posted meanwhile says so.
    public void StillThere(IReadOnlySet<string> sent)
    {
        Raise(nameof(When));
        foreach (var m in Moments ?? []) m.Posted = m.Row.Source is { } e && sent.Contains(e.Id);
        Posted = Character.IsOwn && run.All(e => sent.Contains(e.Id));
        Row.LookForShotAgain();
    }

    bool isPosted = posted;
    public bool Posted { get => isPosted; set => Set(ref isPosted, value); }

    public IReadOnlyList<MomentRow>? Moments { get; } = moments;
    public bool HasMoments => Moments is not null;
    // On hover, a run lists each of its moments with when (a level with its time); else no tooltip.
    public string? MomentsTip { get; } = run is { Count: > 1 } ? string.Join("\n", MomentRuns.Lines(run)) : null;
    // A moment in the list: "Level 6" or "Reached 225 Alchemy", and its time and when under it.
    public string MomentName => Row.Source is { } e ? MomentRuns.Name(e) : "";
    public string MomentDetail => Row.Source is { } e ? MomentRuns.Detail(e) : "";

    // The list of moments to share (Share on your own run opens it).
    bool showMoments;
    public bool ShowMoments { get => showMoments; set => Set(ref showMoments, value); }

    // Loot, mounts and the weekly satchel show the item's icon; every other moment (a level-up, a boss
    // kill, a battleground) the character's portrait, like the addon's Home.
    public bool ShowsPortrait => Row.ItemId == 0;

    // Epic and legendary loot, max level, a hardcore death: the rows that stand out.
    public bool Big => Row.Source is { } e && (e.Kind == "loot" && e.Quality >= 4 || e.MaxLevel || e.Kind is "death" or "makgora" && !e.Lost);
}
