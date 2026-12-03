using MoonSharp.Interpreter;

namespace WoWCharacterTracker.Services;

// Typed reads from the addon's saved Lua tables, shared by SavedVariables, FriendData and the like.
static class Lua
{
    // true/false, or null when the key is missing or not a boolean (the other side's value then counts).
    public static bool? Flag(Table t, string key) => t.Get(key) is { Type: DataType.Boolean } v ? v.Boolean : null;

    // The string at key, or null when it is missing or not a string.
    public static string? Str(Table t, string key) => t.Get(key) is { Type: DataType.String } v ? v.String : null;

    // A table's pairs with string keys (anything else is ignored).
    public static IEnumerable<TablePair> StringPairs(DynValue v) =>
        v.Type == DataType.Table ? v.Table.Pairs.Where(p => p.Key.Type == DataType.String) : [];

    // A table's string-keyed pairs whose values are tables: guid = { ... } maps.
    public static IEnumerable<(string Key, Table Value)> Tables(DynValue v) =>
        StringPairs(v).Where(p => p.Value.Type == DataType.Table).Select(p => (p.Key.String, p.Value.Table));
    public static IEnumerable<(string Key, Table Value)> Tables(Table t) => Tables(DynValue.NewTable(t));

    // The array part's strings, each once, in order: { "a", "b" }.
    public static List<string> StringList(DynValue v) => v.Type != DataType.Table ? [] :
        [.. Enumerable.Range(1, v.Table.Length).Select(i => v.Table.Get(i))
            .Where(x => x.Type == DataType.String).Select(x => x.String).Distinct()];
}
