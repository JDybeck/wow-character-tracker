# Changelog

The app shows the notes for a new version when it finds an update, and the newest three under **What's new**. Each release takes its notes from its section here. A section has an optional intro, then `### New` for features and `### Fixes and tweaks` for the rest, leave out the one that's empty.

## v0.52.1

Fixes for the app and the addon. Update the addon with the app (it does this by itself), then /reload.

### Fixes and tweaks

- **Armory pictures are back.** Blizzard moved them to a new address, so newer characters had none and older ones could show an old picture.
- **Opening a character looks right.** The details unfold every time, and the character moves to the top of the list. Before, the name and picture could scroll out of view.
- **Nothing is posted twice.** Closing or updating the app in the middle of posting could send the same moments again.
- **One refused post no longer stops the rest.** When Discord won't take a post, the app tries it three times and then goes on with the next.
- **The first start doesn't flood your channel.** This could happen when the game was saving at that very moment.
- **Your settings and daily stats are safer.** When another program had their files open, the app could start over with empty ones.
- **A better weekly recap.** Each webhook only gets the characters it posts for, what you did in Incognito is left out, and recaps with many characters are posted too.
- **Deleting a tag.** A webhook that posted only for that tag is turned off, instead of posting for every character.
- **Your own screenshots are left alone.** With **Keep event screenshots** off, the app could delete one you took right after an event.
- **Your screenshot format and quality come back** after a /reload in the middle of a fight.
- **Deaths of guild members without the app** can be posted by the guild's webhook, and PvP deaths count as PvP deaths.
- **Stream overlay on your network.** It only answers to this PC's name and addresses.

## v0.52.0

Class colors in the app and the addon, one shared Discord setup for your guild or friends, and a search that finds every setting. Update the addon with the app (it does this by itself), then **fully restart WoW once**. The addon has new files, and the game only sees them after a restart, a /reload isn't enough.

**Groups are still being tested.** Sharing a setup with a group, and posting for guild members without the app, might not work fully as intended yet. Feedback is much appreciated: use **Give feedback** where you share or join a group.

### New

- **Class colors.** Buttons, tabs and highlights take the class color of the character on Home, in the app and the addon. Each character on Characters and Friends has its own class's color, with its race's crest faintly behind. When you open one, its picture and crest grow with it. On by default and works with every look: the switch is under the looks in Settings.
- **Set up a group with one code (in testing).** **Share as a group**, in a webhook's options under Sharing, makes a code that sets your guild or friends up to post to the same Discord channel. **Join a group** shows what a code does before anything changes, and your own webhooks keep posting what they did. The webhook's link is in the code, so only give it to people you trust.
- **Ask for your guild's setup in game (in testing).** Click **Offer in game** under Share as a group, then /reload. Guild members can now ask for the setup in the addon, under Sharing > **Guild**, and join in the app after a /reload of their own. Any guild member can ask while you're online.
- **Post for guild members without the app (in testing).** A guild's webhook can also post for members who only have the addon, without a screenshot. Both sides turn it on themselves: the one with the app in the webhook's options, the member under Sharing > **Guild** in the addon.
- **Search finds every setting.** The search box at the top of the app opens the right page, scrolls to the setting and marks it.
- **Hide friends on the world map.** A round button on the game's world map hides your friends' pins, and shows them again. The same switch is on the addon's Sharing tab. Friends you share your position with still see you.
- **Easier to read Characters and Friends in the addon.** The columns have names, and an opened character shows its gear as icons and its three newest highlights.
- **More looks in the addon.** Midnight, Void arcane and Silvermoon are now there too.
- **Sort old screenshots.** Have event screenshots from before 0.46.0 loose in your Screenshots folder? Settings > Manage data can move them into the character folders, with an **Undo** until you close the app. It only shows when there's something to sort.
- **New guide and setup wizard.** The guide covers every page of the app and every tab of the addon, with new pictures. **Help me set it up** has a new step about what to do in the game.

### Fixes and tweaks

- **The app gives memory back while it runs.** It now cleans up after each busy moment, not only right after starting.
- **Paste settings keeps every row.** Pasting a code used to reset legacy achievements, reputations, the weekly satchel, deaths and PvP deaths to their defaults.
- **No "Playing now" on the addon's Home.** The text over your character starts higher instead.

## v0.51.1

A lighter app and addon: less disk space and a smoother app while you play. Update the addon with the app (it does this by itself), then **fully restart WoW once**. The addon has a new file, and the game only sees that after a restart, a /reload isn't enough.

### New

- **The app starts with less memory.** About a third less right after starting, but it can climb back while you use it. A fix is on the way.
- **A smoother app when something happens in game.** Only the character that did something is updated, instead of every row in the app. If you're typing a note at that moment, the text box and cursor now stay.
- **Leftover addon screenshots are cleaned up.** Pictures the addon took for the app while it was closed could stay in your Screenshots folder. The app now finds and removes them, and leaves your own screenshots alone.
- **A smaller addon.** Its folder takes about 5 MB less, and the game's saved file for it is up to a third smaller.

### Fixes and tweaks

- **The login picture comes sooner.** It could take around 20 seconds when the game was slow to load your character's model. Now it's usually taken within a second or two.
- **Veins, herbs, skins and fish are counted right with fast auto-loot.** Some were missed when the loot window closed at once, and a vein could be counted twice after a /reload.
- **Loot on Home shows only the item's icon.** Your character's picture no longer sticks out behind it.
- **Going back to 0.51.0 or older?** Type `/wct savefull` and then /reload before you install the older version. Older versions can't read the smaller saved file.

## v0.51.0

Bigger, sharper character pictures everywhere, a new Home tab in the addon and shorter moments lists. Update the addon with the app (it does this by itself), then /reload.

### New

- **A new Home tab in the addon.** Closer to the app's: a big picture of the character you're playing, your moments and your friends' in the app's words, and a line between the two lists that you can drag.
- **Moments grouped per day.** Home (app and addon) puts a character's moments of one kind on one row per day: "won Warsong Gulch 6 times", "reached levels 4 to 6", or a profession's steps with the highest picked out. Hover a row for each moment with its time. Loot, mounts, max level and deaths keep their own rows.
- **Bigger pictures.** Your characters are shown larger on the app's Home and Characters pages and in the addon. A character's Overview has a big picture too: click it to open it in full, or use **Save picture**.
- **Sharper friend pictures.** The app shows your friends' characters with a head-and-shoulders picture from the armory when it has one. Friends' pins on the world map show their picture, or their class icon.
- **Countdown before a picture.** Off by default: on the Picture tab, pick 3, 5 or 10 seconds under **Countdown** to be warned before each picture, with a **Not now** button.
- **More friend highlights.** A friend's character shows its newest 30 highlights instead of 10, once they have this version too.
- **Collapse all on the Friends page.** Folds or opens every friend at once. The strip of friends at the top is smaller too.

### Fixes and tweaks

- **The interface is hidden only for the moment of the picture.** It used to be gone for up to a couple of seconds.
- **A new style shows at your next login.** After you change the picture style, the next login or /reload takes a new picture, even when the usual one isn't due yet. "Never" still takes none.
- **Bigger character in Discord posts.** The small picture in a post is cut closer around your character.
- **Picture reminder in chat.** On a style other than Ultra HD or Max HD, a chat line at most once a day says sharper ones exist, with a link to the Picture tab and one that stops the reminder.
- **Class icon without a spec.** A character whose spec isn't known shows its class icon instead of a role icon.
- **In game commands list updated.** The list in the app's gear menu has every `/wct` command again, and long lines are no longer cut off.

## v0.50.9

Weapons and many more poses for your character picture, a picture that matches the Picture tab, and dungeon runs in one post. Update the addon with the app (it does this by itself), then /reload.

### New

- **Weapons in your picture.** On the Picture tab, pick **Sheathed**, **Melee** or **Ranged**. Ranged puts your bow, gun, crossbow or thrown weapon in hand. Until you pick, the weapons follow the animation.
- **61 animations to pose in.** Fighting stances, attacks, shooting, casting, emotes, sitting and more. The long list opens in columns.

### Fixes and tweaks

- **Your picture matches the Picture tab again.** The picture could be framed differently from the preview, as if the character had been moved the other way.
- **Other addons no longer show on your picture.** The interface is now hidden the way Alt+Z hides it, from a moment before the picture until it's saved, so another addon's 3D portrait can't leave a shadow on it. Taken with the Picture tab's button, the addon window opens again on that tab afterwards.
- **A picture on a flight path doesn't wait for the flight to end.**
- **Shorter chat lines.** The addon's chat messages start with [WCT] instead of [Character Tracker].
- **The dungeon run's post takes the place of its end boss post.** With Dungeon runs posted, the end boss kill isn't posted on its own anymore: the run's post, a few minutes later, has it with the kill's screenshot. To get both posts again, turn off **End boss in the dungeon run's post** under Sharing (next to "End bosses: first kill only") or on the addon's Sharing tab. Raid bosses still post on their own.

## v0.50.8

Sharper pictures, a cleaner Picture tab and easy access to your data. This release also includes everything from 0.50.7, which came out just before it, so it's all listed here.

Update the addon with the app (it does this by itself), then **fully restart WoW once**. The addon's files are now sorted into folders, and the game only picks that up after a restart, a /reload isn't enough.

### New

- **Ultra HD and Max HD pictures.** Two sharper character picture styles, picked on the addon's Picture tab or under Sharing > Your picture. Ultra HD is No background at twice the size, Max HD as big as your screen allows. No background stays the default. A bigger picture means a slightly bigger flash when it's taken.
- **`/wct picture` commands.** `/wct picture help` lists the styles, and `/wct picture ultra` (or `nobg`, `max`, `round`, `armory`) switches to one. A chat line points you to them once.
- **The interface is hidden while your picture is taken.** No chat, frames or other addons end up on the picture. On by default, with a switch on the Picture tab and under Sharing > Your picture.
- **Hide chat or the whole interface in screenshots, from the addon too.** Both settings are now also under the addon's Settings > Advanced.
- **Open the folders where your data is.** Settings > Manage data lists every place the app and the addon keep things, each with an **Open folder** button and how much it holds: your character pictures (one PNG per character), kept screenshots, the addon's saved data, the addon itself, the app's settings, the stream text files and downloaded pictures.
- **Uninstall lists each of them.** Kept screenshots, character pictures, stream text files and downloaded pictures are their own rows on the Uninstall page, so you can remove the app's settings and keep your pictures, or the other way round.

### Fixes and tweaks

- **Max HD pictures without holes.** The Max HD picture could have holes in a shoulder or an ear. The two halves are now spaced apart, so the picture is a bit smaller: about 625 px at 1080p and 834 at 1440p.
- **Picture tab shows your character right away.** The preview no longer stays empty until you click Default, and your framing is kept.
- **Switching style doesn't take a picture.** The new style is used for the next picture: Take a new picture now, `/wct picture`, or your next login.
- **No background, small is gone.** It looked the same as No background, so anyone who had it now uses No background, and nothing changes on your picture.
- **Default hint on the Picture tab.** A small hint next to **Default** says to click it if your character isn't seen.
- **Addon files sorted into folders.** Nothing changes in game. The app removes the old loose files the next time it starts with the game closed.

## v0.50.7

Update the addon with the app (it does this by itself), then **fully restart WoW once**. The addon's files moved into folders this time, and the game only sees that after a restart, a /reload isn't enough.

### New

- **Ultra HD and Max HD pictures.** Two sharper character picture styles, picked on the addon's Picture tab or under Sharing > Your picture. Ultra HD is No background at twice the size, Max HD as big as your screen allows (up to about 1700 px at 4K). No background stays the default. A bigger picture means a slightly bigger flash when it's taken.
- **`/wct picture` commands.** `/wct picture help` lists the styles, and `/wct picture ultra` (or `nobg`, `small`, `max`, `round`, `armory`) switches to one and takes a new picture. A chat line points you to them once.
- **Open the folders where your data is.** Settings > Manage data now lists every place the app and the addon keep things, each with an **Open folder** button: your character pictures first (one PNG per character, handy if you want them for something else), then kept screenshots, the addon's saved data, the addon itself, the app's settings, the stream text files and downloaded pictures. Each shows how much it holds.
- **Uninstall lists each of them.** Kept screenshots, character pictures, stream text files and downloaded pictures are now their own rows on the Uninstall page, so you can remove the app's settings and keep your pictures, or the other way round. "Keep my data" keeps the pictures and screenshots.

### Fixes and tweaks

- **Default hint on the Picture tab.** A small hint next to the **Default** button says to click it if your character isn't seen in the preview.
- **Addon files sorted into folders.** Nothing changes in game, it's just tidier. The app removes the old loose files the next time it starts with the game closed.

## v0.50.6

### New

- **Character pictures on Retail.** Retail now takes your character's picture in game too, like Forever: No background by default, framed on the addon's Picture tab. Pick another style under Sharing > Your picture; Armory shows the Raider.IO picture Retail had before. Restart the app once after updating, then /reload in game.

## v0.50.5

Update the addon with the app (it does this by itself) and /reload in game.

### Fixes and tweaks

- **No background picture no longer doubled.** Right after logging in, a picture could show your character in odd colors with a second copy behind it. Both halves of the picture now use the same camera.
- **Picture tab icon shows.** The camera icon on the Picture tab showed as an empty square on Forever; it shows now.

## v0.50.4

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Your picture has its own tab.** Framing your character picture moved out of Settings into a new **Picture** tab in the addon window, just above Settings, with a camera icon. `/wct frame` and the framing tips open it. Without the app the tab stays and tells you what the free app adds, with the link to get it.

## v0.50.3

Update the addon with the app (it does this by itself) and /reload in game.

The picture changes in this version are still being tested. If your character picture looks wrong, or something else seems off, feedback is very welcome.

### Fixes and tweaks

- **No background is the standard picture.** New players, and anyone who never picked a picture style, now get the No background picture of their character, without the box asking at login. It's listed first in Settings. A style you already picked stays as it is.
- **Round pictures show your character again.** A Round picture could come out as whatever was on screen behind it, like another addon's buttons. The portrait now has a moment to draw before the picture is taken, and if it still isn't there, the app keeps your old picture instead.
- **Farmed dungeon runs get a picture.** A run's post never takes a screenshot of its own, and with **First kill only** on, an end boss you've killed before (like farming Blackrock Spire) doesn't post by itself, so the run went out with no picture at all. The run's post now carries that boss kill's screenshot. A raid's summary does the same with its last boss that wasn't posted.
- **Posts that went missing until a /reload go out.** When the game didn't take the hidden picture that carries new events to the app, those events (like a level-up) waited for the next /reload. The addon now tries once more right away. The app also reads such pictures taken while it was starting up, after an update for example.

## v0.50.2

### Fixes and tweaks

- **The addon sees the app again after an update.** When the app updated the addon, the settings it writes for the addon could fail to save, so in game the addon acted as if there was no app: no Picture tab in Settings, no screenshots for posts, until the app was restarted. The app now tries longer, tries again a few seconds later, and checks the file again each time you log in or /reload. If it happened to you, /reload once more.

## v0.50.1

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Every raid boss is a highlight.** In a raid each boss kill is now a moment, not only the last boss: it shows in Highlights, friends see it, the stream gets its VICTORY! alert, and it posts to Discord under **Boss kills** (with **First kill only** on, only the first time). Dungeons still count their end boss only.
- **A raid summary.** When you leave a raid (or 15 minutes after its last boss), one post sums it up: how long it took, every boss killed, the raid's size and the loot. Bosses you've killed before aren't posted one by one with **First kill only** on, so this is where they show. It comes with **Boss kills**, and doesn't need **Dungeon runs**.

