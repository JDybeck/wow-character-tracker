using System.Collections.ObjectModel;

namespace WoWCharacterTracker.ViewModels;

// The rows of one list of characters (yours, or one friend's) from one read of the game's data to the
// next (CharacterRow.Build). A character the read says nothing new about keeps its row untouched, and one
// that did something gets its new values in the same row: what's open, typed in or scrolled to stays,
// and a level-up on one character isn't work for the other forty.
sealed class CharacterRows
{
    // Everything a row is made from.
    internal sealed record Source(List<Snapshot> Snapshots, List<Entry> Events, Inventory? Inventory, IReadOnlyDictionary<int, long> XpTable)
    {
        // By content: after a /reload everything is read again, and most of it is the same.
        public bool Same(Source other) => Snapshots.SequenceEqual(other.Snapshots) && Events.SequenceEqual(other.Events)
            && (ReferenceEquals(Inventory, other.Inventory) || Inventory is { } mine && other.Inventory is { } its && mine.SameAs(its))
            && (ReferenceEquals(XpTable, other.XpTable)
                || XpTable.Count == other.XpTable.Count && XpTable.All(x => other.XpTable.TryGetValue(x.Key, out var xp) && xp == x.Value));
    }

    Dictionary<string, (Source From, CharacterRow Row)> kept = [];
    Dictionary<string, (Source From, CharacterRow Row)> now = [];

    // The character's row: the one from before when there is one, else a new one. make: a row from this source.
    internal CharacterRow Row(string guid, Source from, Func<CharacterRow> make)
    {
        if (!kept.TryGetValue(guid, out var old))
        {
            var row = make();
            now[guid] = (from, row);
            return row;
        }
        if (old.From.Same(from)) old.Row.TimePassed();
        else old.Row.TakeFrom(make());
        now[guid] = (from, old.Row);
        return old.Row;
    }

    // All characters are in: the ones that weren't are gone.
    internal void Done() => (kept, now) = (now, []);

    // The next build makes every row anew.
    public void Forget() => kept = [];
}

static class ListSync
{
    // Makes the list these items by touching only what differs, so the rest of the page isn't built
    // again. Nothing in common: one reset instead of a change per item.
    public static void Become<T>(this ObservableCollection<T> list, IReadOnlyList<T> items) where T : class
    {
        if (list.SequenceEqual(items)) return;
        var wanted = items.ToHashSet();
        if (!list.Any(wanted.Contains))
        {
            list.Clear();
            foreach (var item in items) list.Add(item);
            return;
        }
        for (var i = list.Count - 1; i >= 0; i--)
            if (!wanted.Contains(list[i])) list.RemoveAt(i);
        for (var i = 0; i < items.Count; i++)
        {
            if (i < list.Count && list[i].Equals(items[i])) continue;
            var from = -1;
            for (var j = i + 1; j < list.Count && from < 0; j++) if (list[j].Equals(items[i])) from = j;
            if (from > 0) list.Move(from, i); else list.Insert(i, items[i]);
        }
        while (list.Count > items.Count) list.RemoveAt(list.Count - 1);
    }
}
