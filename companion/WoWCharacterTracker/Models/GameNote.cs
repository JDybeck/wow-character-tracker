namespace WoWCharacterTracker.Models;

// A character's note and when it was last written (unix seconds). It's written in the app (the
// Notes tab) or in game (Edit in the /wct note box), and the newer one wins on both sides.
// Text is plain: "|" stays "|" (the addon's "||" is undone when the saved file is read).
record GameNote(string Guid, string Text, long At);

// A Battle.net friend's nickname (by BattleTag) and when it was set, the same way: in the app (the
// Friends page's sharing settings) or in game (the friend's sharing panel, /wct friends name). An
// empty name is a cleared one.
record GameNickname(string Tag, string Name, long At);

// The Friends page's order (BattleTags, first is top left), dragged in the app or in game; the
// newer one wins on both sides.
record GameFriendOrder(List<string> Tags, long At);

// Your own main and pinned characters on one game (by GUID), picked in the app or in game; the
// newer pick wins on both sides. The main leads your lists and goes to friends with every character
// you share (FriendData.lua `main`), pinned ones come right after it in your own lists. Main "" is none.
record GameOwnPicks(string Main, List<string> Pinned, long At);

// A group's code a guild member's addon sent in game (GuildSetup.lua), waiting for a yes in the app:
// the code, what they called the group, who sent it, in which guild and when.
record GameGroupCode(string Code, string Name, string From, string Guild, long At);
