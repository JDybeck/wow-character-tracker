# WoW Character Tracker: the full guide

Everything the app and the addon do, page by page. New here? The [README](../README.md) has the short version: what it is and how to get going.

## Contents

- [Getting started](#getting-started)
- [Sharing](#sharing): what gets posted and where, [Discord webhooks](#discord-webhooks), [Groups](#groups) for guilds and friends, [Followed items](#followed-items)
- [Your character's picture](#your-characters-picture)
- [In game](#in-game): [the addon window](#the-addon-window), [the addon without the app](#the-addon-without-the-app), [sharing with Battle.net friends](#sharing-with-battlenet-friends)
- [The app](#the-app): [Home](#home-1), [Characters](#characters-1), [Items](#items), [Professions](#professions), [Friends](#friends-1), [Stats](#stats), [Settings](#settings-1), [Looks](#looks), [Updates](#updates), [Manage data](#manage-data), [Uninstall](#uninstall)
- [Streaming](#streaming)
- [Making a Discord webhook](#making-a-discord-webhook)
- [In-game commands](#in-game-commands)
- [How it works](#how-it-works)
- [Ideas and plans](#ideas-and-plans)
- [Notes and limits](#notes-and-limits)

## Getting started

1. Download `WoWCharacterTracker.exe` (about 58 MB) from the [Releases page](https://github.com/JDybeck/wow-character-tracker/releases/latest). Nothing else to install. (Already have the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)? `WoWCharacterTracker-lite.exe` is the same app at about 6 MB. Settings can switch between the two later.) On its first start it adds itself to your Start menu, so you can find it later by typing "WoW Character Tracker" in Windows search. Windows might show a SmartScreen warning since the exe isn't signed, click **More info** and then **Run anyway**.

   Developers can build it themselves instead: run `build.cmd` (needs the [.NET 10 SDK](https://dotnet.microsoft.com/download)), it lands in `dist\`.
2. Double-click `WoWCharacterTracker.exe`. **Help me set it up** opens by itself and walks through it in six short steps (you can skip any of the setup ones, and the **?** menu at the top brings it back):
   - **Your games**: each game's folder, found automatically, with the game version it found so you can see it picked the right one. Click **Change** to pick another folder, or untick **Track** for a game you don't play. Forever's folder is `_forever_`. If the app is still on the beta's `_classic_beta_`, a warning shows on every tab until you click **Browse** and pick `_forever_` (when `_forever_` is installed next to it, the app also moves over by itself the next time it starts).
   - **The addon**: click **Install** once to put the addon in that game's AddOns folder. After that the app keeps it up to date on its own, including the interface number after patches. If the game was running, restart it once so it finds the addon.
   - **Where should your moments go?**: click **Add** and paste a [Discord webhook](#making-a-discord-webhook). It's checked with Discord before saving, and **Send test** shows you a sample post. If your guild or friends gave you a code, click **Join a group** instead (see [Groups](#groups), new and still being tested). No Discord? Skip it.
   - **How much gets shared**: Quiet, Normal or Everything (see [Sharing](#sharing)).
   - **In the game**: what to expect at your next login, and what to try first.
   - **You're all set**: where things are in the app.

   <img src="images/setup-helper.png" alt="Help me set it up, on the In the game step" width="640">
3. That's it. With **Open with World of Warcraft** on (the default), the app waits in the system tray and opens when you start WoW. When you close WoW it goes back to the tray, and it keeps tracking the whole time. Closing the window also sends it to the tray; right-click the tray icon to quit. Untick it in Settings (the gear at the top) to use it as a normal app instead.
4. In game, type `/wct test`. The console in the app (the bottom icon on the right edge) should say instant posting works within a few seconds. Then open the addon's own window with `/wct` or the WCT button on the minimap. The addon reminds you of `/wct help` when you log in, and **In game commands** in the app's **?** menu lists every command.
5. Each time you log in, your character shows on screen for a split second. That's the app taking [its picture](#your-characters-picture); you pick the style, the pose and how often.

### On Linux (community tested)

The app is made for Windows, but players run it on Linux through Steam's Proton. It isn't tested here, so expect some rough edges in the window. What has worked, from [this write-up](https://github.com/JDybeck/wow-character-tracker/discussions/98) (WoW installed with Faugus, Proton 10):

1. In Steam, **Add a Game** > **Add a Non-Steam Game...** and pick `WoWCharacterTracker.exe`.
2. Right-click it in your library > **Properties** > **Compatibility**, tick **Force the use of a specific Steam Play compatibility tool** and pick **Proton 10.0** (or newer).
3. Start it from Steam. When the app asks for your game folders, go to the `Z:` drive (your Linux file system) and pick the WoW folder inside your Wine or Faugus prefix, like `~/Faugus/battlenet/drive_c/Program Files (x86)/World of Warcraft/_forever_/`.

From there the setup is the same as above. Found a better setup? Add it to the discussion.

## Sharing

Each game has a **Sharing** page: who hears about your moments, and which moments.

- **At the top**, a card each for **Discord**, **Party / raid chat** and the **Stream overlay**, saying whether it's **On** or **Off**. You turn them on and off on the rail at the right edge of the window, under **Share to**, where each says **on**, **off** or **set up** (when something is missing). Off for Discord pauses this game's posts without forgetting your webhooks; what happens meanwhile isn't posted later. **Webhooks** under Discord (see [Discord webhooks](#discord-webhooks) and [Groups](#groups)) and **Overlay** under the stream (see [Streaming](#streaming)) open their settings right under the row, one at a time.
- **How much gets shared**: **Quiet** (every 10th level, max level, epic loot and followed items), **Normal** (what a new player starts with: the game's defaults) or **Everything** (every moment and every level, with screenshots). Change anything below and it says **Custom**; picking a preset over custom choices asks first. The preset and the whole table (apart from stream alerts) can be changed in game too, on the addon window's Sharing tab; the newest change wins.
- **Customize**: one table, a row per moment and a box per place: **Discord**, **Screenshot** (the addon takes one in game a moment after it happens, and it's attached to the post), **Guild**, **Group**, **Ask first** and **Stream** (the big alert on the overlay, shared by both games). Hover a row for its **Test** button, which posts a sample using the selected character. A dash means that place doesn't do that moment.

  ![The Sharing page: the places at the top, the presets and the Customize table](images/sharing.png)
- **Advanced**: the level rule numbers, Mythic+ and profession steps, the filters (rares Bind on Equip only, end bosses first kill only, the group regex), **Name in posts** on Forever, the **Weekly recap**, the screenshot options, [your character's picture](#your-characters-picture), how long the ask box stays and settings codes.
- **Weekly recap** (off to start with): once a week one post to the game's webhooks with what each of your characters did that week, busiest first: "Levelled from 41 to 48 in 1d 2h", new epics and mounts by name, bosses killed, Mythic+ runs, profession skill reached, achievements, quests, gathering, item level, gold spent and made (each on its own, so a mount bought on a week that also made gold still shows its full price; gold mailed between your own characters is neither), duel and battleground wins, and deaths. Only your own characters, no comparing with friends (that's what Stats is for). Pick the day and hour (your time, Sunday 20:00 to start with); **Post now** sends the last seven days right away. Turning it on or moving the day or hour starts from the next time, so it doesn't post the minute you tick it. If the app is closed at that time it posts when it opens, for the week up to the planned time, but not more than two days late. Paused Discord skips it, and a week where nothing happened has no post. It isn't part of settings codes.

The moments:

- **General**
  - **Level-ups**: up to a level of your choice, post every few levels, then every level after that. Forever starts at every 5 levels up to 30, then every level. **Max level** has its own switch: on, it's posted with extra flair even when the level rule would skip it.
  - **Loot**: rare (blue) and epic (purple) items, separately. Legendary items are always posted, with extra flair. **Rares: Bind on Equip only** (on by default) posts just the rares that bind when equipped, the world drops people farm and trade, and skips the dungeon blues that bind when picked up. Every rare still shows in the app's highlights. Rare and epic crafting materials (trade goods and reagents, such as a Nexus Crystal) are never a moment: not posted, not shown, not shared with friends, unless you follow the item. The post shows the item like its Wowhead tooltip, as a picture: icon, name in its quality color, item level, damage and speed, stats, green Equip lines and the sell price.
  - **Followed items**: anything on your Followed list, whatever its quality and whatever the loot options say (see below).
  - **New mounts**: bought from a vendor or learned, class mounts included (the warlock's Felsteed and Dreadsteed, the paladin's Warhorse and Charger, and the undead paladin's on Forever).
  - **Profession milestones**: when a main profession's skill climbs past one of your steps (on Forever 75, 150, 225 and 300 by default, the Classic rank caps; on Retail 100, the max of each expansion's skill). Going from 140 to 151 Mining posts "reached 150 Mining"; a jump past several steps posts the highest one. Each step posts once per character and profession.
  - **Legacy achievements** (Forever): the first time your account earns one, like Conqueror of the Lair, Master Spelunker, a PvP rank or a battleground reputation. The class level ones (Novice Warrior) and the profession ones (Journeyman Alchemist) aren't posted, since level-ups and profession milestones cover those. On by default, and the row starts with your profession milestones' choices.
  - **Reputation milestones**: when a faction reaches Exalted, like "Reached Exalted with Argent Dawn!". Pick a lower standing under Advanced (**Reputation from**: Friendly, Honored, Revered or Exalted) and each standing from there up posts, once per character and faction. On Retail a renown faction posts when it reaches its top renown; warband reputations post once for the account, on the character that got there. Like profession milestones, standing from before the addon counts as already reached, so nothing old posts. On by default, and the row starts with your profession milestones' choices.
  - **Weekly satchel** (Forever): opening the Undermine Satchel from Booty Bay's weekly In Demand quest (Pix Xizzix). The post says what came out, what a vendor pays for it and which week's quest it was, like "Opened my weekly Undermine Satchel: [Gold Ring], sells for 100g!", with any materials that came along. Turn the quest in with the addon running so the post can name the quest; a satchel opened later, even after logging out, still posts. On by default, and the row starts with your legacy achievements' choices.
- **PvE**
  - **Mythic+ runs** (Retail, in place of end boss kills): a finished key, with the dungeon, the time, how far the key goes up (or that it went over time), your new Mythic+ rating and the group. Set the lowest key level that gets a post (**From key level**, 10 by default; 2 posts every key) and tick **Timed only** to skip keys that went over the timer. Every run still shows in the app's highlights.
  - **Boss kills** (Forever): the last boss of a dungeon and every boss of a raid, with the group. A raid also gets one summary post when it ends (you leave, or 15 minutes after its last boss): the time, every boss killed, the raid's size and the loot, so bosses that **First kill only** keeps back still show there, with the last such boss's screenshot. On by default, only each character's first kill of a boss is posted (turn off **First kill only** to post every kill). You can skip the post when someone in the group matches a regex, for friends who run the tracker too, so the same kill isn't posted twice.
  - **Dungeon runs** (Forever, off by default): one post per 5-player dungeon run instead of a post per boss and item. It lists how long the run took, every boss killed, the group with role icons (tank and healer first; the role comes from the group finder or a role check, else from the talents for you and the class for the others) and the rare and better loot everyone got, with Wowhead links. The run's loot doesn't post on its own, legendaries and followed items still do. The end boss isn't posted on its own either: the run's post, a few minutes later, has it, with the kill's screenshot. To get both posts, untick **End boss in the dungeon run's post** under Advanced (or on the addon's Sharing tab). After the end boss the run goes on while you stay inside, so bosses you kill after it (like the Avatar of Hakkar in Sunken Temple) are in the same post. It ends when you leave, after 15 minutes inside with no new boss or loot, or when you log out inside a few minutes after the last kill. Die after the end boss and run back, and it's still the same run. Leave without the end boss and it ends 15 minutes later, so a corpse run or a summon back in stays the same run. A run without the end boss is only posted when someone got loot. The group's skip regex works here too.
  - **Hardcore deaths**: what killed the character, total played and the gold they had on them.
  - **Deaths** and **PvP deaths**: any death of a character that isn't hardcore, with what killed it and where, and a screenshot of the moment. PvP deaths (another player got the killing blow, or you died in a battleground or arena) have their own row, so you can post one without the other. Both are off by default, also in **Everything**: dying is common, so give them a channel of their own (see [Discord webhooks](#discord-webhooks)). While both are off the addon doesn't record these deaths at all.
  - **Mythic+ rating** (Retail): when your rating climbs past one of your steps (2000, 2500, 3000, 3500 and 4000 by default). Going from 2800 to 3000 with a finished key posts; going from 3000 to 3200 doesn't, and neither does logging in with a rating you already had. Each step posts once per season.
- **PvP**
  - **Duels won**: who you beat, or who ran away.
  - **Mak'gora won** (Forever): the hardcore duel to the death.
  - **Battleground wins**: which battleground your team won. Off by default. Losses only show in the app.
  - **PvP rating** (Retail): the same for each rated bracket (2v2, 3v3, Rated Battlegrounds, Solo Shuffle, Blitz), with 1800, 2100, 2400 and 2700 as the default steps.

Screenshot and chat settings reach the game on your next `/reload` or login; while the game runs, a banner at the top reminds you until it has loaded them. Under Advanced:

- **Attach screenshots to Discord posts** (on): off keeps them in your Screenshots folder only.
- **Keep every event screenshot** (on): every picture the addon takes of a moment, posted or not, is moved to `Screenshots\WoW Character Tracker\<character>` in the game folder, named by date and what happened (`2026-12-03 21.07.05 Aldric killed Hogger.jpg`). A boss kill and the loot that shared its picture each get a name for it (a hard link, so no extra space). It happens about a minute and a half after the moment, since a picture can come late. **Open in Explorer** opens the folder and says how much is kept. On Home and in a character's highlights, a moment with a kept picture has **Show screenshot** (on hover), which opens it in Windows' picture viewer. Off: pictures stay in the game's Screenshots folder, and those of moments that weren't posted are deleted, like before.
- **Keep them** (Forever, 1 month, 3 months, 1 year) and **At most** (No limit, 1, 5 or 20 GB): the cleanup, checked hourly while the app runs. Older pictures go, then the oldest until the folder is under the size. It only ever touches the kept folder, never your own screenshots. The defaults keep everything, so the folder grows with every screenshot (a few hundred KB to a few MB each).
- **Hide chat in screenshots** and **Hide the whole interface in screenshots** (like Alt+Z): hidden for the split second of the shot, then right back.
- **Name in posts** (Forever): full name (Liora Fernsong), first name or surname.
- **Copy settings** puts the whole page on your clipboard as a short code (it starts with `WCT1:`) to share with friends, and **Paste settings** applies a code someone shared to the game tab you're on. Webhooks and folders are never part of it (to share a webhook too, see [Groups](#groups)).

Posts are sent as Character Tracker, with its logo, so they're easy to spot; the character's own picture is in the post (the same one the app shows). Item and mount names link to Wowhead, and professions get an emoji.

A level-up post, with the screenshot the addon took in game:

<img src="images/level-up-post.png" alt="A level-up post in Discord with an in-game screenshot" width="500">

### Discord webhooks

Under **Webhooks** on Sharing, add as many webhooks as you like ([how to make one](#making-a-discord-webhook)). Click one to turn it on or off for the game tab you're on; posts go to every webhook that's on.

The gear opens a webhook's options: which games it posts for, on Forever which rulesets (so a hardcore channel only gets hardcore characters), which character tags (none picked means every character), and which **moments** it posts (none picked means all of them).

Moments make a channel just for deaths, loot or milestones: pick them one by one, or click a preset (**All**, **Deaths**, **Loot**, **Milestones**, **Dungeons**, **PvP**). The weekly recap is one of the choices too. A moment still has to be on in the Sharing table to be posted anywhere. Click the pencil to rename a webhook, like "#leveling / My Guild". Hover a webhook to see its masked link.

<img src="images/webhook-options.png" alt="Webhooks under the Discord switch, one with its options open: games and Forever rulesets" width="640">

### Groups

Under **Webhooks** on Sharing: set your guild or friends up to post to one channel with a single code.

> **New and still being tested.** Sharing a group, offering it in the game and posting for guild members without the app might not work fully as intended yet, so feedback is much appreciated: **Give feedback** there opens the Discussions page.

- **Share as a group**, in a webhook's options: give the group a name, pick what it posts for the game tab you're on and, if you want, keep it to characters in your guild. **Copy group code** copies a code that starts with `WCTG1:`. The webhook's link is in it, so anyone who has the code can post to that channel: give it out in private. If it gets out, delete the webhook in Discord, add a new one and share its code.
- **Join a group**, at the top: paste the code. You see what it posts and for which characters before anything changes, and you can leave moments out. Moments that are off for you are turned on for the group only, so your other webhooks post what they did before. Your screenshot choices stay yours. The Sharing table marks these moments "only for your group"; turning one off and on again there makes it post everywhere.
- **In the game**: **Offer in game**, beside Copy group code, lets members of your guild ask for it without a code to paste. After your next `/reload`, they open the addon's window (`/wct`), **Sharing**, **Guild**, and click **Ask to join**. The guild only sees that you offer a setup. The code, with the webhook's link in it, goes as a hidden message to the member who asked, and any guild member can ask, while you're online. After their `/reload` the app says who sent it: **Look at it** opens the same form as a pasted code, and nothing changes before **Join**. **Get again** in the game fetches it anew after you changed something and clicked **Update the offer**.
- **Members without the app**: tick **Post for guild members without the app** in the webhook's options (only for a guild's webhook: a group kept to your guild's characters that you offer in game or have joined). Their moments go to that webhook and no other. A member who only has the addon ticks **Let my guild post my highlights** in the addon's window, under **Sharing**, **Guild**. Their new moments then go, as hidden messages, to one online member who has it ticked, and that member's app posts them after their next `/reload` or logout, so a post can come a good while later. The group's own list of moments decides which, there's no screenshot, and **First kill only** goes by what that member handed over in the last two weeks. Dungeon run posts and normal deaths still need the app, since the addon alone doesn't record them.
  - **Never twice**: a moment is given to one helper and stays theirs. If they log off before it arrived, it waits for them instead of going to someone else, and is dropped after a week. When it isn't certain, like after the game crashed, it isn't posted at all. So one that found no helper before the member logged out can be lost too.
  - The Guild view shows who you post for, with **Block** to take nothing more from someone. With the webhook off or Discord paused, your addon takes nothing after your next `/reload`, and what it already took waits.
- The bin on a group's row leaves it, and what it turned on for you goes off again. A new code from the same group takes the old one's place. A character that leaves the guild stops posting to a guild-only group once the game has saved it (a `/reload` or logout).

### Followed items

**Followed** (on the Characters tab, the switch at the right) is your own wish list or BiS list, kept per game. Search by name (it asks Wowhead as you type), or paste an item's Wowhead address or id, and click **Follow**. On Forever the search also shows Classic's items, since Wowhead's Forever database isn't complete yet. Wowhead's search gives about ten results of all kinds, so be specific. The list is sorted into **Weapons**, **Armor**, **Jewelry and trinkets**, **Mounts** and **Other**.

On Forever you can also switch on ready-made lists (both off by default): **Exceedingly rare and fun items** has famous drops and fun finds like Deathcharger's Reins, Teebu's Blazing Longsword and Baby Crocolisk, and **Leveling legends** has the items people remember from leveling, like Cruel Barb, Ravager and the Whirlwind Axe. Legendary gear isn't on them, since that's always posted. Legendary materials that can't be worn, like Elementium Bar, aren't posted unless you follow them.

**Copy list** puts the items you added yourself on the clipboard as a code to share, and **Paste list** adds the items from a code to your list. What you already follow stays. A code only works on the game it was made for, since items differ between games.

When a character gets a followed item, by looting, buying, crafting or as a quest reward, you can get:

- a **Discord post** (on by default),
- an **ITEM FOUND!** alert on the stream overlay (on by default),
- a line in **group chat** (off by default; it needs Party / raid chat on).

All three are the **Followed items** row on Sharing. Each chat has its own column there, so the guild can hear about hardcore deaths while the group only hears about boss kills.

Each item gets one post, one alert and one chat line, also when it's an epic that would post anyway. Rare and better items work the moment you follow them. Below rare, and for the chat line, the game needs the list first: type `/reload`. Items that come by mail, trade or the auction house aren't noticed, since the game doesn't announce them as loot.

## Your character's picture

The app shows a picture of each of your characters, and so do your Discord posts and the addon's window. The addon takes it in game: right after the loading screen when you log in, out of combat, your character shows on screen for a split second and the app cuts the picture out of a screenshot. The screenshot itself is deleted.

Everything about it is on the **Picture** tab of the addon's window (`/wct frame`), just above Settings. The style is also in the app, under Sharing, Advanced, **Your picture**.

- **Style**:
  - **No background** (what you start with): just your character, cut out.
  - **Ultra HD**: the same with twice the pixels, 480 px or more.
  - **Max HD**: as big as your screen allows, about 625 px at 1080p and 830 at 1440p. The flash covers most of the screen.
  - **Round**: the game's round portrait.
  - **Armory**: Blizzard's armory picture. Nothing shows in game, but it can be days old, and new characters may have none.
- **Framing** (all but Round and Armory), saved per character: on the live preview, drag to move, scroll to zoom and right-drag to turn and tilt, or use **How close**, **Pose**, **Turn** and **Tilt**. Pick an **Animation** to pose in, and whether the weapons are **Sheathed**, **Melee** or **Ranged**. **Default** puts it all back, also when your character isn't seen.
- **New picture**: every login, daily, weekly, monthly or never, for this character or the **Same for all characters**. **Take a new picture now** takes one right away, and so does `/wct picture`. After you change the style, the next login takes a new one even when it isn't due (not with never).
- **Hide the interface while your picture is taken** (on): so no frames, chat or other addons end up on it.
- **Countdown** (off): 3, 5 or 10 seconds in the middle of the screen before a picture, with a **Not now** button. A skipped login picture is taken at the next login.
- **Use standard for Home**: the addon's Home tab shows your character live, close up and facing you, instead of with your framing. **Home animation** picks what it does there.

On a style other than Ultra HD or Max HD, a chat line says once a day at most that sharper ones exist, with a link that opens the tab and one that stops the reminder. `/wct picture help` lists the styles, and `/wct picture ultra` (or `nobg`, `max`, `round`, `armory`) switches.

In the app, click the picture in an open character's row to see it full size, or use **Save picture** on its Overview. **Standard** there shows the game's standard picture instead, for that character. Friends' characters show their armory picture, where **HD** and **SD** pick the new or old character models. The picture files are under Settings, **Manage data**, one PNG per character.

## In game

What the addon does in game besides posting to Discord. The chat lines and the ask box are on **Sharing**; the rest is under **In game** on the app's **Settings** page (the gear), and in the addon window.

- **A /reload line in chat, now and then**: when your bags or gear changed since the last save, one line in chat says a `/reload` would show them in the app: on a flight path (you keep flying), after the bank, mailbox, a vendor or the auction house, or when you leave a dungeon. It's only for the app and never needed (the app also catches up when you log out), so it says so at most once every 4 hours, and there's no setting for it.
- **Tell your group**: guild chat is switched off for now, while we find out why the game blocks it (even from a click). The addon writes one line in party (or raid) chat, as you, when something happens: level-ups ("Ding! Level 23. 22 to 23 took 41m 12s."), max level, end boss kills (Mythic+ runs on Retail, from the same lowest key level as the posts: "Timed +12 Ara-Kara, City of Echoes (+2)!"), epic and legendary loot as a clickable item link, new mounts, duel, Mak'gora and battleground wins, profession milestones ("Reached 150 Mining!"), rating steps (Retail) and hardcore deaths. Sharing's table has a column per chat, and hovering a box shows a sample of its line, so you can pick which before turning a chat on. Messages wait until you're out of combat, go out at most one every 2 seconds and 8 a minute (the rest wait their turn), and boss kills don't list the group. On WoW Forever the game only lets addons write in guild chat when you click something, so guild lines come up in the ask box with **Send** and **Skip** (one box with **Both**, **Guild** and **Discord** when the moment is offered for Discord too), and go away by themselves like the Discord ones. Off until you tick Guild chat or Party / raid chat.
- **Ask before a highlight goes unposted** (Sharing's **Ask first** column): when Discord doesn't post a boss kill or a piece of rare or epic gear, a small box in game offers to: **Post** or **Skip**. It covers every boss, not only the last one of a dungeon or raid, waits until you're out of combat and goes away by itself after 10 seconds (Skip counts them down; pick 5 to 60 seconds under Sharing, Advanced, or on the addon window's Sharing tab). Drag it where you want it. Needs a webhook on the tab. On by default on Forever, off on Retail. What you post this way doesn't count as a second kill or a second drop, and has no screenshot, since the moment has passed.
- **Instant posting**: the corner the small data grid is flashed in (top left, top right, bottom left or bottom right), and whether its small label shows.
- **Saved history**: every level-up, boss kill, mount and death is always kept. Loot, duels, battlegrounds and Mythic+ runs pile up fast, so by default the addon keeps the newest 300 of each per character, which keeps `/reload`, logout and the app quick. Tick **Keep all history** to never trim anything (duel and battleground records then count every fight since the start).
- **Advanced combat logging**: turns on the game's own Advanced Combat Logging setting (more detail in the combat log file, for log tools), set by the addon at your next login or `/reload`. Unticking turns it off again.
- **Character notes in game**: `/wct note` shows this character's note in a box on screen, the same note as the app's Notes tab. Click **Edit** in the box to change it right there. The newest edit wins: the game takes the app's changes on `/reload`, and the app takes the game's when you `/reload` or log out. Drag the box where you want it, then **Lock** it (`/wct note lock`) so your clicks go through to the game. `/wct note unlock` moves it again, and `/wct note reset` puts it back in the middle of the screen. Its buttons only show while your mouse is over the box, unless you turn that off.
- **Item tooltips in chat**: hover an item link in chat for its tooltip, no click needed.

### The addon window

`/wct`, or click the WCT button on the minimap (drag it around the edge to move it; the Settings tab can hide it). It has six tabs: Home, Characters, Friends, Sharing, Picture and Settings. Esc closes it, and it opens in combat too. Drag the grip at the bottom right to make it bigger; it keeps its size, and it fades a little while your mouse is somewhere else.

What you change there applies right away, reaches the app on your next `/reload` or logout, and the newest change wins, like notes. Webhooks, stream alerts, the other screenshot options and Advanced combat logging stay in the app.

The version beside the title says when a newer app is out or a friend's addon is newer than yours; **Check** beside it asks your friends' addons (they see nothing).

#### Home

What `/wct` opens: the character you're playing, like the app's Home page. Portrait, level, race and class, zone, the last level's time and your average, item level, gold, played time and time on this level (ticking along), on Forever the played time left to max level at your recent pace, and a small chart of your level times (hover a bar for its time; the fastest and slowest stand out). **Level history** under the chart folds open your average, fastest and slowest level and the newest 20 levels with their zone, and stays open until you fold it again.

Under the card, **Today**: the four biggest numbers since midnight (levels, boss kills, epics, mounts, item level gained, quests turned in, gold made or lost (+12 or -20: the day's net), herbs, veins, skins, fish), with **+N more** folding open the rest, then the friends who share with you, the one seen last first.

On the right, the newest moments of all your characters and under them your friends', in the app's words ("won Warsong Gulch 6 times"; drag the line between them to give either list more room, hover a moment for all of it, or a loot or mount for the item's own tooltip). Your list has what goes to Discord, a dungeon's end boss and loot that go there in the run's post included. Click a friend's moment or a friend to open their details, like on the Friends tab. Each list keeps the newest 50: scroll over it with the mouse wheel to go further back ("1-6 of 50" at its top says where you are). Make the window taller and the lists show more at once.

**The calendar** (on Home and Characters, at the right of the window's header, like the app's): the next guild event, invite, announcement or community event of any character on this account, with when it is and where the sign-up stands (**Signed up**, **Confirmed** in green; **Sign up**, **Tentative**, **Not answered** in amber), and the icons of the holidays on now or within a week. Click it for the list: the next five events, one line each with which characters it's for, then up to three holidays with when they run (the hours of a short one like the Fishing Extravaganza). It's as fresh as each character's last /reload or logout, and hidden when nothing is coming.

#### Characters

Your characters on this WoW account, newest first, in the same rows as friends' characters. Your main (and a friend's) has the party leader's crown after its name; hover it for "Main character".

Click one to unfold its info under the row: realm, race, item level, zone, gold, professions, talents and level times (last level, average, fastest and slowest, played, time to max on Forever), its newest three highlights, and what it wears as a line of icons beside its picture: hover one for the item, click for the whole list beside the window. Ignored characters stay out. The app shows the characters of all your WoW accounts.

What an open character (yours or a friend's) has more of opens from a button in its info. The side panel shows one thing at a time; click the button again, or its X, to close it. Click the row again to fold it, panel and all.

- **Highlights (N)**: its highlights beside the window, newest first and scrolling: boss kills, loot, mounts, duels (lost ones too), battlegrounds, milestones and deaths. Hover loot or a mount for the game's tooltip. Yours are every highlight the addon saved for that character, a friend's the newest 30 they share.
- **Recipes**: click a profession's skill meter, like **Tailoring (42)** (the number is how many recipes it knows); a profession without a meter, like First Aid or Cooking, gets a button under the info instead. It opens a window like the profession window: the recipes under the game's headers with a search, and the picked one with its reagents and the item it makes (hover for the game's tooltip). **Who knows it?** searches your characters and what friends share for a recipe, and a click on someone opens their recipes on it. `/wct recipes <name>` does the same search.
- **Reputations (N)**: on your own characters, its factions like the game's reputation list: the standing (or renown level, or friendship rank) in the game's colors and a bar for how far through it. `/wct rep` opens the character you're on. The addon reads the list a few seconds after login and whenever your reputation changes, collapsed groups in the game's list included.

On Forever the info shows the ruleset instead of the realm.

#### Friends

Sharing with Battle.net friends ([how it works](#sharing-with-battlenet-friends)). **Find online friends** looks for friends with the addon, **Friend sharing** opens what all friends get, and **Professions** lists every profession, yours and theirs, and who has it (`/wct professions` too).

**Online** and **Offline** (with how many are in each) pick which friends the grid shows; Online is first, and a friend's moment on Home opens the right one. A grid of friends, one card each with the character they play (or the one seen last), its level and class, and its zone with a green dot while they're online, or when they were last seen.

Drag a card to put that friend where you want them (the others move aside as you drag; the app shows the same order).

Click a friend to open their section under their row: their state and buttons, a **Nickname** box, and their characters, rows like the app's: name, race and zone, class, level and item level, and when it was last seen; the one they're on comes first, marked "not shared" when they don't share it. **Hide** in a character's info takes it out of the list; "N hidden characters, show them" under the list brings them back dimmed, with **Show again**.

#### Sharing

In views, picked at the top:

- **Discord and chat** starts with **Incognito** (30 minutes to 4 hours, or `/wct incognito 1h`; **End now** stops it): nothing is posted to Discord, said in group chat or offered in the ask box for that time, and none of it is posted later, even after a `/reload` (the app skips anything from inside an incognito stretch). Tick **Friends too** and friends never get those highlights, and you get no pop-ups from them. While it's on, the window's header says **Incognito until 21:30** on every tab; click it to end it.

  With the app the rest works like the app's Sharing page: how much gets shared (Quiet, Normal or Everything, which go in right away), and a row per moment with **Discord**, **Screenshot**, **Group** and **Ask first** boxes; change one and it says Custom. The **Group** column is the switch for group chat: tick a moment and group chat turns on, untick the last and it turns off. Under the table are the level steps and filters, and how long the ask box stays. Without the app it has the table of what group chat gets.
- **Friend sharing** has [what friends get and what you get from them](#sharing-with-battlenet-friends).
- **Guild** (only for a character in a guild) asks your guild for its shared setup, or, without the app, lets a guild member's app post for you. See [Groups](#groups); it's new and still being tested.

#### Picture

The style, framing and pose of [your character's picture](#your-characters-picture). Without the app the tab says what the app adds, with the link to copy.

#### Settings

- **General** has the minimap button and **Instant posting**, then the look: the color looks and **Class colors** (see [Looks](#looks)), map distances, the window size (80% to 125%, for this window and the recipes and reputations windows) and **Close in combat** (off to start with). Under those the note box (show it, lock it, how solid it is, its buttons only on mouseover, reset its position), **Ignore this character**, the app's link and the Ko-fi tip link to copy.
- **Advanced** has **Keep all history**, and with the app the instant posting pattern's corner and label, and hiding the chat or the whole interface in screenshots.

Esc, Options, AddOns, WoW Character Tracker has a button that opens the window too.

### The addon without the app

Group lines, the addon window (Home, your characters on this account, Friends, Sharing, Picture, Settings), friend sharing and notes all work with the addon alone. Discord posts, screenshots, the ask box, the stream overlay, characters from other WoW accounts and the Items and Professions pages need the app. Without it, Home in the addon window says so, with the link to copy (**Got it** hides it; the Settings tab keeps the link).

### Sharing with Battle.net friends

Friends on your Battle.net friends list who have the addon can see the characters you share: name, level, class, spec and item level, plus gear, talents, location, professions (each with its skill and the recipes you know), highlights and level times, and gold if you allow it. It's on, but nothing is shared until you allow a friend's request (a popup) or share with them yourself. Turn it off and friends can't even ask.

- **What friends get** is one general choice (gear, talents, location, professions, reputations, highlights and level times on, gold off), set under **What all friends see** on the addon window's Sharing tab (its **Friend sharing** view, or the **Friend sharing** button on the Friends tab) or with `/wct friends set all gold on`. Any friend can get something different: `/wct friends set <BattleTag> gold on`, and `default` puts them back on the general choice.
- **Highlights**: each shared character's newest 30 highlights: boss kills, rare loot, mounts, duels, battlegrounds, milestones and deaths (only 10 when either of you has an addon from before 0.51.0). They're shown in the character's details on the app's **Friends** page like your own. Who was in your group stays with you, only how many. A death's lost gold and zone only go with **Gold** and **Location**. Friends can't post your highlights to Discord.
- **Level times**: how long each level took (the newest 80), played time, time on the current level and the XP bar. The app shows them on a friend's **Leveling** tab like your own, with the chart and, on Forever, their time to max level. In game, a friend's details list their last level, average, fastest and slowest, and the Home tab shows each friend's last level time. Played time and XP alone don't make the addon send again, they come along with the next update.
- **Friends' moments in chat**: when a friend's level-up, boss kill, epic loot, new mount or other moment reaches you, the addon says it in your chat, like "Brenna (Anna): Ding! Level 40. 39 to 40 took 3h 2m." Only what's new since their last update and from the last hour, at most three lines per character at a time, and nothing for a character you just got for the first time. It comes with their updates, so a few minutes late. Click the character's name to whisper the friend over Battle.net, which reaches them on whatever character, realm or faction they're playing. `/wct friends chat off` turns it off.
- **What you get from friends**: on the Sharing tab's **Friend sharing** view, under **What you get from friends**, pick **Everything**, **No notifications** (their characters still come in, but no chat lines and no request pop-ups; requests wait on the Friends tab) or **Nothing** (nothing they send is kept or shown on your map, and their requests are dropped; they still get what you share). `/wct friends from all`, `quiet` or `none` does the same. Incognito with **Friends too** ticked also mutes friends' notifications until it ends.
- **A reminder**: when sharing is on but you share with nobody (or not the character you're on), one line in chat about a minute after you log in. Never after a `/reload`, and never with sharing turned off.
- **Friends on the map**: friends who share their position show up on your world map as their class icon in a ring of their class color while you have the map open, with a tooltip saying who, the character with what they share of it (spec, item level, how far into the level, professions), where, how far away and which way ("About 350 m northeast", only when you're on the same continent), whether they're on your layer, and how long ago. Distances are in yards on the Americas region and meters elsewhere; pick one under **Distances on the map** in the app's Settings (In game), or **Map distances** on the addon window's Settings tab. A grey ring is a friend you can't run into: on another realm, or on Forever on another layer than yours. The layer comes from the NPCs around you, so it shows once both of you have had a couple of NPCs on screen (nameplates, target or mouseover) since the last loading screen; `/wct layer` shows what the addon has read. The "Realm 6" in a Forever realm's name is your home realm, not your layer. Yours is off until you turn it on, for all friends (**Show me on their world map**) or just one. It only goes out while a friend has their map open, never from a dungeon, raid or battleground, and never to a friend playing the other faction unless you turn on **Also to friends on the other faction**. **Ask to swap** and the friend request box have a **Map for the other faction** row too, so you can ask a friend on the other side for theirs, or send yours along. **Updates** sets how often: live (every 2 seconds while you move), every minute or every 5 minutes. Positions are never saved anywhere. To hide friends from your own map, click the round WCT button in the map's top right corner (grey while they're hidden), or untick **Show friends on my world map** on the Sharing tab's **Friend sharing** view, under **What you get from friends**. It only changes your map: friends you share your position with still see you. The button shows once you keep what at least one friend shares. `/wct friends set all map on`, `/wct friends set <BattleTag> otherfaction on` and `/wct friends maprate 1m` do the same from chat.
- **The Friends tab** in the addon window (`/wct`) is the easy way. Your friends here (contacts and whoever shares with you) are the grid; **Find online friends** lists your other Battle.net friends online in this game under it, in **Have the addon**, **Still checking** and **No addon**, checking invisibly who has the addon (the button counts down while it does, a few seconds). Click a friend for their state (Sharing both ways, You share, They share, Has the addon...) and what you can do: **Ask to swap** or **Share mine** with someone who has the addon, **Settings** for your contacts (plus **Ask again**, or **Ask for more** once they share with you), or **Invite** (one whisper with a link, at most once a day) for friends without the addon. **Settings** opens what you share with that friend beside the window: **Share with them** or not, **Show what they share** or not, and gear, talents, location, professions, reputations, highlights, level times and gold just for them (click one to go between like all friends, on and off). A friend's section says what they share with you ("They share with you: gear, talents"), read from what their newest character came with, so something they share but have nothing of yet won't show. Requests show up there too, with **Allow**, **Not now** and **Block**; someone you blocked gets an **Unblock** button when Find online friends lists them. An online friend who doesn't share the character they're on shows what Battle.net tells (level, zone).
- **Asking**: **Ask to swap** opens a box with every category twice: **You share** (what you send them right along, your choice for all friends to start with) and **You ask for** (what you'd like from them, the same to start with, so it's a swap). Untick **Send mine along (a swap)** to only ask. Their box says you share yours with them and how many of your characters came along, ticks what you asked for, and **Allow** keeps yours and shares theirs; **Not now** or **Block** drops yours. Once their characters arrive, a chat line says so. `/wct friends ask <BattleTag>` asks from chat (it sends yours only when you already share with them). Not now holds their next request back for 10 minutes, Block stops their requests until you unblock them (`/wct friends unblock <BattleTag>`).
- Want more from a friend, like their map position or gold? **Ask for more** in their section on the Friends tab (pick what in the box it opens), or type `/wct friends ask <BattleTag> map gold`. Their box asks with those ticked; a friend who already shares with you is only asked about the new ones, with **Allow** or **Not now**.
- `/wct friends share <BattleTag>` shares yours with them. They keep it once they have you as a contact.
- `/wct friends hide` keeps the character you're on from friends, and **Share new characters** in the options decides what happens with characters you haven't picked for yet.
- **Nicknames**: name a friend in their section on the Friends tab in game (**Nickname**, Enter saves, empty clears) or with `/wct friends name <BattleTag> <nickname>`, or in the app's Sharing settings. Both sides show the same name, and the newer one wins, like notes.
- **Gold and played, added up**: what friends share is summed per friend and for all of them. In game, the Friends tab says it beside **Online** / **Offline** ("All friends: 45,678g, 20d 3h played") and a friend's section shows theirs ("12,345g  ·  6d 4h played"). In the app it's on each friend's card, and under the list for the friends listed. Only friends who share gold (or level times, for played) count, hidden characters are left out, and it says how many friends don't share it.
- `/wct friends` lists your contacts and what each gets, `/wct friends help` has the rest.

It all goes through Battle.net while you're both online: the character you're on every 2 minutes in a group, every 5 minutes otherwise, only when something changed. When you log in (or switch character, or `/reload`), friends get the character you're on right away, and any alt you played since they last saw it catches up too. Nothing is shown in chat and nothing goes out in combat, except map positions. What friends share shows up on the app's **Friends** page after your next `/reload` or logout.

## The app

![Home: the last played character with today's numbers, and the recent moments with Share](images/home.png)

The window has six tabs, **Home**, **Characters** (with **Items** and **Followed** in its switch at the right), **Friends**, **Professions**, **Stats** and **Sharing**, a search box, the **?** menu and the gear (Settings) at the top, and the rail at the right edge.

The search box at the top finds your characters (by name, class, race, realm or guild), your friends' characters, items your characters carry and the app's settings and pages, all in a list under the box. Click a result or use the arrow keys and Enter: a character opens with its details, a setting opens its page, scrolls to it and rings it for a moment (Space then turns it on or off), and **Search all items** opens the Items page with the search done. Items show in the list once their names are loaded (after you've opened Items or a character's gear). Esc clears it.

Looking for a setting? Type its name, like "class colors", "hide chat" or "overlay border". It finds everything on Settings, Manage data, Sharing and Friend sharing, plus the switches on the right edge. It leaves out what the open game doesn't have, and the settings only the addon's window has.

### Home

Where the app opens: the character you played last (**Playing now** with a green dot while the game runs), with its level, zone, how long the last level took against your average, item level, gold, played and time on this level, the time left to max on Forever, and **Share this character**. Under it, **Today** for that character since midnight: levels, boss kills (keys on Retail), epics, mounts, item level gained, quests turned in, gold made or lost (the day's net, so a day that spent more than it made reads -20 gold), herbs, veins, skins, fish and posts. The four that matter most show (the main ones fill in on a quiet day), **+N more** shows the rest. A vein mined twice counts once. **Other characters today** lists each of your other characters that did something today (only logging in doesn't count), with what it did.

On the right, **Recent moments**: the newest 30 dings, kills, loot, mounts, duels and milestones of every character, with real item icons and tooltips, each with **Share** (posts it to Discord) or **Posted**, and under them your friends' moments; drag the line between the two to give either more room. A character's moments of one kind are one row per day ("won Warsong Gulch 6 times"): hover it for each one. The big ones (epic loot, max level, a hardcore death, a Mak'gora win) stand out. The numbers are the same ones the stream overlay shows.

On Home and Characters, the free space right of the page tabs shows your **calendar**: the next guild event or invite from the game's calendar with when it is (your PC's time) and where your sign-up stands (**✓ Signed up** or **✓ Confirmed** in green, **Sign up**, **Tentative** or **Not answered** in amber), and the icons of the holidays on now or within a week (hover one for its name and dates). Click it for the whole list: the next four weeks of guild events, invites and community events, one line each with which of your characters it's for, then up to four holidays with a related icon and when they run ("Until Mon 14 Dec" in green while it's on, "Tue 15 Dec – Sat 2 Jan", or for one of a few hours like Stranglethorn's Fishing Extravaganza just its hours, "Sun 13 Dec 14:00–16:00"). Invites you declined aren't listed, and the same guild event seen by several characters is one line. The addon reads the calendar a little after you log in, so it's as fresh as each character's last /reload or logout; nothing shows when nothing is coming.

### Characters

Every character you've logged in with the addon, with class, spec and its icon (or a role icon, tank, healer, or melee, ranged or caster damage, until the spec is known), level, item level, gold and when you last played. Click a column title to sort by it, again to flip it; race, played time and rating (Retail) sort from next to CHARACTER. The order is remembered per game. The bottom of the list shows the total gold and total played for the realm (Retail) or ruleset (Forever) you've filtered on. Hardcore characters are marked. Click one for its details: the row opens up and its picture and race crest grow (click the picture then to see it full size), with five tabs under it:

![The Characters tab on Forever, with a character's details open](images/characters.png)

- **Overview**: in two columns. On the left, who the character is, then (under a divider) its picture's options with **Save picture**, tags and posting; on the right, highlights, talents and reputations. It has guild, crests and your Mythic Keystone (Retail), professions, reputations (renown first, then the highest standings, each with a bar for how far through it you are; the first eight until **Show all**), talents, stats (each with its icon), last zone (with an icon for what kind of place it is: dungeon, raid, battleground, city, town or the open world) and the newest five highlights, with **All N highlights** opening the Highlights tab. Boss kills and Mythic+ runs say who was there (names in class colors; on Retail with their spec, which the addon checks when a key starts), deaths what they cost. On Forever, talents are split into the class's three trees and every talent you picked is shown with its icon and rank. With dual spec, the active build shows first and **Show primary spec** (or secondary) next to the heading switches to your other build, with its own Wowhead and Discord buttons, once you've been in each spec with the addon on and saved (a /reload or logout). On Retail, **Open in Wowhead talent calculator** opens your build there. **Post talents to Discord** posts the build on its own: level, race and class, the points per tree, the talents picked and the Wowhead calculator link.
- **Gear and bags**: what the character wears, laid out like the character window, then its bags and its bank (as of the last time you opened it), with icons, quality colors and Wowhead tooltips, and how many slots are free in each bag. Next to the gear: the sets you're wearing ("4/5") with each bonus and how many pieces it needs (the active ones lit green, tier bonuses for your spec), every Equip: and Use: effect, and your enchants. Your Equipment Manager sets can be picked above the gear, showing which pieces are in your bags, in the bank or missing. Click an item to open it on Wowhead. Crests, talents and looted items in the highlights show the same tooltips and links.

  <img src="images/gear-and-bags.png" alt="A character's gear and bags in the app" width="640">

- **Leveling**: average, fastest and slowest level, the total leveling time (your /played from the first timed level to the last ding, with the levels it covers, like "from level 30 to 60" when the addon came along later; levels the addon missed in between still count, time at max level doesn't; a friend's is their timed levels added up), a chart of your level times, how your item level and professions grew, your duel record, and the level history. On Forever also the played time left to max level at your recent pace. It counts that later levels need more XP, and that monsters give more XP too. Hover a bar in the chart for that level's time, with your other characters' and your friends' times on the same level under it, fastest first.
- **Highlights**: every highlight the character has, newest first, each with **Post** to send it to Discord. A friend's character has this tab too, with what they share.
- **Notes**: a notepad for anything you want to keep track of (gear to farm, quests, plans). It's the same note as the note box in game, and the newest edit wins on either side.

On its Overview you can also:

- **Tags**: make your own (like Main, Alts, Guild) and put them on characters. Webhooks can post only for some tags.
- **Post to Discord**: sends the character as a card picture, with icons and quality colors. The gear next to it picks what the card shows (item level, played, gold, crests, professions, talents, stats, guild, last seen, levels, highlights). **Remove from list** hides a character you don't play anymore; if you play it again, it comes back. **Set as my main** makes it your main on that game: it leads your list with the party leader's crown, and the friends you share with see it first on your card and in your list (it goes along with whichever character you play, as long as the main itself is shared). **Pin to top** keeps a character at the top of your list, after your main. Both work the same on the addon's Characters tab, and the newer pick wins.
- **Ignore tracking** (Overview tab, or **Ignore this character** on the addon window's Settings tab): for a character you don't want tracked at all, like a bank alt. It leaves the list and the totals, and nothing is recorded, posted, announced in chat or shared with friends for it, even when you play it. **Ignored** next to the total gold lists these characters (it only shows while there are some), with **Track again**. Nothing from the time it was ignored gets posted afterwards.

  <img src="images/character-card.png" alt="A character card as posted to Discord" width="480">
- **Filter**: chips at the top of the Characters and Items pages filter by realm on Retail and by ruleset (Hardcore, Self-found, Normal) on Forever. With lots of realms they wrap onto more lines.

### Items

Pick **Items** in the **Characters / Items / Followed** switch, at the right of the tab row on the Characters tab. Everything your characters carry (worn, bags and bank) in one list per server, with icons. Search by name to see who has what and where (the search box at the top of the window gets you here from any page). Click **Equipped**, **Bags** or **Bank** to show only that place, click it again to leave that place out instead (it turns red and crossed out), and once more for everything. Or show only one type (gear, consumables, trade goods, quest items). Hover an item for its tooltip, colored like in game. Each server shows when and where every character was last saved, since items only update on `/reload` or logout.

![The Items page: every item with who has it and where, with place and type chips](images/items.png)

### Professions

Every profession your characters have, and the ones your friends share with you (under each friend's name; **Everyone**, **Yours** and **Friends** at the right of the tab row pick whose), by server and then faction (Alliance first). Each profession lists its characters in class colors with their skill and max ("205/225") and a bar to the max, highest skill first, so you see at a glance who can craft what and who is close to the next trainer. The max comes with the next addon update (older data shows the skill only), and skill updates on `/reload`, logout and check-ins. Discord posts and the character card keep showing just the skill, like "Mining 205".

![The Professions page: every profession with its characters, skill and max, yours and a friend's](images/professions.png)

- **Recipes**: a character's line says how many recipes it knows. Click it for a window like the game's profession window: the recipes under the game's headers (Weapon Stones, Plate Helmets...) with a search on the left, and the picked recipe on the right with its tools, reagents and the item it makes (item level, stats, required level). The game only tells addons the recipes while that profession's window is open, so open each profession once per character; recipes learned after that are added by themselves.
- **On the character**: an open character (yours on Characters, a friend's on Friends) has a **Recipes** tab with a chip per profession and how many recipes it knows, and the picked one's recipes in the same window. On its Overview each profession is a skill bar (skill and max, how many recipes it knows), and a click opens its recipes on the Recipes tab, like the addon's skill meters.
- **Find a recipe**: the search above the professions finds a recipe by name and lists everyone who knows it, with their skill; click one to open their recipes on it. On the Friends page's Professions view it searches what your friends share, so you can see who can make what you're looking for.

### Friends

What [Battle.net friends share with you](#sharing-with-battlenet-friends), as a row of small friend cards (name and when they last played; hover one for their character, when their data last reached you and their totals) over the same rows as your own characters, under a header per friend that says what they share with you, each friend's characters the one played last first. Drag a card to move that friend (the addon's Friends tab shows the same order, the newer change wins); click one to list only theirs, again for everyone. Click a friend's header to fold their characters away, or **Collapse all** at the top for every friend at once (then **Expand all**). Open one for its Overview and its gear, with Wowhead tooltips; gold, location, talents and professions show when they share them. The **Friends** / **Professions** switch beside the page tabs shows their professions and recipes the same way as your own Professions page, under each friend's name (it follows the friend chips and hiding). A friend who marked one of their characters as their main sees it lead their card and list, with the party leader's crown (hover it for "Main character"). **Set as their main** picks another one for you (it wins over theirs, and unsetting it goes back to theirs), and **Hide** keeps one off the page (both only for you, nothing is sent). **Sharing settings** has the same switches as in game: sharing on or off, what all friends get, each friend's own choice (click a chip: like all friends, on, off), a nickname per friend (the addon shows it too), which of your characters are shared, and who you blocked. Changes reach the game on your next `/reload`, and changes made in game reach the app the same way: the newest one wins. Friends' characters never show up in your own lists, totals, posts or the stream overlay. A friend's **Leveling** tab has a **Race** box: their character against the one of yours that has the most levels in common with it, with the played time it took each of you to reach the highest level you both have timed from the start, and who was faster on more levels.

![The Friends page: the friend cards on top and a friend's character open on its gear](images/friends.png)

### Stats

Leaderboards, you (all your characters together) against every friend who shares with you. Pick the period at the top: **Today** (since midnight), **Week** (the last 7 days, the default), **Month** (the last 30 days) or **All time**. The addon only keeps the last 8 days of quests, gathering, item level and gold, so the app keeps every day it sees, yours and friends', and the month and all time fill up from the day you updated (0.41.1). On top, the **MVP** podium: a board won is 3 points, second 2, third 1, and the podium says which boards each one won. Under it a board per stat: level-up score (each level is worth 1 from level 10, 2 from 30 and 3 from 50; levels below 10 count for nothing), time spent leveling, fastest level (from level 10 up), quests (new ones only: repeatable, daily and weekly quests don't count), item level gained, boss kills, epics, mounts, herbs, veins, skins, fish, gold made (the net: gold spent counts against it, and someone who lost gold is on the board with a minus but gets no MVP points for it), duels and battlegrounds won, and deaths. Each board shows the top three and your own place, **Show all** lists everyone; a tie shares the place. Only boards someone scored on show up. Friends need addon 0.41.0 or newer for their quests, gathering, item level and gold, and for their whole week of moments (older addons only share their newest 10 moments per character, so a busy friend's counts come out low). Gold only counts for friends who share gold with you.

![The Stats page for this week: the MVP podium and the first boards](images/stats.png)

### The rest of the window

- **The ? menu**: Help me set it up, What's new, **In game commands** (hover it for the list, and what reaches the app right away or on `/reload`), Feedback and Check for updates.
- **The rail** (the right edge): one-click switches for this game's **Discord** posts, **Party / raid chat** and the **Stream overlay**, under **Share to**. Each shows its name and **on** (filled), **off** or **set up** (amber, something's missing). Hover one for what it does.
- **Console**: the bottom icon on the rail. Rest the mouse on it or click it and it slides out over the page; it goes away when you move off, and the pin keeps it open. It says what the app is doing, like posts sent and anything that needs your attention, and it says **new** in amber when a warning comes in. Instant posts say how long they took to reach Discord, and where the time went.
- **Notices**: an update, a `/reload` reminder or setup that still needs doing show across the top, and only then.
- **Hover for info**: most buttons and options say what they do when you hover them for a moment.

### Settings

The gear at the top opens a page: the app on one side, the addon's in game options for the open game on the other (see [In game](#in-game)), Manage data, Uninstall and **Sync now**. The app reads the game's saved data by itself whenever the game writes it, so you rarely need Sync now; it reads it again right away, posts anything new and says in the console what it found.

<img src="images/settings.png" alt="The Settings page: the app on the left, in game for Forever on the right" width="640">

- **Open with World of Warcraft**: the app waits in the tray and opens when the game starts. **Hide the window when the game closes** goes with it.
- **Install updates automatically** (off until you turn it on, see [Updates](#updates)).
- **Standard or lite version**: the standard app has everything inside, the lite one (about 6 MB) uses the .NET 10 Desktop Runtime on your PC. **Check for .NET 10** says if you have it, and you can switch either way here.
- **Animations** (on): characters unfold when opened, pages and games slide in from the side, and an orb flies between the game tabs. Off, everything switches instantly.
- **Test characters**: three made-up Forever characters to try everything without playing. They're never posted on their own.
- **Track Retail** / **Track Forever**: turn a game off if you only play the other one. The app then doesn't look at it at all (no addon installed there, its data isn't read), and its tab offers to turn it back on or remove the addon from it.
- **Colors for** the open game, and **Class colors**: see [Looks](#looks).

### Looks

Each game has its own look. Under **Colors for** in Settings, pick one per game: Midnight, Void arcane or Silvermoon made for Retail, Classic gold, Forever wisp, Emerald Dream or Blackrock ember made for Forever, and faction and city looks (Alliance, Horde, Darnassus, Undercity, Icecrown). Every look can be used in either game.

**Class colors**, on until you turn it off under them, makes the look you picked follow your characters: buttons and highlights take the class color of the one you play, and each character's row and card has its own class's color with its race's crest faintly behind (Skyborne, who have none, show the Alliance's or the Horde's). Opened, a character's details take its class color too: the tabs, bars and picks. The addon has the same looks and switch (Settings, General; the faction and city looks are only in the app).

Here's Forever in its own four, with Class colors off:

![Forever in Classic gold, Forever wisp, Emerald Dream and Blackrock ember](images/themes.png)

### Updates

The app checks for a new version when it starts and every few hours. **Check for updates** next to the version number checks right away. A new version shows up as a filled **Update to v...** button at the top and a banner; **Update now** downloads it and restarts, and the addon mentions it in chat once when you next log in (not on /reload). With **Install updates automatically** on (Settings), a new version installs by itself instead, but never while World of Warcraft runs: it waits until the game has closed (and the app has read what the game saved), then restarts, in the tray if that's where it was. If that install fails, the banner says why and Update now stays there. **What's new** shows the notes from [CHANGELOG.md](../CHANGELOG.md). The **What's new** button at the top of the window shows the last three versions at any time, new features apart from fixes and tweaks, with a link to the full changelog.

![A new version available: the Update button at the top and the banner with Update now](images/update-available.png)

### Manage data

Clean out what's stored for the open game without uninstalling anything, sort old screenshots, or open the folders. Each removal asks first.

- **Where it's kept** lists every place the app and the addon keep things, each with **Open folder** and how much it holds: character pictures (one PNG each), kept screenshots, the addon's saved data, the addon, the app's settings and history, the stream's text files and downloaded pictures.
- **Old screenshots** (only there when some are found): pictures the addon took of your moments before the app kept them in folders are still loose in the game's `Screenshots` folder. **Sort old screenshots** moves those taken within 10 seconds of a recorded moment to `WoW Character Tracker\<character>`, named like new ones. Your own screenshots, and any it can't match, stay where they are. **Undo** puts them back, until you close the app. With a cleanup limit set under Sharing, Advanced, it warns you first, since sorted pictures count toward it.
- **Characters**: tick the ones to remove completely: level history, gear, bags and bank, highlights, notes, recipes and day stats, plus the app's tags and portrait for them. Unlike **Remove from list**, the data is gone. Playing one again starts it fresh. One you're logged in on (or play before the addon has done the removal) stays as it is now, with only its history and day stats up to the removal gone.
- **Old history**: moments older than 30 days, 90 days, 6 months or a year, of the kinds you pick (loot, boss kills, duels, battlegrounds...), and the day stats behind the Stats page. Level-ups are off to start with, since level times and the Leveling tab are built from them. The characters themselves, their gear and bags stay.
- **What friends shared**: their characters you haven't heard from in 30 or 90 days, or all of it. Friends who still share with you send theirs again.
- **App caches** (all games): Wowhead item info, Raider.IO renders, icons and tab logos. Nothing is lost, they download again when needed.

The addon's data lives in the game's saved file, which the game writes back when you log out or /reload, so the app can't edit it while you play. Instead the addon does the removal the next time the game loads it (log in or /reload), once per WoW account. The app hides it right away.

### Uninstall

At the bottom of Settings. It lists everything the app and the addon put on your PC, with every path and its size, and you pick what goes: the app (with its Start menu shortcut and the files Windows unpacked for it in your temp folder), the addon in each game, your character data in each game, and the app's settings, kept screenshots, character pictures, stream text files and downloaded pictures, each on its own row. **Keep my data** (the default) removes the app and the addon but keeps your characters, pictures, screenshots and settings for later, **Remove everything** removes it all, **Only the app** leaves the addon running. Afterwards it shows what was removed, closes, and the app deletes itself a moment later. Close the game first, since it writes the addon's files again when it exits. Your own screenshots, your webhooks in Discord and the game's Advanced combat logging setting stay either way.

<img src="images/uninstall.png" alt="The Uninstall page: every part with its paths and size" width="640">

## Streaming

Optional, and off until you turn it on: show your character, your records, your highlights and your big moments on stream, in OBS or Streamlabs. Everything is on the **Sharing** page: tick **Stream overlay** at the top and click **Overlay** under it for its settings, which open across the page.

<img src="images/stream-panel.png" alt="The Stream overlay settings under the switch on Sharing: the addresses, background, size and colors" width="640">

1. Tick **On** in the Stream overlay panel.
2. Click **Copy all** for one source with everything (the address is `http://localhost:8721/`), or copy **Card**, **Highlights** and **Alert** one by one to add them as separate sources and place each where you like. A part on its own fills its whole Browser source, so its box in OBS fits it snugly: resize the source to resize the part. Give the alert a roomy source: its glow fades out softly at the edges.
3. In OBS: under **Sources** click **+**, pick **Browser**, paste the address as the **URL**, and set the width and height to your canvas (like 1920 and 1080). In Streamlabs: **+**, **Browser Source**, the same.
4. Click **Preview** to see it in your normal browser first (with a dark background so you can see it; on stream it's see-through).
5. Click **Test alert** to see an alert in OBS right away, without playing. Each click shows the next kind (DING!, MAX LEVEL!, VICTORY!, EPIC LOOT!...). Nothing is posted.

What it shows:

- **The card**: who the character is right now. Its name, level, race, spec and class and zone on top, then its stats on the left (item level, played, gold, your Mythic Keystone and ratings on Retail, and your duel, Mak'gora and battleground records) and its leveling on the right (how long the last level took, the levels before that, today's levels and their average). At max level the right side shows your adventures instead (dungeons cleared, raid bosses, epics, mounts and so on); **At max level** in the panel can make it your road to max, the last level times or nothing.
- **Highlights**: what happened lately, as a short list. Pick which kinds count: loot, boss kills (Forever), mounts, duels, Mak'gora, battlegrounds (wins and losses), profession milestones, reputation milestones, legacy achievements (Forever), the weekly satchel (Forever), deaths, and on Retail Mythic+ runs and Mythic+ and PvP rating milestones.
- **Alerts**: the big moments pop up in the middle for a few seconds, styled like the game, each in its own colors: **DING!** with the level and its time, **MAX LEVEL!** with light rays, **DUNGEON COMPLETE!** on Forever when a dungeon's end boss dies, **VICTORY!** for any other end boss, a duel or a battleground win, **LEGENDARY!**, **EPIC LOOT!** and **RARE LOOT!**, **ITEM FOUND!** for a followed item, **NEW MOUNT!**, **MAK'GORA!** in blood red, a calm gray **R.I.P.** for a hardcore death, **MILESTONE!** for a profession step, **EXALTED!** (or the standing reached, or **RENOWN!**) for a reputation milestone, and on Retail **TIMED!** for a key beaten in time and **MILESTONE!** for rating steps. Pick which ones pop up under **Alerts** (rare loot is off by default, it happens a lot). **Rare alerts: Bind on Equip only** (on by default) keeps RARE LOOT! to the rares that bind when equipped, like the Discord option, and **Rares: Bind on Equip only** under Highlights does the same for the highlights box (off by default). Followed items ignore both. Options only one game has sit in their own **Forever only** and **Retail only** boxes at the bottom of the panel, both always there so you can set them whichever game you're playing: Forever has Mak'gora, deaths, boss kills and dungeon complete, Retail has keystone, ratings and Mythic+. Turn **Dungeon complete** off and a dungeon's end boss gets the normal **VICTORY!** instead, if **Boss kills** is on.

<img src="images/stream-alerts.png" alt="Alerts: MAX LEVEL!, EPIC LOOT!, MAK'GORA! and R.I.P." width="640">

<img src="images/stream-overlay.png" alt="The stream overlay: the card, the highlights box and an alert" width="640">

In the panel you can also set how solid the backgrounds are, **Card bg** and **Highlights bg** on their own (from see-through, just the text, to solid), the overlay's **Size**, the card's **width and height** (make it big to cover your chat box), its **colors** (a preset or your own hex codes), the border, and which stats the card shows (item level, played, played at this level, gold, talents as numbers like 31/20/0, zone, and on Retail keystone and ratings). Under **Count** pick what the overlay counts (records, highlights, level times): **Start counting now** for a fresh stream (it then says since when, click it again to restart), **Today** (since midnight, starts over by itself every day) or **All**. The app keeps tracking everything either way.

Add these to an address to change it: `?scale=1.5` bigger (or `0.8` smaller, it overrides the panel's Size), `?side=right` the boxes on the right. Combine them with `&`, like `http://localhost:8721/?only=card&scale=1.3`. (`?only=ding` from older versions still works for the alert.)

**Text files** opens a folder with the same info, one value per file, for OBS **Text** sources (tick **Read from file**): `character.txt`, `character_line.txt` (Liora Fernsong, level 22 Druid), `level.txt`, `last_level.txt` (21 to 22 took 23m 11s), `levels.txt`, `today.txt`, `highlights.txt`, `duels.txt`, `makgora.txt` and `battlegrounds.txt` (like 12 won, 3 lost), `zone.txt`, `played.txt` and `item_level.txt`.

Only your own PC can open the page, unless you tick **Allow from LAN**: then OBS on another PC in your home network (a separate streaming PC) can open it too, at the address shown under the switch, like `http://192.168.1.20:8721/` (the `?only=` and `?scale=` parts work there too). The first time, Windows needs an admin OK: click **Allow on this PC** and say yes. That reserves the overlay's address for you and opens its port in the firewall for your local network only. Test characters never show up on the page.

## Making a Discord webhook

You can share a channel with friends (everyone adds the same webhook, or each their own webhook in that channel, and all your moments show up together), or make a channel just for yourself.

In Discord, hover the channel and click the gear (Edit Channel):

<img src="images/discord-edit-channel.png" alt="The gear next to a Discord channel opens Edit Channel" width="268">

Then Integrations, Create Webhook (or Webhooks, New Webhook), and Copy Webhook URL. Paste it in the app with **Add** under Discord. You need the Manage Webhooks permission on the server. Posts show up as Character Tracker with its logo.

<img src="images/discord-integrations.png" alt="Integrations in a channel's settings, with Create Webhook" width="560">

Treat the link like a password: anyone with it can post in that channel. The app only ever shows it masked, and it's only stored on your PC.

## In-game commands

- `/wct` opens the addon window on Home. `/wct times` shows your last 10 level times for the character you're on.
- `/wct incognito 1h` (or 30m, 2h, 4h; add `friends` to keep those highlights from friends too) posts and says nothing for that time, `/wct incognito off` ends it.
- `/wct test` checks that instant posting reaches the app.
- `/wct live` turns instant posting on or off.
- `/wct help` lists the main ones in game, and **In game commands** in the app's **?** menu has them all.
- `/wct popup` turns the reload popup after a ding on or off, if you'd rather not use instant posting.
- `/wct picture` takes a new character picture now, `/wct picture help` lists the styles, and `/wct frame` opens the Picture tab.
- `/wct note` shows or hides this character's note box. `/wct note lock` and `/wct note unlock` pin it in place or let you move it, and `/wct note reset` brings it back to the middle of the screen.
- `/wct friends` lists the Battle.net friends you share with, `/wct friends on` or `off` turns sharing on or off, and `/wct friends help` has the commands for asking, sharing and choosing what they get (see Sharing with Battle.net friends above).
- `/wct recipes <name>` finds who knows a recipe among your characters and what friends share.
- `/wct professions` lists every profession and who has it, yours and your friends'.
- `/wct rep` lists this character's reputations.
- `/wct options` opens the addon's options page (also under Esc, Options, AddOns).
- `/wct debug` saves what your client's talent, name and guild functions return, and the addon's recent `/played` requests and answers (for tracking down problems on new clients).

## How it works

WoW addons can't make network calls and only save their data on `/reload` or logout. The one file an addon can make the game write right away is a screenshot. So a few seconds after an event, the addon shows a small black and white grid (about 320 x 30 px, with a small "Character Tracker /wct" label next to it) in a corner for a single frame (top left unless you pick another under Settings, In game), takes a screenshot and hides it again. Events close together (a boss and its loot) share one grid, since every screenshot holds the game for a moment, and events from a fight wait until it ends. The app reads the events from the grid within a second, posts them and deletes that screenshot. While that one screenshot is taken, the screenshot format is set to JPEG at the game's default quality, which the game writes quickly (your own settings come right back) and the "Screen captured" message is hidden.

![The data grid, enlarged 3x: a clock row and column, then the event's bytes](images/data-grid.png)

<sub>The grid enlarged 3x. The top row and left column alternate black and white so the app can measure the cell size, even if the picture is scaled.</sub>

Every event goes out this way, posted or not, so the level history and highlights stay current while you play. There's also one check-in about 15 seconds after you log in, so your character's row in the app updates right away. In-game screenshots are only taken for events that get posted. Loot within a second or two of a boss kill or another posted drop uses that same picture instead of taking its own, so a kill and its drops hold the game once. Nothing is posted twice.

Level times: the addon stores your total played at the start of each level, and a finished level's time is the difference. It times the level right at the ding from the played time it already knows (the played time at your last logout, plus the time since you logged in), so it doesn't wait on the game. `RequestTimePlayed()` answers then make the next level's start exact. Level 1 to 2 always counts from 0. If the addon came in mid-level, that level is still logged, with its time shown as "?".

## Ideas and plans

Not built yet, roughly in order:

- **Per-character posting rules**, on top of each game's Sharing.
- **Warband bank** (Retail), maybe through Baganator's saved data.
- **Native Linux and macOS app** (looked at in December 2026, not planned yet). Linux works through Proton (see [On Linux](#on-linux-community-tested)); macOS has no easy workaround.
  - Already cross-platform: the addon, and most of the app's non-window code (saved data, tracking, Discord posting, Wowhead and armory lookups, friends, the overlay page).
  - Windows-only: the window itself (WPF: all the XAML, the `Ui` helpers, and the view models and services that use WPF colors, images or timers, including the Discord card images and the live channel's screenshot reader), finding WoW through the registry, the tray icon, autostart, the Start menu shortcut, the uninstaller, the self-updater, and the netsh/firewall step for the LAN overlay (not needed on Linux or macOS). Releases are only built for Windows, and a Mac build would need an Apple Developer account ($99/year) to be signed.
  - Options: Avalonia (WPF-like XAML that runs everywhere, would replace WPF on Windows too, roughly 3 to 5 weeks), a web page served by the app (a bigger rewrite), or MAUI (ruled out, no Linux).
  - First step, if this goes ahead: move the plain .NET code into its own project that builds on every OS, with its tests running on Linux in CI (a day or two, and useful on its own). Port the window only when Mac players ask for it and someone with a Mac can test.

## Notes and limits

- Talents: Forever shows points in its three trees plus each pick. Retail shows points in the class, spec and hero trees.
- Professions and end bosses are matched by English name, so a non-English client won't show them.
- Battlegrounds count when the game says who won (arenas and draws don't). Wins can be posted to Discord, losses are only tracked and shown.
- Bags and gear reach the app on `/reload` or logout (they're too much for the live channel). The bank only updates when you open it in game.
- Set bonuses are read from the game's own tooltips, so catalysted pieces and others that count for a set are counted the way the game counts them. The game doesn't say how many pieces an active bonus needed, so that number comes from Wowhead's tooltip of a piece you wear. For a set Wowhead doesn't list yet, active bonuses show a ✓ instead of "(2)". Sets and effects aren't read in combat; they update on the next bag or gear change after it.
- Clicking the page tab you're on (Home, Characters...) starts that page over: the open character closes, filters and search reset, and it scrolls to the top.
- Rating and profession milestones start counting from the first time the addon sees your rating or skill, so what you already had isn't posted.
- During a boss fight the game hides chat text from addons, so loot from the fight itself isn't seen. The kill is.
- A death's killer comes from the game's death recap. When that's empty the post goes out without a name.
- Bind on Equip is read from the game when you loot. Loot from before 0.29.0 doesn't know it, and an item the game hasn't loaded yet counts as not BoE.
- Which picture a character has: your own show the one taken in game (see [Your character's picture](#your-characters-picture)), and until there is one, or with the Armory style, the armory's. Friends' characters show the armory's. Without either it's the race's portrait, else the class icon. The app, posts and character cards all go by this. With the app, the addon window shows the same pictures: the app saves them into the addon's Portraits folder, and the game picks up new ones on /reload. The first time, the game needs a full restart to find the folder's files.
- Screenshots go out at full size first (boosted servers allow bigger uploads). If Discord says one is too big, a smaller JPEG copy is sent instead, and only if that's still too big does the post go out without it.
- On the first run, events already saved are marked as posted so the channel isn't flooded. Start the app with `--backfill` to post them instead.
- Settings and webhooks are saved in `%LOCALAPPDATA%\WoWCharacterTracker\config.json` and survive updates. If that file ever can't be read, the app keeps it as `config.json.broken` and starts with defaults, so you can fix it and put it back.
