using MoonSharp.Interpreter;

namespace WoWCharacterTracker.Tests;

// SavedLua reads a saved file as plain data. It has to give what running the file as Lua gives, and
// hand anything else over to that (null).
public class SavedLuaTests
{
    // As the game writes one, with the odd values it can hold.
    const string Saved = """

        WoWCharacterTrackerDB = {
        	["events"] = {
        		{
        			["kind"] = "loot",
        			["char"] = "Character A",
        			["at"] = 1792101300,
        			["shot"] = true,
        			["text"] = "a \"quoted\" name\\path\nnext line\tand a tab\r",
        			["quality"] = -1,
        			["x"] = 0.4312,
        			["small"] = 1.5e-05,
        			["big"] = 1e+20,
        			["bytes"] = "S\195\182ren \7 \0651",
        		}, -- [1]
        		{
        			["kind"] = "level",
        			["char"] = "Character A",
        			["none"] = false,
        		}, -- [2]
        	},
        	["bags"] = {
        		[0] = "backpack",
        		[-1] = "bank",
        		[19019] = 2,
        	},
        	["holes"] = {
        		"first", -- [1]
        		nil, -- [2]
        		"third", -- [3]
        	},
        	["empty"] = {
        	},
        	plain = "a name without brackets",
        }
        WoWCharacterTrackerOther = nil
        """;

    // Every value with its path, so two tables compare whatever the order of their fields.
    static SortedDictionary<string, string> Flat(Table table)
    {
        var all = new SortedDictionary<string, string>(StringComparer.Ordinal);
        void Add(string path, DynValue v)
        {
            if (v.Type != DataType.Table) { all[path] = $"{v.Type} {v.ToPrintString()}"; return; }
            all[path] = "table";
            foreach (var p in v.Table.Pairs) Add($"{path}/{p.Key.Type}:{p.Key.ToPrintString()}", p.Value);
        }
        Add("", table.Get("WoWCharacterTrackerDB"));
        return all;
    }

    [Fact]
    public void A_saved_file_reads_as_running_it_does()
    {
        var read = SavedLua.TryRead(Saved);
        Assert.NotNull(read);
        Assert.Equal(Flat(SavedVariables.Run(Saved)), Flat(read));
        Assert.Equal(Flat(SavedVariables.Run(Saved.ReplaceLineEndings("\r\n"))), Flat(SavedLua.TryRead(Saved.ReplaceLineEndings("\r\n"))!));

        var db = read.Get("WoWCharacterTrackerDB").Table;
        var loot = db.Get("events").Table.Get(1).Table;
        Assert.Equal("a \"quoted\" name\\path\nnext line\tand a tab\r", loot.Get("text").String);
        Assert.Equal(-1, loot.Get("quality").Number);
        Assert.Equal("bank", db.Get("bags").Table.Get(DynValue.NewNumber(-1)).String);
        Assert.Equal("third", db.Get("holes").Table.Get(3).String);
    }

    [Theory]
    [InlineData("")]
    [InlineData("-- only a comment")]
    public void An_empty_file_has_nothing_in_it(string text) => Assert.Empty(SavedLua.TryRead(text)!.Pairs);

    // Still being written, or not only data: run as Lua instead, which throws or knows better.
    [Theory]
    [InlineData("A = { [\"events\"] = { 1, 2")]
    [InlineData("A = { [\"text\"] = \"cut sho")]
    [InlineData("A = ")]
    [InlineData("A = 1 + 1")]
    [InlineData("A = { 1 2 }")]
    [InlineData("A = print")]
    [InlineData("local A = 1")]
    [InlineData("A = [[long]]")]
    [InlineData("--[[ block ]] A = 1")]
    [InlineData("A = { [nil] = 1 }")]
    [InlineData("A = \"\\x41\"")]
    [InlineData("A = 0x10")]
    public void Anything_else_is_left_to_Lua(string text) => Assert.Null(SavedLua.TryRead(text));

    [Fact]
    public void Tables_nested_without_end_are_left_to_Lua() =>
        Assert.Null(SavedLua.TryRead("A = " + new string('{', 100_000)));

    [Fact]
    public void A_file_with_more_than_data_in_it_is_still_read()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, "WoWCharacterTrackerDB = { events = { { id = \"a\" .. \"b\", kind = \"level\", char = \"Character A\", level = 2 + 3, at = 1792101300 } } }");
            Assert.Equal(5, Assert.Single(SavedVariables.Read(file).Events).Level);
        }
        finally { File.Delete(file); }
    }
}
