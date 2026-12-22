using MoonSharp.Interpreter;

namespace WoWCharacterTracker.Tests;

// Events saved with their character details once for many (EventSets.lua): smaller, and the same to the
// addon and the app as events saved whole.
public class EventSetsTests
{
    const string Db = """
        { events = {
          { id = "Player-1-0000000A:level:100", kind = "level", at = 100, level = 9, guid = "Player-1-0000000A", char = "Character A", realm = "Realm", classFile = "MAGE", guild = "Old Guild", talents = "Fire 1", professions = "Mining 10" },
          { id = "Player-1-0000000A:level:200", kind = "level", at = 200, level = 10, guid = "Player-1-0000000A", char = "Character A", realm = "Realm", classFile = "MAGE", guild = "Old Guild", talents = "Fire 2", professions = "Mining 10" },
          { id = "Player-1-0000000A:loot:300", kind = "loot", at = 300, level = 10, guid = "Player-1-0000000A", char = "Character A", realm = "Realm", classFile = "MAGE", guild = "New Guild", talents = "Fire 2", professions = "Mining 10", item = "Item" },
          { id = "Player-1-0000000B:boss:400", kind = "boss", at = 400, level = 60, guid = "Player-1-0000000B", char = "Character B", realm = "Realm", classFile = "ROGUE", hardcore = true },
        } }
        """;

    static (Script Script, Table Ns) Addon(string db)
    {
        var script = new Script();
        var ns = new Table(script);
        script.Globals["ns"] = ns;
        script.DoString("WoWCharacterTrackerDB = " + db);
        script.Call(script.LoadString(File.ReadAllText(AddonLuaTests.AddonFile("EventSets.lua"))), "WoWCharacterTracker", ns);
        return (script, ns);
    }

    // The table as the game writes it: an own field only, never what's read through a metatable.
    static string Saved(DynValue v) => v.Type switch
    {
        DataType.Table => "{" + string.Concat(v.Table.Pairs.Where(p => !p.Value.IsNil()).Select(p => $"[{Saved(p.Key)}]={Saved(p.Value)},")) + "}",
        DataType.String => "\"" + v.String.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"",
        _ => v.ToPrintString(),
    };

    static string Logout(string db, bool pack)
    {
        var (script, _) = Addon(db);
        script.DoString($"ns.linkEvents(WoWCharacterTrackerDB) ns.packEvents(WoWCharacterTrackerDB, {(pack ? "true" : "false")})");
        return Saved(script.Globals.Get("WoWCharacterTrackerDB"));
    }

    static List<Entry> App(string db)
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, "WoWCharacterTrackerDB = " + db);
            return SavedVariables.Read(file).Events;
        }
        finally { File.Delete(file); }
    }

    // (An entry can point to itself, which is left out.)
    static string Text(IEnumerable<Entry> events) => System.Text.Json.JsonSerializer.Serialize(events,
        new System.Text.Json.JsonSerializerOptions { ReferenceHandler = System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles });

    [Fact]
    public void The_app_reads_the_same_events_either_way()
    {
        var packed = Logout(Db, pack: true);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(packed, "Old Guild"));
        Assert.Equal(Text(App(Db)), Text(App(packed)));
        Assert.True(App(packed)[3].Hardcore);
        // Again at the next logout, and back to whole ones.
        Assert.Equal(Text(App(Db)), Text(App(Logout(packed, pack: true))));
        var whole = Logout(packed, pack: false);
        Assert.DoesNotContain("Set\"]", whole);
        Assert.Equal(Text(App(Db)), Text(App(whole)));
    }

    [Fact]
    public void The_addon_reads_the_details_of_a_linked_event()
    {
        var (script, _) = Addon(Logout(Db, pack: true));
        script.DoString("ns.linkEvents(WoWCharacterTrackerDB) e = WoWCharacterTrackerDB.events");
        Assert.Equal("Old Guild", script.DoString("return e[2].guild").String);
        Assert.Equal("New Guild", script.DoString("return e[3].guild").String);
        Assert.Equal("Fire 2", script.DoString("return e[3].talents").String);
        Assert.True(script.DoString("return e[4].talents == nil and e[4].hardcore == true and e[4].char == 'Character B'").Boolean);
    }

    // An event of a removed character takes its details with it.
    [Fact]
    public void Details_nothing_uses_are_dropped()
    {
        var (script, _) = Addon(Logout(Db, pack: true));
        script.DoString("ns.linkEvents(WoWCharacterTrackerDB) table.remove(WoWCharacterTrackerDB.events) ns.packEvents(WoWCharacterTrackerDB, true)");
        Assert.DoesNotContain("Character B", Saved(script.Globals.Get("WoWCharacterTrackerDB").Table.Get("eventSets")));
        script.DoString("WoWCharacterTrackerDB.events = {} ns.packEvents(WoWCharacterTrackerDB, true)");
        Assert.True(script.DoString("return WoWCharacterTrackerDB.eventSets == nil").Boolean);
    }
}