### Fixes and tweaks

- **Epic crafting materials aren't posted anymore.** A Nexus Crystal (or any other epic trade good or reagent) is no longer posted or counted as epic loot, just like blue materials. Followed items still post.

## v0.50.0

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Frame your own picture.** Settings > Picture in the addon has a preview of your character held still just like the picture, and the picture is what the preview shows. Drag to move your character, scroll or **How close** to zoom in where the mouse is, and right-drag to turn. Pick the **Animation** (Stand, Combat, Attack, Wave, Dance, Salute and more), the **Pose** (which moment of it), **Turn** (all the way round) and **Tilt** (the camera's angle). The picture holds your pose even if you're running when it's taken, and the app shows it just as the preview does. It's saved per character, **Default** puts it all back, and **Take a new picture now** sits right beside it. Home can show the same framing or the standard close-up (**Use standard for Home**), with its own animation.
- **Settings has tabs**: **General**, **Picture** and **Advanced**, instead of one long page.
- **A tip on framing your picture.** With a No background picture, a chat line now and then (at most every 2 hours of play) reminds you that you can move, zoom, turn and pose your character. Type `/wct frame` to go straight to Settings > Picture. The tips stop once you've changed the framing.

### Fixes and tweaks

- **Pictures are quicker and match the preview exactly.** A No background picture is now taken in about half a second and is on screen for only two frames. It's the same size and view as the Framing preview, and the app saves it faster.
- **The Framing preview stays put.** It keeps your framing when you switch tabs, and **Default** brings it back in one click.
- **Gnome pictures show the whole head again.** The camera sat so close on a gnome that a No background picture could show only a hat or a forehead. Gnomes now start a little further back. Type `/wct picture` for a new one.
- **A broken picture no longer replaces a good one.** A picture that's only a flat strip of the character is dropped, and the one you had stays.
- **Changing your hat or shoulders** now reminds you in chat that `/wct picture` takes a new picture, whatever the picture interval.
- **Forever screenshot folders have the surname too.** Kept event screenshots now go in a folder with the character's full name (`Screenshots\WoW Character Tracker\Aldric Stonehand`). An old first-name folder is renamed the next time that character gets a screenshot.
- **Tags can be deleted.** Each tag on a character's page has an **x** that deletes the tag. If characters or webhooks use it, you're asked first, with who has it. A tag that isn't on the character now shows a **+** instead of an x, so clicking it reads as adding it.
- **The stream overlay works on the day the clocks change.** On the day summer time starts or ends, the overlay and its text files stopped updating for the rest of the day.

## v0.49.0

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Friend sharing is easier to follow**, in the addon and the app. It reads top to bottom: who can see you, what all friends see (with the map as its own group), a summary, then what each friend sees and **Just for them** choices with **Reset to all friends**. The same words are used in game and in the app.
- **Start sharing with a friend** with **Ask to swap** on a friend who has the addon. An empty Friends tab says how to start, and the request popup's **Never** is now **Block**.
- **Items moved into the Characters tab.** A **Characters / Items / Followed** switch sits on the Characters tab, and searching "bags" or "bank" still takes you to Items.
- **Never take a new picture**: a new **Never** choice under New picture. When your look changes, a chat line reminds you that `/wct picture` takes a new one.
- **Same for all characters**: one picture interval for every character, in the addon's Settings.

### Fixes and tweaks

- **No picture while dead or a ghost.** The game draws your spirit instead of your character, so the picture now waits until you're alive again.
- **See-through HD is now called No background**, and See-through is **No background, small**. Your choice is kept.
- **The picture models no longer flash on screen** before the picture is taken.
- **A new picture shows in the app at once** instead of staying blank for a few seconds. The addon's Home card shows your current character as a live 3D model.
- Round pictures are small and are taken at every login whatever the interval; the interval only holds back No background pictures.

## v0.48.0

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **See-through pictures shown whole.** With See-through or See-through HD, your character is shown bigger and without the ring, in the app and in the addon window, with slightly rounded corners.
- **New picture: every login, daily, weekly or monthly.** Per character, in the addon's Settings and in the picture box at first login. A character the app has no picture of still gets one.
- **Take a new picture whenever you like** with `/wct picture` or the **Take a new picture now** button in the addon's Settings.
- **Fold a friend's characters** on the Friends page by clicking the friend's header. The app remembers who's folded.
- **Stream overlay at max level.** A new **At max level** choice picks what the card's right column shows once a character is capped: Adventures (dungeons, bosses, epics, mounts and more), Road to max, Level times or Nothing.

### Fixes and tweaks

- **The stream overlay starts again after you turn Allow from LAN off.** Windows kept the address it reserved for LAN, and that made the overlay refuse to start on `localhost`. It now starts anyway, and still only answers this PC.
- **A kept see-through picture isn't replaced by a round one** when the models didn't load in time or a fight started. The see-through picture is tried again a little later.
- **The first picture after starting the game no longer comes out empty**, and a picture right after the barbershop waits until your new look is drawn.
- **Armory pictures are kept for 2 days** instead of being fetched at every start. **Sync now** fetches them again.
- **Characters rows** no longer have the faction-colored bar on their edge.
- **Settings no longer reset after the first restart** for a new game (a ticked boss Ask or the PvP-death screenshot choices).
- **Calendar times after a clock change** are no longer an hour off.
- **A failed login picture is tried again**, with the check-in or on its own.
- **A weekly satchel without a valuable** no longer swallows its items' loot posts, and a lockbox opened right after it stays separate.
- **A locked addon file** no longer leaves the app stuck on "Looking for the game...". It says it couldn't update the addon and offers Retry.
- **Raid resets** from the in-game calendar are saved again.
- Smaller fixes: pictures only reload when the picture style changes, a slower old picture never replaces a newer one, and "Show screenshot" says so when the file is gone.

## v0.47.3

Update the addon with the app (it does this by itself), then restart the game once (a /reload isn't enough this time: the addon has a new file).

### New

- **Pick your character's picture.** At your first login after the update, a box asks which picture the app should use: the game's **Round** portrait, **See-through** (just your character, no background), **See-through HD** (the same, sharper) or **Armory** (Blizzard's armory picture, nothing taken in game). Change it later under Sharing > Screenshots in the app, or on the addon's Settings tab.

### Fixes and tweaks

- **Much shorter flash.** The data pattern and the picture are on screen for the one frame the screenshot is taken, not until the game has saved the file.
- **The picture comes right after the loading screen**, on its own, instead of with the check-in 15 seconds later.
- **See-through pictures fit the circle**, centered with room above the head.
- **Your own characters show their armory picture** when the game hasn't given the app one.

## v0.47.2

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **"Stop asking" on the Post to Discord? box.** Next to Skip: it skips this one and stops asking about that kind of moment from now on (In game changes, the app's Sharing table follows). Chat says where to turn it back on.

### Fixes and tweaks

- **Fewer boxes on Forever.** Ask first is now only for gear (rare, epic) by default, so bosses before a dungeon's last one no longer ask. Existing Forever setups drop the boss box once; tick it again and it stays.
- **Cleaner in-game portraits.** Your character's portrait from the login is round with see-through corners, so Discord posts no longer show bits of the game world around it, and it's saved without JPEG blur. Portraits saved before are rounded off when the app starts.
- **Level chart tooltips** show full character names (first name and surname).
- **Recent moments** only group a character's level-ups (and friends' repeated moments) when nothing else came in between, so one row no longer spans days of play.

## v0.47.1

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **The calendar in the addon window.** On Home and Characters, the right of the window's header shows the next guild event or invite of any character on your account, with when it is and where your sign-up stands, plus the icons of the holidays on now or soon. Click it for the whole list. The app shows its calendar on Characters too, not just Home.
- **Where the Darkmoon Faire is.** The calendar says "Darkmoon Faire (Mulgore)" or "(Elwynn Forest)", in the app and in the addon, when the game's holiday description names the place.
- **Choose what you get from friends.** On the addon's Sharing tab, Friends view: **Everything**, **No notifications** (their characters and map spots still come, requests wait on the Friends tab), or **Nothing**. Also `/wct friends from all|quiet|none`. Incognito's friends box now mutes their notifications too.

### Fixes and tweaks

- **Account gold is right again.** Gold spent just before logging out was still counted. Characters saved wrong are fixed at the next login or /reload.
- **Party inspects** no longer get confused by an inspect you open yourself.
- **Two quick dings** both get logged; the first is no longer overwritten.
- **The ask box mid-boss** respects your ignore list, and only says "Sent to the app" when something was sent.
- **Realm names** on servers where the game gives an empty normalized name are saved correctly.
- **Shared level history** keeps the newest levels when it's long.
- The weekly satchel's saved data is removed with its character, and recipe skill levels show on the right game versions.

## v0.47.0

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Your calendar on Home.** The free space right of the page tabs shows the next guild event or invite from the game's calendar, with when it is and where your sign-up stands (**✓ Signed up**, **✓ Confirmed**, or **Sign up** in amber), plus icons for the holidays on now or soon. Click it for the whole list: four weeks of events for all your characters, then the holidays with their dates, or their hours for short ones like Stranglethorn's Fishing Extravaganza. The addon reads the calendar shortly after you log in.
- **Pick the addon window's size.** Settings, Look, Window size: 80% to 125%. It also applies to the recipes and reputations windows.
- **Close in combat.** Also under Settings, Look (off by default): the addon's windows close when a fight starts.
- **PvP deaths have their own screenshot box.** In the Sharing table, ticking the screenshot box on Deaths no longer ticks it on PvP deaths too. Your current choice carries over to both.
- **The app works by keyboard and screen reader.** Tab shows a clear focus ring (only when you use the keyboard), every button and box has a name Narrator reads, and the open page tab is announced as selected.

### Fixes and tweaks

- **Weekly satchel posts are about the valuable.** The post names the Gold Nugget, Huge Quartz Gem, Silver Necklace or Gold Ring, with what else came out in its Bonus line, linked to Wowhead. It's caught even with a fast auto-loot addon, and a material from the satchel never gets a post of its own.
- **A dungeon run stays one run after its end boss.** Bosses killed after it while you're still inside (like the Avatar of Hakkar in Sunken Temple) are in the same post, and the run no longer posts twice.
- **No more "Druid Druid"** in a run's group list.
- **The addon window no longer covers the game's own popups**, like "Delete this item?" or a group invite. The addon's own prompts still show on top.
- **A Check button for new versions** next to the version in the addon window's title.
- **The addon does less while you play.** Home no longer redraws your portrait every two seconds, and the addon stops listening to nameplates where it never used them.
- **A snappier app.** Sync now, settings, the stream overlay, portraits and item tooltips no longer make the window hitch, the app uses next to no CPU while the game is closed, and the window opens sooner. Animations are quicker and follow Windows' "Animation effects" setting.
- **No "?" or "-" placeholders.** An unknown item level, gold, played time, zone or level time is left out instead.
- **Clearer colors and sizes.** Text in the rare blue is easier to read, game themes recolor every grey, and text sizes and corners follow one scale.
- What's new no longer shows the release page's "Which file?" note.

## v0.46.1

### Fixes and tweaks

- **The old exe is removed after an update or a switch to the lite version.** The new version sometimes started before Windows had let go of the old file, so the old one stayed next to it as `WoWCharacterTracker.exe.old` (about 58 MB) until the next start. It's now tried again for a minute.

## v0.46.0

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Every event screenshot is kept.** Pictures of your moments, posted or not, now go to `Screenshots\WoW Character Tracker\<character>` with a name that says what happened, like `2026-12-03 21.07.05 Aldric killed Hogger.jpg`. Choose how long to keep them and how much space they may use under Sharing, Advanced, Screenshots, or open the folder with **Open in Explorer**. Turn **Keep every event screenshot** off for the old behaviour.
- **Show screenshot.** A moment on Home or in a character's highlights with a kept picture has a **Show screenshot** button that opens it.
- **Level-ups one after another are one row.** On Home and in the addon's moments, a character dinging 4, 5 and 6 in a row shows as "reached levels 4 to 6", with each level and its time on hover. Share on your own run lets you post any single level.
- **Click a friend's name in chat to whisper them.** In the addon's chat lines about friends' moments, the character's name is a link in their class color that opens a Battle.net whisper, so it reaches them on whichever character they're playing.
- **A 6.5 MB lite exe.** Releases now also have `WoWCharacterTracker-lite.exe`, the same app without .NET inside, for PCs that have the .NET 10 Desktop Runtime. Settings, The app can check for .NET 10 and switch between the two.

### Fixes and tweaks

- **Smaller exe.** The standard exe goes from 63.9 MB to 58.2 MB.
- **Switching between Forever and Retail is instant.** The game tabs no longer stall the window for up to a second and a half.
- **The addon's character info follows the window's size.** After making the window smaller, the panel under a character no longer runs past the edge, and facts that don't fit get a row of their own instead of being cut short.
- **Fresher Forever data.** Recipe skills now follow Forever's own numbers (many Blacksmithing plans need less skill than in Classic Era), 73 more recipes are known, and the weekly satchel counts the Silver Necklace.
- **Retail 12.1.7.** The addon is marked as up to date for Retail patch 12.1.7.

## v0.45.1

Update the addon with the app (it does this by itself) and /reload in game. No new features: this one is about less lag and smoother posting.

### Fixes and tweaks

- **Less lag in game.** Friend sync no longer prepares your character before it knows a send is due, a burst of alts goes out one per frame instead of all at once, and the addon window's fade stops running while the window is closed. The friend map and Friends tab redraw once per burst of updates instead of once per message.
- **Boss kills and loot cause one hitch, not several.** Loot that drops right after a boss shares the boss kill's screenshot instead of taking its own, and talents are read once for the whole burst.
- **Posting doesn't hold up the app.** A slow Discord webhook or the wait for a screenshot no longer keeps new events from showing in the window, and posts still go out in order. Big screenshots that a server rejects as too large go straight to the smaller copy next time, instead of uploading twice.
- **Smoother app window.** A burst of events redraws the window once, and day history is updated in the background.
- **Portraits on more moments.** On the app's Home, every moment without an item (boss kills, battlegrounds and so on) shows the character's portrait, like level-ups already did.

## v0.45.0

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Pick the moments each Discord webhook posts.** A webhook's options (the gear on Sharing) now list the moments, so one channel can take only deaths, loot or milestones. Pick them one by one or click a preset: **All**, **Deaths**, **Loot**, **Milestones**, **Dungeons** or **PvP**. The weekly recap is a choice too. None picked means all of them, as before.
- **Deaths and PvP deaths for characters that aren't hardcore.** Two new Sharing rows post any death with what killed you, where, and a screenshot. PvP deaths (another player or their pet got the killing blow, or you died in a battleground or arena) have their own row. Both are off by default, also in **Everything**, since dying is common: give them a channel of their own. While both are off the addon doesn't record these deaths.
- **Stream overlay from another PC.** Tick **Allow from LAN** under Stream overlay and OBS on a separate streaming PC can open the overlay at the address shown, like `http://192.168.1.20:8721/`. The first time, click **Allow on this PC** and say yes to Windows: it reserves the address for you and opens the port for your local network only.
- **Running on Linux.** The guide has a community-tested section on running the app through Steam's Proton.

## v0.44.2

Update the addon with the app (it does this by itself) and /reload in game.

### Fixes and tweaks

- **The weekly recap shows gold spent and gold made on their own.** It used to compare the gold at the start and end of the week, so a big purchase vanished behind what you made that week. Now the addon counts every gold change as spent or made, and the recap posts both, like "Spent 900g, made 615g". Days saved before this update are split as well as they can be, so the full numbers show from next week.
- **Quest items aren't loot in run recaps.** Weekly quest items that bosses drop, like a boss's head, no longer show under Loot in a dungeon run, for you or your party.
- **A friend's repeated moments show once.** On Home, a run of the same moment by one friend is one row at its newest time: "won 3, lost 2 in Darkspear Islands", "lost 2 duels to Grimtusk" or "looted Felvine Seed 3 times". Level-ups and deaths are never grouped. The addon's Friends' moments column does the same.

## v0.44.1

Update the addon with the app (it does this by itself) and /reload in game. Friends get your moments sooner once they have it too.

### Fixes and tweaks

- **Friends see your moments within seconds.** Loot, boss kills, level-ups and other moments used to reach friends only with the next regular update of your character: up to 2 minutes later in a group, 5 minutes when they're elsewhere. Now a moment goes out a few seconds after it happens. A burst of loot goes as one message, and each friend gets at most one every 20 seconds, so Battle.net isn't flooded. Messages still wait out combat and boss fights.

## v0.44.0

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Stats by character.** The app's Stats page has a second picker next to the period: **Versus** (you against each friend, as before), **You** (your characters against each other) and **Friends** (every character your friends share, one by one). In **You**, **Most gold made** adds a **Total** row for all your characters together.
- **Items and Professions are page tabs in the app.** The tabs now read Home, Characters, Items, Friends, Professions, Stats, Sharing. Items has an **All items / Followed** switch, and the tab row wraps in a narrow window.
- **Friends on the Professions tab.** The app's Professions tab shows your friends' professions and recipes too: your characters under "You", then each friend under their name. A switch picks **Everyone**, **Yours** or **Friends**, and recipe search covers everyone.
- **A crown for mains.** A main shows a gold crown after its name instead of the MAIN tag, in the app and in the addon, with "Main character" on hover.
- **Professions as skill bars that open their recipes.** On a character's Overview in the app, and in the addon's character info, each profession is a skill bar with its recipe count. Click it to open the recipes, yours or a friend's.
- **An item level tile.** A character's info (app Overview and addon) starts with its average item level, big, with the gear's icon. Click it to open the gear and bags. Item levels round the same way everywhere.
- **Sharing in two views in the addon.** A switch at the top of the Sharing tab picks **Posts and chat** or **Friends**, so each is a short page. The **Group** column is the switch for party and raid chat now: tick a moment to turn it on, untick the last to turn it off.
- **Incognito you can see.** While Incognito is on, the addon window's header shows **Incognito until 21:30** on every tab, and a click ends it.

### Fixes and tweaks

- **A quieter header in the app.** The Retail/Forever switch is a soft tint, the open tab is filled with the accent, and the header is one line. The Update button sits at the right, by the search box, so nothing cuts it off.
- **One switch for sharing.** In the app, the rail at the right edge turns each place on and off, and the Sharing page's cards say **On** or **Off** instead of having a second checkbox.
- **Share on hover.** Regular moments in the app's Home feed show Share when you point at them. Big moments and posted ones always show it.
- **Easier to read small text.** Small text in the app is at least 11 px and no longer uses the faintest grey. The addon window's text is a point bigger (Home keeps its size), grey hints are lighter, and the window fades less when the mouse is away.
- **One place for a character's info in the addon.** Clicking a character unfolds its info under the row and nothing else. Gear and Highlights open beside the window from buttons in that info. A friend's character that isn't shared says so under the row.
- **Each friend control once.** A friend's sharing panel in the addon no longer repeats the Nickname box and the ask chips: they're in the friend's section on the Friends tab.
- **No class icon behind portraits.** When the addon window faded, the class icon under a portrait showed through the face. A portrait is now one picture: the face, or the class icon in its place.
- **Veins and herbs are counted.** Gathering could stay blind for a whole session when the game didn't know the spell names yet at the first cast, so mining and herbs went uncounted. The addon now looks the names up again, and also counts ore, stone or a herb looted from a node. `/wct gather` lists the latest gathering casts and loot for checking.

## v0.43.2

Update the addon with the app (it does this by itself) and /reload in game. This also has everything from 0.43.1.

### Fixes and tweaks

- **Gold counts what you spent too.** Today (on Home, in the app and in game) shows the day's gold as a net, with a plus or a minus: a day that lost 300 gold and made 280 reads **-20 gold**, not +280. The Stats page's gold board, now **Most gold made**, adds up the net the same way, so spending counts against it. Someone who lost gold is still on the board, below everyone who made some, but gets no MVP points for it.
- **Realm and ruleset are back.** Forever's client stopped giving the realm name, so characters played since about November 20 showed no realm and no "PvP" under their name, on the Friends tab and in Discord posts. The addon and the app now remember the realm for each server and fill it in, for your characters and your friends'.
- **Recipes show the skill they need.** On Forever, each recipe in the app (a character's Recipes tab, Professions, Friends' professions) and in the addon's recipe window shows the skill it needs at the end of its row, and the picked recipe reads "Requires Blacksmithing (125)". Recipes whose skill isn't known show nothing.
- **Map for the other faction when asking.** The Ask to share box and the friend request box now have a **Map for the other faction** choice, the same rule that's on the Sharing tab. `/wct friends ask <tag> otherfaction` asks for it too. Friends see it once both of you have 0.43.1.
- **Every level on the Leveling tab.** A character's Leveling chart in the app shows a bar for every level with a time, not just the last 40. Home's small chart keeps the last 40.
- **Account gold on the app's Home.** The Gold tile on Home's Playing now card also reads the gold of all your characters together, like the addon's Home.
- **The Friends tab opens on Online.** When any friend is online, the addon's Friends tab opens on Online, instead of staying on Offline from the last time you clicked it.
- **No empty talent trees in Discord posts.** Level-up, max level and talent posts leave out trees with no points, like the addon does.

## v0.43.0

Update the addon with the app (it does this by itself), then exit the game fully and start it again once.

### New

- **A new look for the addon window.** The tabs are now a bar of icons down the left side, with a red count on Friends when a friend request waits for you. Home is laid out like the app's: on the left, the character you're playing on a card tinted in its class's color (a big portrait with its level, an XP bar with this level's time and your time to max level, item level, gold and played, the level chart and today), and under it the friends who share with you with their portraits and when they were last seen. On the right, your newest moments and your friends', with the item's (or the class's) icon. Your color theme (Settings, Look) still colors all of it.
- **Portraits in the addon window.** Your characters on the Characters tab, and your friends' cards and character rows on the Friends tab, now show a small round portrait: the same picture as in the app (your in-game portrait on Forever, the armory picture for friends). The app saves them into the addon folder, so new and changed faces show after a /reload; the first time needs a full game restart. Without the app, or before a portrait is there, the class icon shows, and the character you're on shows its live portrait.
- **Your main, and pinned characters.** Open one of your characters and click **Set as my main**: it leads your list with a MAIN tag, and the friends you share with see it first on your card and in your list, without you having to log it in. A friend who picked another one for you keeps theirs. **Pin to top** keeps any of your characters at the top of your list, after your main. Both are on the app's character Overview and in the addon (Characters tab, click a character), and the newer pick wins. Friends see your main once both of you have 0.43.0.

### Fixes and tweaks

- **No more reload box on flight paths, and no reload reminder setting.** The box offering a /reload during a flight is gone, and so are "Remind me in chat to /reload" in the app and Reload reminders in the addon's settings. Instead, when your gear or bags changed, one line in chat says you can /reload if you want the app to show them now (on a flight, after the bank, mailbox, a vendor or the auction house, or leaving a dungeon), and that it's only for the app: nothing in game needs it, and the app catches up when you log out anyway. Bags change all the time, so it says so at most once every 4 hours. The ding popup stays off unless you type /wct popup.
- **Screenshots stay attached.** Picking Quiet on the Sharing page no longer turned off attaching screenshots to Discord posts for shots you turned on later.
- **The resize corner no longer jumps.** A click on the addon window's bottom right corner could blow the window up to nearly the whole screen. Now it only resizes while you drag it, and a click does nothing.
- **Roomier character rows.** When your characters all fit on the addon's Characters tab, their rows grow: a bigger portrait and level boxes, and a third line with guild, gold and played time. A list that fills the page keeps the compact rows.
- **The window fades when you're not using it.** The addon window and the panels beside it (a character's details, highlights, recipes and reputations) turn slightly see-through together while the mouse is away from them, and solid again when you point at one, drag it or type in it.
- **Everyone's professions in one list.** The addon's Friends tab has a **Professions** button (also `/wct professions`): every profession on your characters and what friends share, who has it with the highest skill first, and how many recipes. Click someone to open their recipes, and search by profession or name.
- **Arrows instead of "v" and "^".** Level history, TODAY's "+N more" and the other fold-out buttons show a small arrow, and the recipe window's categories too.
- **A livelier character view.** Clicking a character (yours on Characters, a friend's on Friends) unfolds icon tiles in even rows instead of a plain list: realm, gold and talents (only trees with points), and the level times beside them. The Alliance or Horde crest sits right after the character's name on the row. Each profession gets a row with its icon and a skill bar, and the Highlights, Reputations and recipe buttons have icons. What the row above already shows (race, zone, item level, last seen) isn't repeated.
- **Portraits on Home's moments.** Moments that aren't about an item (bosses, dings, professions) show the character's portrait instead of the class icon, yours and your friends'. Loot keeps the item's icon, and without a portrait the class icon stays.
- **Bigger Home in the addon.** Text on Home is a size up, and the portraits, moment icons and rows grew with it, so it reads at a glance.
- **No "?" on Home.** The item level, gold and played tiles hide when the value isn't known yet, and the others share the row.
- **No zeros on TODAY.** Home's TODAY (in the addon and the app) now lists only what you did today, so no more "0 levels  0 bosses", and one of something reads "1 boss" instead of "1 bosses". On a day with nothing yet, TODAY isn't shown at all.
- **Level times only while leveling.** At max level, Home no longer shows how long your last level took, and hovering a max-level friend on Home shows their latest moment instead of how long 59 to 60 took.
- **No "This level" at max level.** The app's Home no longer shows a time for "This level" on a max level character, or a "-" right after a ding. The other tiles share the row instead.
- **Easier to read grey text in the app.** Hints, search boxes and other grey text were too faint on the dark background. They're lighter now, readable on every color theme.
- **Friends before Sharing.** The addon window's tabs now read Home, Characters, Friends, Sharing, Settings.
- **The weekly satchel names its valuable.** The Gold Nugget, Huge Quartz Gem, Silver Necklace or Gold Ring that comes out of the weekly satchel is now the item the chat line, the guild line and Discord name, with its sell price. Anything else inside is listed as a bonus, without a price. Before, a Huge Quartz Gem could be missed and a cheaper bonus item named instead.
- **An online friend opens on what they're playing.** Clicking an online friend on the addon's Friends tab now also unfolds the character they're logged in on, with its gear beside the window, when they share it. Offline friends open as before.

## v0.42.4

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Share your reputations with friends.** Reputations are a new category in what friends get, on by default like professions: the app's sharing settings, the addon's Friends tab, the request box and `/wct friends set all reputations off`. A friend's character then lists them on its Overview, the ones it has worked on most first. Friends see them once both of you have 0.42.4.
- **A main for each friend.** Open one of a friend's characters and click **Set as their main**: it leads their card at the top of the Friends page and their list, with a MAIN tag. Only for you, nothing is sent. Without one, the card shows the character they played last, as before.
- **Recipes on the character.** An open character, yours or a friend's, has a **Recipes** tab: a chip per profession with how many recipes it knows, and its recipes in the same window as on the Professions page. The profession chips on the Overview open it too.

### Fixes and tweaks

- **A tidier addon window.** Five tabs instead of six: the note box's options are a section of **Settings**, which now reads in order (General, Look, Note box, This character, Advanced, the app). **Incognito** is at the top of **Sharing**, and what all friends get moved there from under the Friends list (**What you share** on the Friends tab jumps to it). Map updates and the pattern corner are a row of choices instead of a button you click through, the Settings tab no longer repeats the Sharing table as text, hints are shorter and wrap to the window's width, and the Sharing and Settings tabs end where their content does.
- **A new look updates your portrait.** On Forever the app's picture of your character comes from the shot the addon takes after you log in, so a change at the barbershop (or a new sex or race) kept the old face until your next login. Now the addon sends the new portrait a moment after the change, and the app shows a new portrait as soon as it arrives (before, it kept showing the old one until you restarted the app, even after a relog).
- **No more percentages on friends' gold and played.** A friend's totals now read just "12,345g · 6d 4h played", without their share of everyone's. The all-friends totals stay as they were.
- **A tidier character overview.** The overview no longer runs long on the left while the right sits empty. The left now has who the character is (played, gold and last zone side by side, then portrait, professions and stats) and, under a divider, tags and posting. The right has highlights, talents and reputations.
- **Smaller friend cards.** The cards at the top of the Friends page are about half as tall: the friend, when they last played, and the character they played last. Hover one for when it was seen and their gold and played time. A hidden character no longer leads a friend's card.
- **Smoother scrolling in the addon window.** The mouse wheel now glides a short, even distance per notch on every tab and in the highlights, reputations and recipes windows, instead of jumping half a page. Spinning the wheel faster goes further.
- **Profession milestones post only the steps you set.** With Steps > Profession skill at "150, 225, 300", a game that hadn't been /reloaded since the change (or an addon still on its 75, 150, 225, 300 defaults) could still post "reached 75 Skinning". The app now checks each milestone against the steps on the Sharing page before posting, for Mythic+ and PvP rating steps too. The milestone still shows in the character's history.

## v0.42.3

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **See what a friend shares with you.** The friend's section in the addon window, the friend's header on the app's Friends page and their entry in the sharing settings now say what they share, like "They share with you: professions". When a friend's first character arrives after you ask, the chat line says it too. It's read from what their characters came with, so something they share but have nothing of yet (no professions learned) won't show.
- **Reputations.** Your characters' reputations are tracked on Forever and Retail. The character overview in the app lists them (renown first, then the highest standings, each with a bar), and in game your own unfolded character has a **Reputations (N)** button, or type `/wct rep`. Reaching Exalted is a new milestone, like "Reached Exalted with Argent Dawn!", with its own row on the Sharing page (Discord, screenshot, group chat, ask first, stream alert) and an **EXALTED!** alert. **Reputation from** under Advanced posts lower standings too, from Friendly up. On Retail a renown faction posts when it reaches its top renown, and a warband reputation posts once for the account. Standing from before this version counts as already reached, so nothing old posts. The new row starts with your profession milestones' choices.
- **Weekly recap.** One Discord post a week with what each of your characters did: levels and how long they took, new epics and mounts, bosses, Mythic+ runs, profession skill, achievements, quests, gathering, item level, gold made, wins and deaths, busiest character first. It's about your own progress, no comparing with friends. Turn it on under Sharing, Advanced, and pick the day and hour (Sunday 20:00 to start with). **Post now** sends the last seven days right away. If the app is closed then, it posts when it opens, up to two days late. A quiet week has no post.
- **Friends' gold and played, added up.** The addon's Friends tab shows all friends' gold and played time beside Online / Offline, and a friend's section shows theirs with their share of everyone's, like "12,345g (40%) · 6d 4h played (25%)". In the app it's on each friend's card, with totals under the list for the friends listed. Only friends who share gold (or level times, for played) count, and hidden characters are left out.
- **Weekly satchel (Forever).** Opening the Undermine Satchel from Booty Bay's weekly In Demand quest posts what came out and what it sells for, like "Opened my weekly Undermine Satchel: [Gold Ring], sells for 100g!", to group chat and Discord, with the week's quest. It's a new row on the Sharing page, on by default like legacy achievements.

## v0.42.2

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Test pin on the map.** `/wct testpin` puts a made-up friend just east of you on the world map, so you can check the map (and other map addons with it) without a friend online. Type it again to remove it, /reload clears it too.
- **Dual spec (Forever).** The character overview shows your active build, and a button next to the heading switches to your other spec's talents, with its own Wowhead link and **Post talents to Discord** button. Switch to each spec once with the new addon, then /reload, and both stay up to date from then on.
- **Total leveling time.** The Leveling tab and the addon window's level times show how long leveling took and which levels that covers, like "5d 2h 10m from level 1 to 60", or "from level 30 to 60" when the addon came along later. It's your /played from the first timed level to the last ding, so a few levels the addon missed still count. Time played at max level isn't part of it. At max level it takes the place of Last level in the addon window.

### Fixes and tweaks

- **Hunter talents on Forever.** Hunters showed "Tree 1 / Tree 2 / Tree 3 / Tree 4" and "Tree 1" as their spec, since a stray node in the hunter talent tree counted as a fourth tree. They now show Beast Mastery, Marksmanship and Survival again. A friend's hunter updates once they log in with the new addon.

## v0.42.1

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Legacy achievements (Forever).** The first time your account earns a legacy achievement, like Conqueror of the Lair, Master Spelunker, a PvP rank or Master of Warsong Gulch, it's a moment like any other: a Discord post linked to Wowhead, a screenshot, a group chat line, Ask first, a stream alert and a highlight, picked on the Sharing table's new **Legacy achievements** row. The class level ones and the profession ones aren't included, since level-ups and profession milestones post those. The row starts with your profession milestones' choices, so your preset stays as it was.
- **Friends' addon versions.** `/wct friends versions` lists which addon version each friend has, and whether it's older or newer than yours.
- **The rest of Forever's dungeons count as boss kills.** Killing the last boss of The Drowned City (Min'loth the Serpent), Krol'dok Stronghold (Overseer Mugg) or Blackmaw Hold (Unbound Spirit) is now posted like any other end boss.
- **How far away friends on the map are.** Hovering a friend's pin says how far and which way, like "About 350 m northeast", when you're on the same continent. Meters on EU, yards on US, or pick one in Settings (In game) or the addon window's Settings tab.
- **Layer numbers on the map (Forever).** A friend's map pin says which layer they're on, and yours next to it: "Same layer as you: 6843" or "On another layer: 7001 (you: 6843)".

### Fixes and tweaks

- With Retail and Forever both installed, the app thought one game was running whenever the other was (both run Wow.exe): a Forever settings change while playing Retail asked you to /reload, and Home and Uninstall said the wrong game was open. It now checks which folder the game runs from.
- A Discord webhook that stopped working (deleted, say) held back every post to your other webhooks on that tab. The others now keep posting, and the broken one gets its posts in order once it works again.
- Friends' loot in your chat is a clickable item link now, also for items your game hasn't seen yet. Your own guild and group lines keep the game's own links, or the item's name.
- **Find online friends** no longer stays on "Checking..." for minutes while the addon is busy sending characters, and friends whose addon was busy no longer show up as not having it.
- Level-ups during **Incognito** with friends included are no longer shared with friends.
- Friends' Mythic+ runs show in your chat whatever your own lowest key level for Discord is.
- Data you removed on the Data page no longer shows up again until you restart the app.
- C'Thun kills in Temple of Ahn'Qiraj (Forever) are recognized: the game spells the encounter "C'thun", which didn't match.

## v0.42.0

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **The Sharing table in game.** The addon window's **Sharing** tab now works like the app's Sharing page: Quiet, Normal or Everything, and a row per moment with **Discord**, **Screenshot**, **Group** and **Ask first**. Changes count right away in game and reach the app on your next /reload, and the newest change wins, in the app or in game. Stream alerts and test posts stay in the app.
- **Highlights for every character.** In the app, a character's details (yours and friends') have a **Highlights** tab with all of them, and Overview shows the newest five with a link there. In the addon window, an unfolded character has **Highlights (N)**, which opens them beside the window. On the addon's Home, scroll over the moment columns with the mouse wheel to see the newest 50.
- **Armory pictures for friends (Forever).** Forever has Blizzard's armory now, so friends' characters show their real armory picture on cards, rows and Home instead of a race portrait. An **HD/SD** switch next to Friends picks the new or old character models for all of them, and a friend character's **Portrait** chips (HD, SD, Standard) set it for that one. Your own characters keep their in-game portrait.
- **Open in the armory (Forever).** Every Forever character with a surname, yours and friends', has **Open in the armory** on its Overview.
- **Item tooltips in game.** Hover a loot or mount moment on the addon's Home for the item's own tooltip from the game, like the app shows. Item links in chat show theirs on hover too, no click needed.

### Fixes and tweaks

- Changing the level steps, filters or chat lines in game could be undone by the app on the next sync, when your settings had matched Quiet, Normal or Everything. They now stay.
- The addon's **Friends** tab splits your friends into **Online** and **Offline**, with how many are in each. Clicking a friend's character on Home opens the right one.
- Making the addon window taller now fills Home with more moments, instead of leaving the bottom empty.
- A friend you said **Never** to now has an **Unblock** button in the addon when they're online, so you don't need `/wct friends unblock`.
- Turning the addon's **Offer to post what Discord skips** off and on again no longer drops the other moments you picked under **Ask first** in the app.
- Without the app, the addon's **Settings** tab no longer shows options that only work with it (instant posting, reload reminders, the pattern corner), and its hints no longer talk about Discord or the app.
- The app no longer freezes for about two seconds when it starts (now about half a second). It builds each page the first time you open it instead of all of them at once, reads your saved files in the background, and comes precompiled. That last part is why the download is about 5 MB bigger (55 to 60 MB): without it the code is compiled while the window first draws, which alone held the window up for close to half a second.
- Today's gold on Home, in the app and the addon, now reads "12 gold", or "98 silver" under one gold, instead of "12g gold" or "98s gold".
- Tips now go to Ko-fi (ko-fi.com/jdybeck). The app's tip link points there, and the addon's **Settings** tab has the link to copy at the bottom.

## v0.41.1

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Stats for today, the week, the month or all time.** Pick the period at the top of the Stats page. The app now keeps every day of quests, gathering, item level and gold it sees, yours and your friends', so the month and all time fill up from here on (the addon only keeps the last 8 days).
- **Manage data.** Settings has a new **Manage data** page: remove characters completely, history older than 30 days to a year (pick the kinds), what friends shared, or the app's caches. The addon does the removal from the game's saved file on your next login or /reload, the app hides it right away. A character you're logged in on keeps going, with its history up to then removed.
- **Search everything.** The search box at the top now finds your characters, your friends' characters, items and settings, listed under the box as you type. Pick one with the mouse or the arrow keys and Enter to go straight there.
- **Level-up score.** The level-ups board now weighs each level by how high it is: levels 10 to 29 are worth 1, 30 to 49 are worth 2, 50 and up 3. Levels below 10 take a minute each and count for nothing, so a fresh alt can't beat a main grinding out its last levels.

### Fixes and tweaks

- A friend's **Sharing** panel in the addon now says what they already share with you ("They share with you: gear, talents, level times."), and those greyed out under **Ask them to share**, so you only ask for what's missing.
- The addon's **Latest moments** on Home now only lists what goes to Discord, following your Sharing settings, instead of every moment.
- The level steps and the two filters (rares Bind on Equip only, end bosses first kill only) can be changed on the addon's Sharing tab too. The newest change wins, in the app or in game.
- Discord posts now say the region and realm type under the post, like "EU · PvP", instead of Forever's full realm name ("CAMWOW EU4 Realm 4 PvP"). The rest of the app now shows realms the same way: the character card post and picture, the realm chips on Characters and Items, the Items page's realm groups and Manage data.
- On Forever the addon window's character info shows a **Ruleset** line ("PvP", or "PvP, Hardcore") instead of "Realm: PvP, realm 6", since there's no real realm to name.
- The addon's character list could show a character as level 1 after logging out, because the game sometimes reports level 1 while logging out. It now keeps the last real level.
- Moments on Home now read like a sentence, "Kitty Pryde looted Felvine Seed", with the name in class colors. Click the name to open the character (a friend's on the Friends page), and hover the item for its tooltip.
- **Sync now** moved from the top bar to the bottom of Settings. The app already reads the game's saved data by itself whenever the game writes it, so it was rarely needed.
- The empty Friends page now walks you through adding friends in game (/wct, Friends, Find online friends, Ask), and says friends only need the addon, not the app.
- The credit and tip link moved from Settings to the window's bottom right corner, and the addon window says who made it in its title bar.

## v0.41.0

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Race your friends.** A friend's Leveling tab shows how their character's level times stack up against yours: who got to the same level in less played time, and who was faster on more levels. It picks the character of yours that has the most levels in common with theirs.
- Hover a bar in any Leveling chart to see everyone else's time on that level too, fastest first: your other characters and your friends'.
- **Stats page.** This week's leaderboards, you against every friend who shares with you: most level-ups, time spent leveling, fastest level, quests, item level gained, boss kills, epics, mounts, herbs, veins, skins, fish, gold earned, duels and battlegrounds won, and deaths. Each board shows the top three and your own place, **Show all** lists everyone. On top, the **MVP of the week** podium: a board won is 3 points, second 2, third 1.
- Quests now only count when they're new: repeatable, daily and weekly quests are left out. The addon also keeps each character's last days of quests, gathering, item level and gold, so the boards cover the whole week. Friends need this version for their quests, gathering, item level and gold to show up, and for their full week of boss kills, epics, mounts and other moments (older addons only share the newest 10 moments per character).
- **Friends' moments in chat.** When a friend's level-up, boss kill, epic loot, new mount or other moment reaches you, the addon says it in your chat, like "Kitty Pryde (Rasmus): Ding! Level 40. 39 to 40 took 3h 2m." Only what's new and from the last hour, at most three lines at a time. `/wct friends chat off` turns it off.

## v0.40.2

Update the addon with the app (it does this by itself) and /reload in game.

### Fixes and tweaks

- Guild chat lines are switched off for now. The game keeps blocking them, even when you click Send, so the guild switches are gone from the app and the addon window until we find a way that works. Your choice is kept for when it's back. Party and raid chat work as before.
- **/wct guildtest** puts a test line in the ask box and sends it to guild chat when you click Send (**/wct guildtest now** sends it right away), to check what the game lets through.
- When the game blocks a guild or group chat line, the addon's warning now says so, instead of naming whatever it did just before.
- Friends on the map now show the right layer. It used to take the number from the realm name, but "Realm 6" is your home realm, not your layer, so friends on the same layer could show as layer 4 and 6. The addon now reads the layer from the NPCs around you, and the tooltip says "Same layer as you" or "On another layer" once both of you have seen a couple of NPCs. `/wct layer` shows what it has read.
- The addon window's character info shows the realm as "PvP, realm 6" instead of a wrong layer line.
- A friend on another Forever realm of the same type (like "EU4 Realm 4 PvP" and "EU5 Realm 6 PvP") no longer shows as "On another realm" on the map: you play together.
- A friend's XP stays current. It used to stay at what it was when they logged in, so the map could say 44% into the level while they were at 47%. Your friend needs this version of the addon for it.
- How far into the level a character is now shows under the level on the Characters and Friends pages (hover for when it's from), and as **Progress** in the addon window. The map tooltip says when the friend's info was updated.

## v0.40.1

Update the addon with the app (it does this by itself) and /reload in game.

### Fixes and tweaks

- The recipe window in game shows each recipe with the icon of the item it makes, like the game's profession window, instead of the same placeholder icon for smelting and most blacksmithing.
- The recipe window opens in front of the addon window, and a click brings either one to the front.

## v0.40.0

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Recipes in game.** Unfold a character in the addon window (yours on Characters, a friend's on Friends) and a button per profession opens its recipes in a window like the profession window: the game's headers with a search, and the picked recipe with its reagents and the item it makes. Hover them for the game's own tooltips.
- **Who can make it, in game.** **Who knows it?** in the recipe window, or `/wct recipes <name>`, finds a recipe among your characters and what friends share. A click on someone opens their recipes on it.

## v0.39.10

Update the addon with the app (it does this by itself) and /reload in game. Friends need the new addon too to share recipes.

### New

- **Recipes.** Open a profession once in game and the app knows its recipes. On the Professions page a character's line says how many it knows, and a click opens a window like the game's profession window: the recipes under the game's headers with a search, and the picked one with its tools, reagents and the item it makes (item level, stats, required level).
- **Find who can craft it.** The search above the professions finds a recipe and lists everyone who knows it, with their skill. Friends who share professions share their recipes too, so on the Friends page it shows which friend can make what you're looking for.
- **Professions sub-tab on Friends**: a Friends / Professions switch beside the page tabs, like the one on Characters.

### Fixes and tweaks

- Guild chat lines work on WoW Forever. The game only lets addons write in guild chat from a click, so a guild line now comes up in the ask box with **Send** and **Skip** (or **Both**, **Guild** and **Discord** when the moment is offered for Discord too).
- Professions update again on Forever. Skill levels had frozen, so profession milestones and friends' copies stopped too.
- The app keeps the game's addon the same as its own, also when an update changed the addon without a new version number.

## v0.39.9

Update the addon with the app (it does this by itself) and /reload in game. Your friends need the new addon too for most of this.

### New

- **Asking a friend sends yours along.** **Ask** on the Friends tab opens a box where you pick what you share with them and what you ask them for (the same to start with, a swap). Their request box says you share yours, and **Allow** keeps your characters right away. A chat line tells you when theirs arrive.
- **The Friends tab, one card per friend.** Online friends first, each with the character they're on, offline friends with the one they played last and when. Click a friend for their characters, a character for its details. Friends who already share with you get **Ask for more**.
- **More on the map tooltip**: a friend's spec, item level, how far into the level they are and professions, and on Forever which layer they're on when it isn't yours.
- **Other characters today** on Home: under the character's own Today, each of your other characters that did something today, with what it did. It replaces the Account today row, and a character you only logged in on no longer counts.
- **Friends as a grid you arrange**, in the app and in game: a card per friend with the character they played last, when they were seen and when their data last arrived. Drag a card to put that friend where you want them, the other cards move aside as you drag, and the order is the same in the app and in game (the newer change wins). In the app a click lists only that friend's characters, under a header per friend; in game it opens the friend's characters with their nickname right there.
- **Version checks**: the app's version in its header says whether it's up to date, and a click checks right away. In game the window's version says when a newer app is out, and when a friend's addon is newer than yours (also without the app); a click asks your friends' addons.
- **Resize the addon window** with the grip at its bottom right. It keeps its size, and the Friends grid fits more friends per row.
- **Nicknames in game too**: give a friend a nickname in their sharing panel in game (or `/wct friends name <BattleTag> <nickname>`), and the app takes it on the next sync. The newer name wins on both sides, like notes.
- **The addon on its own** (from an addon site) says on its Home tab what the app adds, Discord posts, screenshots and the stream overlay, with the link to get it.

### Fixes and tweaks

- Friends' data stays fresh. After you switched character or relogged within two minutes, a friend's addon didn't answer your hello, so nothing reached them for the rest of the session. Alts you played while a friend was offline now catch up the next time you're both on, not only when they ask.
- A friend's request after **Not now** shows again 10 minutes later instead of never this session, and their **Never** stops you asking for a day, not for good.
- Live map positions update every 2 seconds instead of every 5, and never wait behind characters being sent.
- The character you're on goes to friends every 5 minutes when it changed, not every 10.
- **Find online friends** is quicker (a friend without the addon is known after about 4 seconds, not 10), says how many it's still checking, and lists who it found under your friends: have the addon, still checking, no addon.

## v0.39.8

Update the addon with the app (it does this by itself) and /reload in game.

### Fixes and tweaks

- Less lag when moments come in bursts. Each moment used to reach the app through its own data screenshot, and every screenshot holds the game for a moment, so a boss kill and two blues meant three hitches. The addon now waits a few seconds and sends them together in one. Instant posts arrive a few seconds later, and moments from a fight still go out once it ends.
- Home's Today row counts only the character you're on. Once you've played another character that day, an Account today row below adds up all of them.

## v0.39.7

Update the addon with the app (it does this by itself) and /reload in game.

### Fixes and tweaks

- With **Dungeon runs** on, the end boss kill posts on its own again, with its screenshot if that's ticked. The run's post still lists every boss, and the run's loot still waits for it. (The run itself is saved minutes after the kill, often on a loading screen, so it gets no picture.)

## v0.39.6

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **More of today**: Home's Today row (in the app and in game) now also counts item level gained, quests turned in, gold earned, and herbs, veins, skins and fish gathered. The four biggest numbers show, **+N more** opens the rest. A vein mined twice counts once.

### Fixes and tweaks

- Rare crafting materials (trade goods and reagents) are no longer a moment: not posted, announced or shared with friends, and friends' ones aren't shown in game. Followed items still count.

## v0.39.5

Update the addon with the app (it does this by itself) and /reload in game.

### Fixes and tweaks

- The addon window shows a Forever character's realm as its type and layer (Realm: PvP, Layer: 6) instead of "Ruleset: Normal". Ruleset only shows for Hardcore or Self-found.
- Friends in your group no longer get a second pin on the world map, the game already shows them.

## v0.39.4

### Fixes and tweaks

- Home shows your friends' newest moments under yours.

## v0.39.3

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Incognito**: in game, on the addon window's Sharing tab or with `/wct incognito 1h` (30m, 2h, 4h, off), nothing is posted to Discord, said in guild or group chat or offered in the ask box for that time, and none of it is posted later, also not after a /reload. Tick **Keep highlights from that time from friends too** and friends never get those either. Your own history keeps everything.
## v0.39.2

All of 0.39 in one: a cleaner app with a Home page, one Sharing page and a helper that sets everything up, a Home page and your characters in game, and level times for friends. Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Home**: the character you're playing with today's levels, boss kills and loot, a small chart of your level times (ending with a paler bar for the level you're on, in game too), a feed of every character's newest moments (with a **Share** button for the ones not posted yet, and portraits on level-ups), and your friends by when they were last seen. Click the character at the top to open it on the Characters page.
- **Home in game**: `/wct` opens a Home tab like the app's. The character you're playing with item level, gold, played time and time on this level, the last level's time and your average, on Forever how long to max level at your recent pace, and a small chart of your level times. **Level history** under the chart folds open your average, fastest and slowest level and the newest 20 levels. Below it today's levels, bosses, epics and mounts, your newest moments on the left and your friends' on the right (drag the bar between them for more room, hover a line for all of it), and the friends who share with you.
- **Characters in game**: the addon window has a Characters tab with your characters on this WoW account, newest first, in rows like the app's. Click one for its details, gear and level times.
- **Level times for friends**: friends now see how long each of your levels took, your played time and XP bar, on by default (**Level times** in what friends get, off for one friend or all). The app shows a friend's level times on a new **Leveling** tab with the chart and the time to max level, and in game a friend's details list their last level, average, fastest and slowest.
- **Sharing**: What gets posted and In game are one page now. Discord, guild chat, party / raid chat and the stream overlay sit side by side at the top, and **Webhooks** and **Overlay** open their settings right under them. Pick **Quiet**, **Normal** or **Everything**, or open **Customize** for one table with a row per moment and a box for Discord, screenshot, guild, group, ask first and stream alerts. Test shows on the row under your mouse, and the rules under a moment (every 10th level, profession steps) jump to where you change them.
- **Pause Discord** per game without touching your webhooks. What happens while paused isn't posted later.
- **Help me set it up** replaces the tour: game folders, the addon, Discord and how much gets shared, one step at a time. It's in the **?** menu, with What's new, the in-game commands and feedback.
- **Three tabs and a rail**: Home, Characters (with List, Items, Professions and Followed inside), Friends and Sharing. The right side is a slim rail of quick switches for Discord, guild chat, group chat and the stream overlay, each saying on or off; the console slides out from it. Settings is its own page from the gear, and you can search items from the header.
- **Dungeon runs** (Forever, off by default): one Discord post per 5-player dungeon run instead of one per boss and item, with the time, every boss, the group by role and who got what.
- **The addon window** has six tabs: Home, Characters, Sharing (pick Quiet, Normal or Everything in game), Friends, Note and Settings. Reload reminders are one choice: Off, Gentle or Every chance.
- **Friends in game, cleaner**: each friend under Shared with you is one header with a +/- to fold their characters away (it stays folded), with what they share with you and what you share back and an **Options** button. Their characters are rows like the app's: name, race and zone, class, level and item level, and when they were last seen. Click one to unfold its info (with the ruleset on Forever) and level times under it, with its gear beside the window; click again to fold both. **Hide** there takes a character out of the list, yours or a friend's.
- **Ask a friend for more**, like their map position or gold: pick it under **Ask them to share** in a friend's Options and click **Ask**. Their box asks with those ticked.
- **Guild and group chat for rare loot** gets its own switch, and the in-game ask box can ask about any moment Discord skips, not only bosses and gear: level-ups, mounts, wins, milestones, Mythic+ runs and deaths.
- **Looks for the addon window**: pick Classic gold, Forever wisp, Emerald Dream or Blackrock ember on its Settings tab, the same colors as the app's Forever looks.
- **A sharing reminder**: when you share with no friends, one line in chat a minute after you log in. Not after a /reload, and not when sharing is off.

### Fixes and tweaks

- Guild and group chat lines now actually go out. The game moved its chat function and the addon was still calling the old one, so nothing was said. Lines that come up during a boss fight now wait until the game allows chat again.
- A friend's gear showed "item 12345" until you clicked the character a second time. The details now fill in the names as soon as the game has them.
- The addon uses less memory: the instant post pattern no longer builds a big table for every moment, and Home only works out level times again when something new happened.
- The addon shows its minimap icon in the game's addon list.
- The reload box on a flight closes when you land.
- Screenshots for more moments: max level, rare loot, battlegrounds and profession steps.
## v0.38.1

Update the addon with the app (it does this by itself) and /reload in game.

### Fixes and tweaks

- Friends on the world map: a friend on your own realm no longer shows as "On another realm" (the game and Battle.net write realm names differently). On Forever, a friend on the same ruleset but another layer now says **On another layer**, and one on another ruleset says which, like "On another realm: Normal".

## v0.38.0

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Friends on the world map**: Battle.net friends who share Map position with you show up on your world map as their class icon while you have it open. Off until you turn it on, for all friends or one at a time, with a choice to show yourself to friends on the other faction (hidden unless you allow it) and how often your position goes out (live, every minute or every 5 minutes). Nothing goes out while nobody is looking, nothing from dungeons, raids or battlegrounds, and positions are never saved. Set it on the Sharing tab in game or on the Friends page in the app.
- **Friends' highlights**: friends now see each shared character's newest 10 highlights (boss kills, rare loot, mounts, duels, milestones, deaths) in its details on the Friends page, just like your own. On like gear and talents, and you can turn **Highlights** off for all friends or one at a time. Who was in your group isn't shared, and a death's gold and zone only go with Gold and Location.

### Fixes and tweaks

- Forever realms show their type (PvP, Normal...) instead of the long server name, like "EU · PvP", on the character cards, the Items and Professions pages and the stream overlay.

## v0.37.1

### Fixes and tweaks

- The tour (the **?** at the top) now covers the newer parts too: Items and Professions, What gets posted, Followed items, Friends and the stream overlay, besides the games, setup checks, Discord and Settings.
- The in-game commands under the (i) icon are up to date: `/wct` opens the addon window, level times moved to `/wct times`, and the note box, friends and options commands are listed too.

## v0.37.0

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Install updates automatically**: a new option in the settings menu, off until you turn it on. A new version then installs by itself and the app restarts, but never while World of Warcraft is running, so nothing in game is missed. It waits for the game to close, and starts in the tray if that's where the app was.
- **Ignore tracking**: on a character's Overview tab, or on the addon window's App tab in game. An ignored character leaves the list and the totals, and nothing is recorded, posted, announced or shared with friends for it. **Ignored** next to the total gold lists them, with Track again. Turning it back on doesn't post anything from the time it was ignored.
- **What you share with one friend, in game**: a **Sharing** button on a friend's card (and **Your sharing** under Shared with you) opens a panel beside the window: share or not, keep what they send, and gear, talents, location, professions and gold for just them (like all friends, on or off, the same as the app's Friends page).
- **Friend requests say what Allow gives**: the request is now a box of its own that says how many of your characters they'd get and what's in it. **Choose what they get** unfolds the choices (with Like all friends, Everything and Basics only) so you can set them up before allowing.
- A friend's professions show on their character's Overview in the app.

### Fixes and tweaks

- The friend details panel opens on the side of the window that has room, instead of sliding over the window near the edge of the screen, and switches sides as you drag the window.
- Ask again only shows for a friend who doesn't share with you yet.
- Your characters in the app's sharing settings show their surnames, so two characters with the same first name can be told apart.

## v0.36.1

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **The addon tells you about app updates**: when the app has found a newer version, the addon says so in chat once when you log in (not on /reload), so you don't miss it while playing.
- Friends now get your character's gender too, so the app shows their characters with the right portrait, and the details panel says it ("Female Night Elf").

### Fixes and tweaks

- The friend details panel is easier to read: the name alone on top (the realm moved into the list, so a long realm doesn't push lines into each other), more space between lines, and "just now" instead of "0m ago".
- A friend's nickname no longer shows their BattleTag twice, in the details panel and in requests.

## v0.36.0

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **New look for the addon window**, matching the app: dark panels, an amber accent, the icon in the title and tabs as a strip. Friends show as cards with a class-colored stripe, their state as a small tag and the button to press in amber. Requests show as a banner at the top.
- **Click a friend for details**: a panel beside the window with everything they share about the character (level, spec, race, item level, zone, gold, professions, talents, when it was updated and the gear with real item tooltips). Works for online friends too, from the character they're on. It replaces the gear panel and the hover tooltip.

## v0.35.0

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Friends tab** in the addon window (`/wct`): **Find online friends** lists your Battle.net friends online in this game and checks, without them seeing anything, who has the addon. Ask, Share or Ask again with one click, no BattleTags to type. Friends without the addon get an **Invite** button (one whisper with a link, only when you click it, at most once a day).
- Requests show up in the Friends tab too, with Allow, Not now and Never, so a missed popup isn't lost.
- **Shared with you**: what friends share, right in the tab. Hover a character for its gear, talents and professions, or click it for a **gear panel** where every item shows its real tooltip.
- **Professions page** in the app: every profession of your characters with its skill and max, by server and faction. Friends share their professions too (on by default), shown the same way on the Friends page.
- Friends' surnames show next to their names.

### Fixes and tweaks

- Characters a friend no longer shares (hidden, removed or deleted) disappear on your side.
- Characters left from Forever's stress test (last seen before November 4) are removed once, in the app and the addon. Retail isn't touched.

## v0.34.0

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **One addon window**: `/wct` or the new WCT button on the minimap opens it, with every in-game option in tabs: General, Chat, Highlights, Note, Friends, Sharing and App. Drag the button around the minimap, or hide it on the General tab. Your level times moved to `/wct times`.
- **The post box counts down**: "Post to Discord?" now stays 10 seconds and counts down on Skip. Pick 5 to 60 seconds on the In game page, or on the window's Highlights tab.
- **Location is shared with friends by default**, next to gear and talents. Gold stays off until you turn it on.

### Fixes and tweaks

- Characters you removed in the app are never shared with friends, until you play them again.
- `/wct friends help` showed "gearalents": fixed.
- The nickname box on the Friends page hides its placeholder as soon as you type.
- `/wct options` opens the window, also in combat.

## v0.33.0

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Share with Battle.net friends**: friends with the addon can see the characters you share, with gear and talents, and location and gold if you allow it, for all friends or one at a time. Nothing is shared until you allow a friend's request. `/wct friends help` in game.
- **Friends page**: what friends share with you, with a chip per friend, their gear with Wowhead tooltips, nicknames, and every sharing setting from the game in one place.

## v0.32.0

Ready for Forever's launch. Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Separate guild and group chat lines**: under In game, Tell your guild or group, each chat now has its own column, so the guild can hear about hardcore deaths while the group only hears about boss kills. Your current picks are copied to both, so nothing changes until you untick something. The same table is in game under `/wct options`.
- Still on the Forever beta's folder? A warning says so on every tab, with a Browse button to pick `_forever_`. The beta is over, so nothing from the live game is tracked until you do.

### Fixes and tweaks

- Enchants on Forever gear open the right Wowhead tooltip: Forever renumbered some of Classic's enchants, so it now uses Forever's own game data.
- End boss kills in Forever's raids, Hyjal Summit and Barrow Deeps, are posted once the raids open.

## v0.31.4

Update the addon with the app (it does this by itself) and /reload in game.

### Fixes and tweaks

- A fight that starts right as the addon takes its instant-post screenshot no longer changes your screenshot settings mid-combat; they come back once the fight is over.
- Epic loot in guild and group chat, and in the post box, is a clickable link again on clients that dropped the old item functions.
- The addon does less while you play: events skip the stats and talent details only the saved character needs, and Equipment Manager sets aren't reread on every bag change.
- Saved events no longer carry the talent loadout string, so the saved file grows slower.

## v0.31.3

Update the addon with the app (it does this by itself) and /reload in game.

### Fixes and tweaks

- The addon does less while you play: gold and currency changes update only those, gear tooltips aren't read again every few minutes, and loading screens no longer rescan everything.
- Saved events no longer carry talent picks, stats and XP the app doesn't use, so the saved file grows slower and loads faster.
- Forever can never be mistaken for Retail when reading talents and roles.
- Loot, duel and Mak'gora messages are read with one shared pattern builder, which also handles translated strings with numbered arguments.
- Copy settings and Paste settings no longer crash the app when another program is holding the clipboard.
- Items Wowhead couldn't be reached for (say, offline when the app started) get their names and icons a minute later, not only after a restart.
- The stream card shows gold as 12,345g on every PC, like the rest of the app, and the stream text files are never half written when OBS reads them.
- Typing in the level and key boxes on the Posting page saves once you stop, not on every key.

## v0.31.2

Update the addon with the app (it does this by itself) and /reload in game.

### Fixes and tweaks

- Every level-up is logged, also when the game never answers the addon's time played request and on the first session after installing the addon. Such a ding is saved without a time instead of going missing.
- Reaching max level is posted right away again when only max level posts are on.
- A screenshot that finished late no longer cuts the next one short, so instant posts don't lose their data shot or chat hiding.
- Settings changed in game with an older addon no longer turn other In game settings back to defaults (Keep all history could switch itself off and trim your history).
- Two different mounts close together are both posted, and a rating or profession step reached twice in one session is posted and announced once.
- A character with no gold left shows 0 instead of the old amount.
- Updating: a failed update can be tried again right away, the app always puts itself back when an update can't finish, and an update that installed but couldn't restart says so instead of calling it a failure.
- The app no longer can close itself when a game tab is turned off while the game takes a screenshot, and stops posting for that tab right away.
- A screenshot that can't be read is no longer a reason for a post to wait, it goes out without the picture. Highlight screenshots aren't deleted by the cleanup of nearby unposted events.
- The stream overlay keeps running after an unexpected error and says it once.

## v0.31.1

Update the addon with the app (it does this by itself) and /reload in game.

### New

- **What's new button**: the button at the top of the window shows the changes in the last three versions, with new features apart from fixes and tweaks, and links to the full changelog. It works without a connection.

### Fixes and tweaks

- Retail: logging in no longer counts as reaching a Mythic+ or PvP rating step. Alts could "reach" a step with another character's rating, and a step could show up again long after you reached it. Mythic+ steps now come only from a finished key that crosses the step, PvP steps only from climbing past one while you're playing.

## v0.31.0

Post a highlight when you feel like it, and change the in-game settings in the game. Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Ask before a highlight goes unposted**: when What gets posted doesn't post a boss kill or rare or epic gear, a small box in game offers to, with **Post** and **Skip**. It covers every boss, not only the last one. On by default on Forever, off on Retail, with switches on the **In game** page.
- **Change the In game settings in game**: guild and group lines, the box above, reload reminders, the instant post pattern and saved history can now be changed under Esc, Options, AddOns (or `/wct options`). They apply right away and reach the app on your next /reload or logout. The newest change wins.
- **Hardcore deaths name the killer** again, from the game's death recap (or say falling, drowning and so on), in posts and in chat.

### Fixes and tweaks

- Guild and group lines go out at most one every 2 seconds and 8 a minute, so a backlog after combat doesn't flood chat. None are lost.
- Forever: a new rare or epic drop the game hadn't loaded yet no longer goes missing.
- Forever: chat text hidden during a boss fight no longer risks errors from the addon. Loot from the fight itself still isn't seen, the game doesn't allow it.
- A hardcore death firing twice, or feign death, no longer counts as a death.
- The addon works on its own (guild and group lines), ready for addon sites. Without the app it takes no data screenshots.

## v0.30.0

Followed items and more stream overlay options. Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Followed items**: a new tab to search Wowhead (or paste an address or id) and keep your own wish or BiS list per game. Getting one gives a Discord post, an ITEM FOUND! overlay alert and optionally a guild or group chat line, once each, at any quality. Switches sit in What gets posted, In game and the stream overlay. The list is sorted into categories, you can share it as a code with **Copy list** and **Paste list**, and on Forever you can also turn on the ready-made lists **Exceedingly rare and fun items** and **Leveling legends**.
- Stream overlay: new **DUNGEON COMPLETE!** alert on Forever when a dungeon's end boss dies, with its own on/off option.

### Fixes and tweaks

- Stream overlay: options only one game has now sit in their own **Forever only** and **Retail only** boxes, and your settings carry over.
- Stream overlay: rare alerts and highlights can be limited to Bind on Equip, like the Discord option. Rare alerts are limited by default.
- Stream overlay: the highlights box has its own background slider (**Highlights bg**), separate from the card's (**Card bg**). It starts at the value you already had.
- Legendary loot is only always posted when it can be worn. Materials like Elementium Bar no longer post, pop up or go to chat, unless you follow them.
- The **In game** page is tidier, and **Tell your guild or group** now always lists what can be written, each with a sample of its line.

## v0.29.0

More to post, from feedback on Reddit. Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Profession milestones**: a post when a main profession passes 75, 150, 225 or 300 skill on Forever, or reaches 100 on Retail (pick your own steps). They're highlights in the app and on the stream overlay too, and guild chat can announce them.
- **Battleground wins** can be posted to Discord (off by default, in the PvP column).
- **Rares: Bind on Equip only**, on by default: rare loot posts are now the world drops worth a shout, not every blue from a dungeon. Turn it off to post every rare like before.

### Fixes and tweaks

- Enchant names on Retail's Gear tab no longer start with a code like `|cnIQ4:`.
- The addon no longer misses loot on a game client that lacks the stacked-loot message.

## v0.28.2

Ready for Forever's launch. Update the addon with the app (it does this by itself) and /reload in game.

### Fixes and tweaks

- End boss kills are recorded on Forever again. Since 0.28.0 the addon took Forever for Retail (the Forever game has Retail's Mythic+ functions under the hood) and skipped them. Mythic+, keystones and ratings now only run on Retail.
- The addon's data screenshots are about 0.7 MB instead of 4 MB, so the game spends less time writing them at a ding or check-in. Quality 10 turned out to be the game's best quality, not its smallest; they now use the game's default.
- The Leveling tab's time to max level no longer disappears after you log out. The game reports 0 XP while logging out, which used to overwrite your real XP bar.

## v0.28.1

### Fixes and tweaks

- The Mythic+ **From key level** box no longer jumps while you type: a `1` used to turn into 2 before the next digit came (so typing 15 gave 25, or 40). It takes 1 now, which posts every key just like 2.
- Long class names in the character list ("Demon Hunter", "Death Knight") no longer run into the level.

## v0.28.0

Mythic+ runs on Retail. Update the addon with the app (it does this by itself) and /reload in game.

### New

- **Mythic+ runs** take the place of end boss kills on Retail's What gets posted page: a finished key posts the dungeon, the time, how far the key goes up (or that it went over time), your new rating and the group. Pick the lowest key level that gets a post (+10 by default) and tick **Timed only** to skip keys that went over the timer. Screenshots work like the other kinds.
- Every run is a highlight in the app and on the stream overlay, a timed key pops up as **TIMED!**, and guild/group chat can announce them (from the same key level).
- Who was there, under a Mythic+ run or boss kill highlight, shows each name in its class color. On Retail the addon checks your party's specs when a key starts, so runs say "Dreadus (90 Havoc)" instead of the class (and Discord's group list adds the spec too).

### Fixes and tweaks

- The mouse wheel over a character's highlights scrolls the page again (a short list used to swallow it). The same goes for every list inside a page.
- When a post should have had a screenshot but the game took none (the box was ticked after your last /reload, and the game only reads those settings then), the console now says so instead of posting quietly without it.
- End boss kills are no longer recorded on Retail. The list is Classic's dungeons and raids, so there it only ever caught old raids soloed for transmog. Forever keeps them as before.
- The app is 1 MB smaller: a few more .NET parts it never uses are left out.

## v0.27.2

A faster, lighter and safer release. Update the addon with the app (it does this by itself) and /reload in game.

### Fixes and tweaks

- The app uses far less CPU while it waits in the tray (about a tenth of before): checking whether WoW is running now takes one look at the running programs instead of six, and with the game closed it no longer checks your Screenshots folder every second (new pictures are still noticed right away while you play).
- The app cleans up after older versions: each update left about 8 MB of WPF files in your temp folder (`%TEMP%\.net\WoWCharacterTracker`). Those are removed now, and the Uninstall page removes the rest with the app.
- Syncs that find nothing new (the check every minute while you play, most instant posts) no longer read your saved files again or rebuild the character list, and an open Gear and bags tab stays as it is when its bags haven't changed.
- Wowhead icons and the tab logos are kept on your PC once downloaded, so the app starts quicker and shows them without a connection.
- The stream overlay does nothing at all while it's off: no Wowhead lookups for its highlights and no building of what it would show. Its sliders save a moment after you let go, not on every step.
- In game, the addon no longer reads all your gear's tooltips again after every bag change while looting: only when your gear, enchants or spec change (and every 5 minutes). Equipping a whole equipment set saves the character once instead of once per item.
- The addon's saved history no longer grows forever: it keeps every level-up, boss kill and everything else, but only the newest 300 loot, duels and battlegrounds per character. The duel and battleground records count those 300. Want it all? Tick **Keep everything** under **Saved history** on the In game page.
- Live data screenshots are read a little quicker (the picture is decoded once instead of twice for the login check-in).
- Settings, posted history and caches are saved so a crash or power cut can't leave them broken. A settings file that still can't be read (say, after editing it by hand) is kept as `config.json.broken` instead of being replaced, so your webhooks can be brought back; the console says where it is.
- If the list of what was already posted can't be read, the app starts that list over (nothing old gets posted again) instead of stopping all syncing for that game.
- A broken or half-downloaded picture no longer causes an error or a failed post: it's skipped and downloaded again.
- The "/reload to use the new settings" banner also goes away when the game crashed instead of closing normally.
- The item picture in loot and mount posts is drawn the same way as the app's own tooltips. Wowhead's drop-source lines are left out of it now too.
- The README is short now: what it is, how to install, and a quick tour. Every page and option is in the new [full guide](https://github.com/JDybeck/wow-character-tracker/blob/main/docs/GUIDE.md), with fresh pictures of this version.
- Under the hood: one connection pool for everything the app downloads, one place for WoW's colors, and one cache helper for Wowhead and Raider.IO.

## v0.27.0

### Fixes and tweaks

- The small **WoW Character Tracker** line under the stream overlay's card and highlights is now always shown, and 20% smaller so it stays out of the way. The **Our name** option is gone.

## v0.26.2

### Fixes and tweaks

- The app's Wowhead cache (`wowhead.json`) is about half the size, so it loads and saves quicker and the app uses a little less memory. It shrinks the next time the app looks something up.
- The app download is about 7 MB smaller (63 to 56 MB): parts of .NET the app never uses are left out.

## v0.26.1

### Fixes and tweaks

- The **ON** tag on a Discord webhook now sits centered in its row, in line with the buttons next to it.

## v0.26.0

Update the addon with the app (it does this by itself) and /reload in game: equipment sets, factions and mount icons need it.

### New

- **Forever is live**: the app looks for Forever in `_forever_` first. If you set it up on the beta folder (`_classic_beta_`), it switches to `_forever_` by itself once that's installed, and brings the addon along.
- **Equipment Manager sets on the Gear tab**: your sets show as chips above the gear (the one you wear marked *equipped*). Pick one to see its pieces in the slots: pieces in your bags or bank are grayed out with "in bags"/"in bank", pieces the game can't find are tinted red.
- **Alliance and Horde**: each character row gets a thin blue or red edge and a small faction crest on its portrait, and the open details glow faintly in the faction's color. A faction filter (Alliance / Horde chips) shows when you have characters on both sides. Older characters get their faction from their race.
- **New color themes**: Alliance (Stormwind blue and gold), Horde (Orgrimmar red and black iron), Darnassus, Undercity and Icecrown.
- **Every theme in both games**: Retail and Forever list all of them, so you can give Forever Midnight or Retail Classic gold. Each game keeps its own default and its own pick. The settings menu shows just your current theme; click it to pick from small swatches (names on hover).
- **A quick tour for new installs**: six short steps through the game tabs, setup checks, Discord, the pages and Settings. It opens by itself while the app looks new; the ? button in the header brings it back any time.
- **Sizes**: a Size slider for the whole overlay, plus its own width and height for the card (big enough to cover your chat box) and for the highlights. With a height set, the highlights box keeps its size and shows the newest lines that fit, so its text no longer jumps in OBS.
- **Colors**: presets (Class, Gold, Alliance, Horde, Arcane, Fel, Frost, Mono) or your own accent and background as hex codes.
- **Pick the card's stats**: item level, played, **played at this level**, gold, **talents** (like 31/20/0), zone, and on Retail the keystone and ratings.
- **Icons in the highlights**: the item's own icon for loot and mounts (framed in its quality color), and an icon per kind for boss kills, duels, Mak'gora, battlegrounds, deaths and rating milestones.
- **Mount posts show the mount**: like loot, the post has the mount's tooltip picture with its icon and a Wowhead link, also for mounts learned straight into the mount journal.

### Fixes and tweaks

- **Narrow windows**: the character list and details no longer cut things off. The RACE and PLAYED sort headers wrap instead of vanishing, the realm trims with the full name on hover, and long text in the details wraps or trims with a tooltip.
- **Slimmer setup checks**: Game folder, Addon and Discord are small chips above the Discord panel, one quiet line when everything is fine. Pick where they sit in Settings, Setup checks: Right (default), Top or Bottom.
- **Can't miss a missing folder or addon**: without a game folder the app asks for one in a big amber card over the pages, with Browse. A missing addon gets the same card with Install.
- The card and highlights can drop their border, and carry a small WoW Character Tracker line (you can turn it off).
- The alert (DING!, VICTORY!...) pops in about twice as fast.
- The Discord panel's **Test** button now posts "{character} sent a test message." instead of a made-up level-up.

## v0.25.4

### Fixes and tweaks

- Discord posts show **WoW Character Tracker** small in the footer, with the app's logo, next to the time.
- The posts' sender picture now shows the new logo (Discord had kept the old one cached).

## v0.25.3

### Fixes and tweaks

- **Clearer app icon at small sizes**: the taskbar, tray and title bar show a simpler WCT with the ring that's readable at those sizes; the full framed logo stays for large icons.
- Discord posts end with a small **WoW Character Tracker** line that links to the app's GitHub page.
- After an update Windows is told the icon changed, so the taskbar and Start menu don't keep showing the old one.

## v0.25.2

### New

- **New logo**: the WCT logo in the app's header, a new icon for the app (taskbar, tray, Start menu) and a new picture for Discord posts.

## v0.25.1

### Fixes and tweaks

- **Fixed the note box erroring in game**: showing the box (or having it open at login) gave an "attempt to call a nil value" error every moment on newer clients, and its buttons never showed. Comes with the updated addon, so `/reload` once.

## v0.25.0

Comes with the updated addon, so `/reload` once after the app updates.

### New

- **Character notes, now in game too**: every character has a Notes tab in the app for anything you want to keep track of (gear to farm, quests, plans). Type `/wct note` in game to see it in a box on screen, and click **Edit** in the box to change it right there.
  - Write it wherever is handy: the newest edit wins. The game gets the app's changes on `/reload`, and the app gets the game's when you `/reload` or log out.
  - Drag the box where you want it, then **Lock** it (its button, or `/wct note lock`). A locked box lets your clicks through to the game; `/wct note unlock` to move it again. It stays open across reloads until you close it.
  - Edit, Lock and the X only show while your mouse is over the box, so it's just your note the rest of the time (turn "Buttons only on mouseover" off in the addon's options to always see them).
  - Set how see-through its background is in the addon's options (below). Lost the box? Reset position there, or `/wct note reset`.
- **The addon has its own page in the game's options**: Esc, Options, AddOns, WoW Character Tracker (or `/wct options`). Show, lock or reset the note box, pick whether its buttons only show on mouseover, set its background opacity (it changes as you drag), and turn instant posting and the reload popup after a ding on or off. What the app decides (what gets posted, screenshots, chat announcements, reminders) is listed there too, read-only.

### Fixes and tweaks

- **Played time fits**: the last seen column is wider, so long played times (100+ days) aren't cut off.

## v0.24.5

### New

- **Played time in the character list**: each row shows the character's total time played in small text under the last seen time.
- **Notes tab for every character**: a notepad in the character details for anything you want to keep track of. Saved as you type, kept in the app's settings.

### Fixes and tweaks

- **Column names line up with the rows**: the headers (class, level, item level, gold, last seen) sat a few pixels to the right of what's below them, because the list reserves room for its scrollbar. They now match.

## v0.24.4

### New

- **Only the first boss kill per character**: an end boss is posted the first time each character kills it, not every run after (farming Stratholme or Molten Core no longer fills the channel). On by default; turn off "First kill only" under End boss kills on the What gets posted page to post every kill again. Every kill still shows in the app's highlights.

## v0.24.3

### New

- **Forever's new dungeons count as boss kills**: killing the last boss of The Hall of Thanes (Durgen Dirgehammer), Ruins of Lordaeron (Rath'mael), Excavation Site: Wetlands (Relic Guardian), City of Dalaran (Shade of the Archmage), Alcaz Prison (Blazeroar) or Shaper's Terrace (Nanaya) is now posted like any other end boss. More are added as Forever's dungeons and raids come out. Comes with the updated addon, so `/reload` once.

### Fixes and tweaks

- **Stratholme's two sides are told apart**: Balnazzar ends the Living side and Baron Rivendare the Undead side.

## v0.24.2

### Fixes and tweaks

- **Guild and party announcements fixed**: with announcements on, every level-up was called out as "Reached max level"! Now only the real one is. The addon also stops taking screenshots for moments that won't be posted. Comes with the updated addon, so `/reload` once.
- **Under the hood**: the app and the addon were cleaned up so each rule lives in one place (which webhooks take a character, what each game has, event texts, how events are recorded), with tests that keep the addon and the app in step. Nothing else should look different.

## v0.24.1

### New

- **Enchant tooltips on Forever too**: Forever only shows an enchant's stats ("Stamina +2"), so the addon now also saves the enchant's id and the app knows which enchanting spell it is. Hover it for Wowhead's tooltip, click for its page, on Retail and Forever. Comes with the updated addon, so `/reload` once.

### Fixes and tweaks

- **Game tabs stay put**: the Retail and Forever buttons always sit in the middle of the header, a longer status line under the title no longer moves them.

## v0.24.0

### New

- **Enchants under your gear**: each item on the Gear and bags tab shows its enchant right under its name in green, like "Nature's Fury" under a ring, instead of in a separate list. The "Enchant Ring -" part is left out, the slot already says that. Hover an enchant to see what it does (Wowhead's tooltip, like items), click it to open its Wowhead page. Works on Retail and Forever for enchants the game names; ones it only shows as stats ("+41 Agility/Strength & +115 Stamina") have nothing to look up.

## v0.23.1

### Fixes and tweaks

- **Tidier gear effects**: the Equip: and Use: lines on the Gear and bags tab are folded away under "Effects (N)", click to open. Each item shows once with all its lines, multi-line effects keep their line breaks, and cooldowns read "1 Min 30 Sec" instead of game codes.
- **Catalyst note on Retail**: set bonuses on Retail say that catalysted items may not show properly.

## v0.23.0

### New

- **Set bonuses, effects and enchants next to your gear**: the Gear and bags tab now lists the sets you're wearing (like "4/5") with each bonus and how many pieces it needs, the active ones lit green, every Equip: and Use: effect on your gear, and your enchants. It reads the game's own tooltips, so catalysted pieces that count for a tier set count here too, and tier bonuses show for your spec only. Works on Retail and Forever. Comes with the updated addon, so `/reload` once.
- **Spec icons**: the class column shows your spec's icon (Blood, Fury, Devourer, Feral Combat...), or the role icon when the spec isn't known yet.
- **Click a page tab again to start it over**: clicking Characters while you're on it closes the open character, resets the filter and scrolls to the top. Items clears the search and filters. The other pages scroll back to the top.

### Fixes and tweaks

- **Gear and bags opens faster**: the gear and bags show right away and bank tabs fill in after, empty slots are a count ("12 free slots") instead of hundreds of empty boxes, and item tooltips are only built when you first hover them.
- **Crests and talents look like items**: hovering a crest, a talent or a looted item in the highlights shows the same game-style tooltip as items in your bags, and clicking it opens its Wowhead page.
- **Easier to read crest tooltips**: the description keeps its paragraphs and list lines instead of running together, and the cap line is gone.

## v0.22.0

### New

- **Tell your guild or group** (In game page): the addon can write a line in guild and/or party/raid chat when you level up, hit max level, kill an end boss, loot an epic (as a clickable link), get a mount, win a duel, Mak'gora or battleground, reach a rating step, or die in hardcore. Pick which. Messages wait until you're out of combat, and boss kills don't list the group. Off until you turn it on.
- **Battlegrounds**: wins and losses are tracked (with the updated addon), shown as highlights, as a record on the stream card, and a win pops VICTORY! on the stream.
- **Sort your characters**: click CLASS, LEVEL, ITEM LEVEL, GOLD or LAST SEEN to sort, click again to flip. Race, played time and rating (Retail) sort from next to CHARACTER. Remembered per game.
- **Role icons**: tanks, healers, and damage dealers split into melee, ranged (bow) and caster. Forever characters get one from their top talent tree.

### Fixes and tweaks

- **Stream card and highlights no longer cut off**: as a single source (`?only=card`, `?only=highlights`) the part is scaled up to fill the source, but the page only kept its unscaled height, so everything below the first lines was cut away in OBS and Streamlabs. Now the whole part shows.
- **Fast with lots of characters**: with 60+ characters the app froze for 10 seconds or more at startup and again when opening Items. Now the Items list is only built when you open it and only draws what's on screen, a character's gear, bags and icons load when you open that character, and Wowhead lookups run in the background. Startup went from about 30 seconds of work to 2 on 64 Retail characters.
- **Realm filter under the page tabs**: with many realms the filter chips pushed the Characters, Items... tabs off screen. The chips now sit at the top of the Characters and Items pages and wrap onto more lines when needed.
- **Stream highlights show losses too**: duel and Mak'gora losses now show in the highlights box, the same lines as in the app.
- **Loot is a highlight right away**: loot that isn't posted used to wait for /reload before it showed. Now it comes in live like everything else.
- **Same picture everywhere**: Discord posts showed a race portrait for Retail characters while the app showed their real render. One rule now picks the picture for the app, posts and cards. The post sender is always the Character Tracker logo, with the character's picture in the post.
- **Smoother start**: the window fades in once it's ready instead of stuttering.
- **Test alert fills the highlights too**: each test (boss kill, loot, duel...) also puts its line in the highlights box for a few seconds, so you can place the highlights source without waiting for real loot.

## v0.21.1

### New

- **In-game portrait on every post** (Forever): dings, boss kills, loot and the rest now show the character's in-game portrait as the thumbnail, like character cards and talent posts already did. Characters set to Standard keep the standard picture.

### Fixes and tweaks

- **Missing ding screenshots fixed**: a screenshot taken mid-fight could be overwritten by the tracker's own data shot when the fight ended in the same second (the game names screenshots by the second), so the post went out without a picture. Shots now always land in different seconds. Comes with the updated addon, so log in (or `/reload`) once.

## v0.21.0

### New

- **Your ratings** (Retail): a character's overview shows its current Mythic+ score and PvP ratings (2v2, 3v3, RBG, Solo Shuffle, Blitz), each with its icon. Only brackets you have a rating in show up, and nothing shows on Forever. The stream card lists them under the keystone too. They come with the updated addon, so log in (or `/reload`) once.

## v0.20.0

Alerts, a clearer card, and a pile of small things.

### New

- **Alerts, not just DING!**: the stream alert now pops up for your other big moments too, each in its own colors: **MAX LEVEL!** with turning light rays, **VICTORY!** for an end boss or a duel win, **LEGENDARY!**, **EPIC LOOT!** and **RARE LOOT!**, **NEW MOUNT!**, **MAK'GORA!** in blood red, a calm gray **R.I.P.** for a hardcore death, and **MILESTONE!** for Mythic+ and PvP rating steps. Pick which ones under **Alerts** in the Stream overlay panel (rare loot is off by default). **Test alert** shows the next kind on each click. The address for just the alert is now `?only=alert` (`?only=ding` still works).
- **Card and highlights each have a job**: the card is the character right now, with its stats on the left (item level, played, gold, your Mythic Keystone on Retail, duel and Mak'gora records) and its leveling on the right (last level, the ones before, today). Without level times the stats get the card. The highlights box is what happened lately. The card's top line has race and spec too.
- **What the overlay counts**: three choices at the bottom of the panel, the one in use highlighted: **Start counting now** (shows since when; click again to restart), **Today** (since midnight, starts over by itself) and **All**.
- **Your Mythic Keystone** (Retail) in a character's overview and on the stream card: level and dungeon.
- **Post talents to Discord**: next to the Wowhead talent calculator link, posts the build on its own (level, race and class, points per tree, the talents picked and the Wowhead link).
- **Items: leave a place out**: click **Equipped**, **Bags** or **Bank** to show only that place, click it again to leave it out instead (red and crossed out), and once more for everything.
- **Find it in Windows search**: the app adds itself to your Start menu, so typing "WoW Character Tracker" finds it. The Uninstall page removes the shortcut with the app.
- **Icons for stats and places**: each stat in a character's overview and on the Discord character card has its icon (Strength, Agility, Crit...), and the last zone says what kind of place it is: dungeon, raid, battleground, city, town or the open world. The place kind comes with the updated addon; capital cities show right away.
- **Your in-game portrait in Discord**: on Forever, talent posts and text character cards use the portrait you picked in the app (the one from the game) instead of the standard race picture.

### Fixes and tweaks

- **The alert's glow no longer ends in a box**: on its own source the alert leaves room for its burst of light, and the edges fade out softly.
- Mythic+ and PvP rating only show up as overlay options while you're streaming a Retail character.
- **Clearer buttons** in the Stream overlay panel: they have a frame now and light up on hover.
- **Hover for info**: tooltips come up quicker (0.3 seconds) and stay longer, and the stream options all say what they do.
- **Updates are hard to miss**: a filled **Update to v...** button at the top, and a bolder banner that says what Update now does.
- **Screenshots that went missing**: when the game doesn't take an event's screenshot (it seems to happen when you ding mid-fight), the addon now tries again right after combat, and the app waits for that later picture instead of posting without one. The addon keeps a short log of its last shots for troubleshooting.
- The **made by / tip** line stays in view at the bottom of the right column, the panels scroll above it.
- The Discord panel's webhook steps fold away behind **How do I make one?**.
- README: a table of contents, and fresh pictures.
- The webhook help (the round **?**) also shows while you add another webhook, not only before the first one.
- **A smaller download**: the exe is about 14 MB smaller (60 MB instead of 73). The tray icon no longer pulls in a whole second UI toolkit, and Windows' translations for languages the app doesn't use are left out.

## v0.19.0

The streaming release.

### New

- **Stream overlay panel**: all the stream settings now have their own panel between Discord and the console (fold it away by clicking its title). Turn the overlay on there, copy its addresses, preview it, send a test ding and open the text files.
- **Place each part on its own**: copy the address of just the **card**, just the **highlights** or just the **DING! alert**, and add them as separate Browser sources. A part on its own fills its source, so resizing the source in OBS resizes it. Or one address for everything.
- **Background**: a slider from see-through (just the text) to solid.
- **Choose what shows**: level times, today's levels, the duel record, the Mak'gora record and highlights, each on or off. For highlights, pick which kinds count: loot, boss kills, mounts, duels, Mak'gora, deaths, Mythic+ and PvP rating.
- **Duel and Mak'gora records** on the card (won and lost), and in `duels.txt` and `makgora.txt` for text sources.
- **Start from now**: the overlay only counts what happens from that moment (records, highlights, level times), handy for a fresh stream. Everything is still tracked in the app, and **All time** brings it back.
- **A WoW-style DING!**: gold lettering with a dark edge, an ornament line and the level in the game's yellow.

### Fixes and tweaks

- The right column (Discord, Stream overlay, console) scrolls as one when it doesn't fit, and the console keeps a readable height. No scrollbar when everything fits.
- A small **tip** link next to the credit in the corner.

## v0.18.0

### New

- **Pick the corner** for the data grid on the **In game** page: top left (as before), top right, bottom left or bottom right. The app finds it in any corner, so changing it never loses a post.
- **Color themes**: pick a palette per game under Settings. Retail: Midnight (the current expansion), Void arcane and Silvermoon. Forever: Classic gold, Forever wisp, Emerald Dream and Blackrock ember.
- **Characters in frames**: each character in the list sits in its own box with a sharper edge in the theme's color, brighter on hover and when open.
- **Switch animation**: switching games sends a blue wisp flying to Forever, or a void orb to Retail. It plays once, in the tab strip.
- **Turn a game off**: only play Forever (or only Retail)? Untick **Track Retail** (or Forever) under Settings. The app then doesn't look for that game, read its data or install the addon there. Its tab stays, with a button to turn it back on, and a button to remove the addon from that game if it's still installed. Nothing is deleted otherwise.
- **Stream overlay and text files** (Settings, Stream overlay): a page for an OBS or Streamlabs Browser source with the character you're playing, its latest level times, today's levels and highlights, and a big **DING!** alert when you level. Add `?only=ding` for just the alert, `?scale=1.5` to make it bigger. Text files with the same info (level, last level time, today...) for Text sources. Only your PC can open the page.
- **Animations**: a character's details unfold when you open them, pages slide in from the side of their tab (Characters, Items, What gets posted, In game), and so does the game when you switch between Retail and Forever. Untick **Animations** under Settings to have everything switch instantly (the tab orb too).
- **Test ding** next to the stream overlay settings shows the DING! alert in OBS right away, to set it up without leveling.

### Fixes and tweaks

- **Faster instant posts**: the addon's data screenshot is saved as a high-quality JPEG instead of PNG (a fraction of the size, and much quicker for the game to write), and the app notices it the moment it's written instead of checking every half second. In tests a shot was picked up 70 ms after the game finished writing it, where it used to take 0.3 to 0.8 seconds.
- The grid's label is now one small line ("Character Tracker /wct"), and you can hide it.
- More reliable grid reading: a busy game scene below the grid could make a shot unreadable at some resolutions; the app now measures the grid from its clock row only.
- Animations no longer replay on the open character every time the list refreshes.
- A gold bag next to the total gold, instead of a card.
- Forever portraits are replaced in place (one file per character, swapped in whole), and a check-in screenshot the app couldn't read is deleted instead of staying in your Screenshots folder.
- The test characters' surname is TESTCHAR, so their posts can't be mistaken for real ones.
- README: new pictures (a real level-up post, the four Forever themes, Items, settings, Uninstall, the stream overlay) and a Streaming section that walks through the OBS setup.
- **Picking the game folder is clearer**: Browse asks for your World of Warcraft folder (or the game's folder inside it) and starts there. Any folder inside them works too, picking the other game's folder finds the right one next to it, and when it can't, it says why (like "This World of Warcraft folder has _retail_ but no _classic_beta_. Is Forever installed?").

## v0.16.0

### New

- **Item tooltips look like the game's and Wowhead's**: dark box, quality colors, yellow item level, green effects, class colors, the slot and type on one line ("Two-Hand ... Mace"), and coins in their colors.
- **Items by type**: the Items page has type chips next to the place chips: Gear, Consumables, Trade goods (reagents, trade goods, gems, recipes), Quest and Other. The addon tells the app each item's type, so /reload once after updating.
- **Duel opponents**: duel and Mak'gora posts and highlights say who you fought, like "level 21 Orc Warrior" (when the game could see them: target, party, nameplates, or when they challenged you). Their spec isn't available to addons.
- A **Feedback** button at the top opens the Discussions page.

### Fixes and tweaks

- Retail's fifth bag shows as **Reagent bag**.
- **Wowhead talent link fixed** for Forever: it now opens with your points filled in (Wowhead's link format needed a "v2").
- README: pictures of where to make a webhook in Discord, and that you can share a channel with friends or make your own.
- Switching between Retail and Forever is much lighter: each game keeps its Characters and Items pages instead of building them again, so a switch takes a few hundredths of a second instead of up to 3 seconds of heavy CPU (Retail was the worst). Memory no longer grows with every switch.
- Icons and portraits are loaded once and shared, instead of downloaded and decoded again every time a page shows them.
- The tab colors change in one go instead of fading color by color (the fade redrew the whole window many times).
- Posts from test characters are marked: the name gets [TESTCHAR] and the post says it's a test character, so nobody in the channel takes it for real.

## v0.15.1

### Fixes and tweaks

- Item tooltips in the app read properly again: lines that ran together ("Binds when picked upTwo-HandMace") are split, the damage and speed share a line, and the sell price shows its g/s/c.

## v0.15.0

### New

- **Uninstall**, at the bottom of Settings: shows everything the app and the addon created on your PC (the app, the addon in each game, your character data in each game, settings and caches), with every path and size, and you pick what goes.
- Presets for the usual choices: **Keep my data** (removes the app and the addon, keeps your characters and settings), **Remove everything**, and **Only the app**.
- Afterwards it lists what was removed (and why, if something couldn't be), then closes and removes itself. It also takes the app out of Windows startup.
- It waits for the game to be closed, since the game writes the addon's saved file again when it exits.

## v0.14.0

### New

- **Items**: a new page with everything your characters carry (worn, in bags and in the bank), with icons, in one list per server. Search by name to see who has what, and where, or show only what's equipped, in bags or in the bank.
- The character details are in tabs now: **Overview**, **Gear and bags** and **Leveling**.
- **Gear and bags**: what the character wears, laid out like the character window, its bags slot by slot, and its bank as of the last time you opened it. With icons, quality colors and Wowhead tooltips. Needs the updated addon and a /reload (or logout).
- **Leveling**: average, fastest and slowest level, a chart of your level times, how your item level and professions grew while leveling, and your duel and Mak'gora record.
- Forever: the played time left to max level at your recent pace. It counts that later levels need more XP, and that monsters give more XP the higher you get.
- On a flight path, when your bags or gear changed since the last save, a small box in game offers a /reload so the app's items get up to date (you keep flying). Once per flight; switch it off under What gets posted.
- A reminder in chat to /reload when your bags or gear changed since the last save: after the bank, mailbox, a vendor or the auction house, when you leave a dungeon (at most every 10 minutes), and every 30 minutes. Switch it off under What gets posted.
- A new **In game** page holds what the addon does in game besides posting: the reload box on flight paths, the chat reminder and advanced combat logging.
- Forever characters get their own portrait in the app (the picture your unit frame shows), taken from the addon's check-in right after you log in. Unit frame addons don't change it, since the addon asks the game for the portrait itself. Each character can switch between In-game and Standard (Overview tab). Discord posts keep the race portrait.

### Fixes and tweaks

- Items update when you /reload or log out (the game only saves then). The app says so, shows when and where each character was last saved, and the console notes each logout or /reload.
- Boss kills in the highlights say who was in the group; hardcore deaths say how much played time and gold went with them.
- Total played for the characters you've filtered on, next to the total gold.
- Click any item (gear, bags, bank, Items page) to open it on Wowhead.
- The Items page shows its items in as many columns as the window has room for.
- Updating the app shows each step in the banner: the download with its progress, checking it, putting it in place, restarting.
- The slot under the weapons says Relic for Paladins, Druids and Shamans, Ranged for everyone else.
- Lost duels and Mak'goras are recorded too, and running away from a duel. They show in the highlights and the duel record ("Duels: 5 won, 2 lost"), but only wins are posted.
- The realm shows its region when it's known, like "EU · Tarren Mill".
- Opening Test characters (and the list in general) is quicker: the details are only built for the open character and tab.
- The README shows the Gear and bags tab.
- The page tabs and the character details tabs are boxes with icons, the open one filled in the tab's colors.
- The (i) next to the settings says what reaches the app right away and what waits for a /reload or logout (loading screens don't count).
- Retail's character window has no Ranged slot, so the app doesn't show one there.

## v0.13.0

The app and the addon now share one version number, starting here.

### Fixes and tweaks

- Under the hood: a cleanup pass through the app and the addon, so they're easier to keep working. Nothing changes in what gets posted.
- Removing a webhook asks right in its row instead of a Windows dialog, like removing a character. Deleting a tag (right-click it in a webhook's options) no longer asks in a Windows dialog either.
- A ding the addon can't time (no starting point for the level) is logged right away without a time, instead of waiting for the game to answer /played.
- /wct no longer stops at a level that was logged without a time.
- /wct debug is shorter and saves what's useful now: played time, /played requests, errors, talents and names.
- The epic loot Test posts Sul'thraze the Lasher (Arcanite Reaper is only rare).
- Items Wowhead's Forever database doesn't have yet (like raid gear) get their tooltip picture from its Classic database instead.

## v0.12.4

### New

- Loot posts show the item like its Wowhead tooltip, as a picture: icon, name in its quality color, item level, damage and speed, stats, green Equip lines and the sell price in coins. A screenshot, if any, comes right under it in the same post.
- New switch on What gets posted: **Advanced combat logging** turns the game's own setting on (or off again) at your next login or /reload.

### Fixes and tweaks

- Fixed level-ups (and other moments) not being recorded at the ding on Forever: the game hides some numbers like your stats from addons at moments like a ding, and reading them made the addon give up on the whole event. Those numbers are now skipped, and one detail that can't be read never stops an event again.
- Level times no longer depend on the game answering the addon's /played requests: the played time at logout carries over to the next login, and a brand new character starts at 0.
- The Addon card no longer offers to "update" to an older addon when a newer one is installed.
- /wct debug also saves the addon's /played requests and answers.

## v0.12.3

### Fixes and tweaks

- Level-ups post right at the ding. The addon used to wait for the game's answer to its /played request, and when that answer went missing it asked again 15 seconds later, so some posts (and their screenshots) came late. Now it times the level from the played time it already knows, and the answer only fine-tunes the next level's start.
- Clearer console: each instant post's line says how long it took to reach Discord and where the time went, e.g. "In Discord 3s after it happened: the game sent it after 1s, then 2s for the screenshot and upload."
- Level-ups read "dinged level 12 in 21m 40s" in the console and status line.

## v0.12.2

### New

- Changing settings while the game runs shows a banner at the top: type /reload in game to use them. It goes away by itself once the game has loaded them (after a /reload, a new login or closing the game).

### Fixes and tweaks

- The Game folder, Addon and Discord cards use two lines in narrow windows instead of cutting the text off (the full text is in the tooltip).
- The console says how long an instant post took to reach the app, to see where the time goes.

## v0.12.1

### New

- Post any highlight (loot, boss kill, mount...) to Discord from the character details, with the small button at the end of its row.
- New screenshot option: hide the whole interface for the shot (like Alt+Z), so it's just your character and the world.
- A settings menu (the gear at the top) with Open with World of Warcraft, Test characters and a new switch to keep the window open when the game closes.

### Fixes and tweaks

- Level-ups that aren't posted still reach the app right away, so the level history stays current without a /reload (same for boss kills, mounts, duels and rating steps). Loot that isn't posted still waits for /reload, to keep the corner flicker down.
- Looted items link to Wowhead in the post's text too.
- With the game closed, the app stops its once-a-minute check of the saved files and keeps showing the last known state.
- Every level gets logged:
  - Level 1 to 2 is always timed (level 1 starts at 0 played), even on a brand new character or when the addon was installed after level 1.
  - A /reload or logout right after a ding no longer loses that level; the addon catches it up at the next login.
  - If the game doesn't answer the ding's /played request, the addon asks again.
  - A ding with no starting point (addon installed mid-level) is still logged, with the time shown as "?".
- Fixed reaching max level: the addon hit an error and didn't log it.
- Sync now shows that it's working (the icon spins) and the console says what it read and posted.
- Remove from list asks right in the character details instead of a Windows dialog.
- Narrow windows: the top bar no longer puts text behind the buttons, and the character list keeps room for names.

## v0.12.0

### New

- Max level has its own switch instead of always being posted.
- Copy settings / Paste settings: share your What gets posted settings as a code, so friends can use the same ones.

### Fixes and tweaks

- What gets posted is laid out more cleanly: the level rule lines up in one column, Test buttons look like the other chips, and Post screenshot only shows once Screenshot is on.
- New default rating steps: Mythic+ 2000, 2500, 3000, 3500, 4000 and PvP 1800, 2100, 2400, 2700 (old defaults are updated). A step posts once per season, only when you climb past it.
- The page and the Discord panel start at the same height.

## v0.11.0

### New

- Retail characters show their actual character render in the list, on the card and as the Discord sender picture. Needs one login with the updated addon.
- Logging in on a game switches the app to that game's tab, with the character picked.
- The game tabs show the game's logo: the current expansion (Midnight) for Retail and Forever's own. They're downloaded from Warcraft Wiki the first time and kept on your PC.
- New posts: duels won, Mak'gora won (Forever), Mythic+ rating and PvP rating milestones (Retail, steps you pick). Duels and Mak'gora can have screenshots.
- Character stats (strength, armor, crit and so on) in the details and on the card.
- Retail: **Open in Wowhead talent calculator** opens the character's build.
- Forever talents are split into the class's three trees, like "Holy 0 / Protection 0 / Retribution 16", and the tree with the most points shows as the spec. Each talent you picked is saved too and shown with its icon and rank in the character details and on the card.
- Forever surnames: the full name (Ronnie Raket) is stored and shown. What gets posted has "Name in posts": full name, first name or surname, for posts and character cards. Party members in boss posts get their surname too.
- The app updates the addon in your game folders on its own when the app is newer. Installing it the first time still waits for your click.
- "Check for updates" next to the version under the title, and it says what it found (up to date, or the new version). The app also checks again every 6 hours while it runs.

### Fixes and tweaks

- Screenshots go out at full size first, so boosted servers get the full picture. If Discord says one is too big, a smaller copy is sent instead of none.
- Long names no longer run into the Class column; the TEST/HARDCORE tag sits next to the realm.
- The README has screenshots.
- Under the hood: the app and the addon are reorganized into smaller parts with one job each. Nothing changes in how they work.
- Fixed the "blocked from an action" error at login on Forever: the addon no longer listens to the combat log, which newer clients keep from addons. Hardcore death posts don't name the killer anymore because of that.
- Fixed the class showing twice ("Warrior Warrior") for characters without a spec.
- The Wowhead talent link shows right after login. Forever's opens Wowhead's Forever calculator with your build filled in.
- Forever uses Wowhead's Forever database, so Forever-only talents get their names and icons.
- Stats and talent picks show after a /reload, not only after logging out.
- What gets posted is laid out in three columns: General, PvE and PvP.
- Forever talents: read from Forever's talent trees (it has no classic talent tabs), e.g. "Holy 7 / Protection 3 / Retribution 0". Talents also update again after the first save.
- If the game ever blocks the addon ("blocked from an action"), the addon says in chat which function the game blocked and notes it, so it can be fixed.
- /wct debug saves what this client's talent, guild and name functions return, to sort out talents and surnames on Forever.
- The reload popup is only set up when it's used (less risk of "blocked from an action" errors).

## v0.10.0

### New

- Post to Discord sends the character card as a picture, with crest, profession and item icons and quality colors, in the tab's theme.
- The gear next to Post to Discord picks what the card shows: item level, played, gold, crests, professions, talents, guild, last seen, levels, highlights.
- Guilds are stored and shown in the character details (and on the card if you turn it on). Needs the updated addon.
- Item and mount names in posts link to Wowhead, and professions get an emoji.

### Fixes and tweaks

- Posts use the character's portrait as the webhook picture.
- The small data grid in the corner now has a "WoW Character Tracker" label next to it, so it's clear what it is.
- The app asks before installing or updating the addon: the Addon card shows Install or Update, and nothing is written to the game folder until you click it.

## v0.9.1

### Fixes and tweaks

- Fixed updating: the new version now waits for the old one to close instead of quitting right away, and the old one no longer shows a .NET error while closing.

## v0.9.0

### New

- Each game tab has its own look: Retail is Midnight violet, Forever is classic gold.

### Fixes and tweaks

- Highlights: "Looted" is plain white and the item has its quality color (mounts too, once Wowhead answers).
- The (i) commands icon is centered.
- Releases and updates now come from the main repo (github.com/JDybeck/wow-character-tracker).

## v0.8.0

### New

- Icons: crests and looted items use their real icons from Wowhead, with tooltips. Professions have their icons too.
- Gold shows as gold, silver and copper coins. Under 100g the list also shows silver, under 1g silver and copper.
- Test characters: a switch at the top adds three made-up Forever characters to try the app without playing.
- The app checks for updates on start, and there's a button for it. Updating downloads the new version and restarts.

### Fixes and tweaks

- Crests come from the game's Crests section, so only this season's crests show up.
- Gold is kept when logging out (the game reports 0 gold during logout).
- The live data grid is much smaller (about 320 x 28 px instead of 640 x 120).
- Clicking the open character's row closes its details.

## v0.7.0

### New

- Gold per character, and the total for the realm (Retail) or ruleset (Forever) you've filtered on.
- Retail crests in the character details.
- Reaching max level and looting a legendary are always posted, with extra flair.

## v0.6.1

### New

- New "Hide chat in screenshots" option.
- Test buttons for every kind of post.

### Fixes and tweaks

- Fixed: on Classic-based clients like Forever, the addon could block Esc and show "blocked from an action" after a ding.
- Data grids wait until combat ends. Your screenshot of the moment is still taken right away.
- Talents aren't shown until there's something to show (level 10).
- The addon is called WoW Character Tracker in the AddOns list.

## v0.6.0

### New

- Boss kill posts list the group (name, level, race, class).
- Skip boss posts when someone in the group matches a pattern, so friends don't all post the same kill.
- Your own tags on characters, and webhooks that only post for some tags.
- Post a character card to Discord from the character details.
- In-game command is now /wct. The (i) icon in the app lists the commands.

## v0.5.0

### New

- Instant posting through a small data screenshot (the chat log only gets written when the game closes).
- The app waits in the tray and opens when you start WoW.
- Webhooks can be switched on and off per game, and limited to Forever rulesets.
- Filter characters by realm or ruleset. Remove characters from the list, rename webhooks.
- New logo.

## v0.4.0

### New

- Retail and Forever tabs, each with its own game folder and settings.
- "What gets posted" page: level rule, rare and epic loot, mounts, end boss kills, hardcore deaths, screenshots.

## v0.3.0

### New

- The companion became a window app with your characters, a webhook list and a console.

## v0.2.0

### New

- First release: posts level-ups to Discord.
