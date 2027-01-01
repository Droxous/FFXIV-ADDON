# Tireless

Does quests, dungeons and daily activities in FINAL FANTASY XIV for you, one after another, and keeps going when something fails.

Tireless is a plugin for [XIVLauncher](https://goatcorp.github.io/) and Dalamud. It is a fork of [Questionable](https://github.com/PunishXIV/Questionable) and has everything Questionable does, including all its quest paths. On top of that it plans a whole session and recovers from problems by itself.

> [!WARNING]
> Automation breaks the FINAL FANTASY XIV user agreement. Your account can be suspended or banned for using this. Use it at your own risk.

> [!NOTE]
> The new parts were checked with automated tests, but **not yet in the game**. Watch your first runs, and see [what hasn't been tried](#not-tried-in-the-game-yet).

## What it adds to Questionable

**A plan for the whole session** (`/tireless plan`). Put goals in the order you want them done:

| Goal | What it does |
|---|---|
| Quests | Your priority quests, then the story, like the Start button |
| Level a job | One job, or all of a role, all crafters, all gatherers or everything together. Combat jobs one after the other, then crafters and gatherers, each with its own quests on the way. Unlocks jobs you don't have yet and makes their gear sets, as far as the story allows. Runs the best dungeon a job can do with NPCs, again and again. Uses FATEs where no dungeon fits. Miner and Botanist gather, crafters craft, and Fisher goes ocean fishing. |
| Dungeon | One dungeon with Duty Support, as often as you like, or until an item you want has dropped |
| Better gear | Gets a job to the item level you pick, with job quests, vendors, company seals, tomestones, crafting and dungeons with NPCs |
| Weekly tomestones | The best dungeon at the highest level, until you have the week's limited tomestones |
| FATEs | Travels between the zones for your level and joins FATEs |
| Hunt bills | Takes the bills at the hunt boards and hunts the marks |
| Hunting logs | Fills the hunting logs of your class and your Grand Company, with the enemies in dungeons too, and gets you promoted when you have the seals |
| Wondrous Tails | Gets the week's journal from Khloe, runs the duties in it that you can do alone, and hands the full journal in |
| Side quests | Unlocks dungeons, flying, jobs and more, with the quests needed first. Or any side quest for your level. All expansions or just one. |
| Society dailies | Today's quests of the allied societies you ticked |
| Custom Deliveries | This week's deliveries, through Satisfy |
| Grand Company missions | The day's supply and provisioning missions: crafts, gathers and fishes what they ask for and hands it in for EXP and seals |
| Collectables | Crafts or gathers collectables for your level and trades them in for scrips and EXP |
| Aetherytes | Attunes to every aetheryte and aethernet shard you are missing, in all zones you can teleport to |
| Sightseeing log | Goes to the spots of the sightseeing log and does their emotes, at the time of day and in the weather a spot needs |
| Buy items | Buys an item until you have enough, or whenever a currency is nearly full, through Tireless Shopper. Pays with gil, seals, tomestones, scrips and more. |
| Gather items | Gathers an item until you have enough, through Gather & Chill |
| Catch fish | Catches a fish until you have enough, through Feesh |
| Ocean fishing | Takes the boat that leaves Limsa Lominsa every two hours, through Feesh. The goals below it go on in between and make way in time. |
| Craft items | Crafts an item until you have enough, through Artisan. Buys and gathers the materials and crafts the parts first. |
| Levequests | Takes levequests for any job, does them and hands them in, until your allowances run out. Those for fighters end at level 58 |
| Cactpot tickets | Plays the day's three Mini Cactpot tickets. Once a week it collects your Jumbo Cactpot prizes and buys three new tickets. |
| Treasure maps | Opens the maps in your bags that one player can do, and gathers a new one every 18 hours through Gather & Chill |
| Command | Runs chat commands and leaves your character to another plugin for a while |

- Before you start, the plan window shows what the plan is going to do, and about how long it takes going by your earlier runs.
- Things that are close to each other are done together: side quests start with the nearest one, and other goals finish what they can do in a zone before a quest leads away from it.
- `/tireless test` opens the test page. It tries everything a plan can do once, one after the other, and shows what worked. The results are in the problem report.
- Before you leave it alone, the plan window lists what would stop it: missing plugins, full bags, little gil, goals that can't run.
- **Ready-made plans** gives you lists to start from, sorted into sections: everything, story, combat jobs, professions, unlocks, side quests, daily and weekly, gil and scrips, and logs. Unlocks and side quests can also be done for a single expansion.
- Each goal can have a limit: a number of times, minutes, or a level. Ready-made plans level up to the level you pick.
- When a goal can't go on, the next one gets its turn, and the first one is tried again later.
- When the story needs a higher level, it levels up first and then goes back to the story.
- Between rounds it equips better gear, repairs, eats food for the extra EXP, extracts materia and sends out your retainers.
- When your bags fill up, it can hand in dungeon gear at your Grand Company for seals. This is off at first: AutoRetainer decides what is handed in, so check its list of protected items before you turn it on. JunkAway can sell what you don't need at a vendor the same way, by the rules you set in it. That is off at first, too.
- It can start by itself every day, after the daily reset or at a time you set.
- `/tireless log` shows the last run on one screen: levels, quests, duties, FATEs, gil, deaths, problems and the time lost to them.
- The plan can run on each of your characters in turn.

**Runs that keep going overnight** (Settings > Overnight):

- The game no longer logs you out for being idle while a run or plan waits.
- When it can't get somewhere, it tries up to several other ways: again, another spot nearby, walking instead of flying, starting over from the aetheryte.
- When it walks into an invisible wall, it notices within seconds, goes around, and avoids that spot from then on.
- It remembers which way worked for a spot and uses that one next time.
- A step that fails is done again. If the run still stops, it starts again by itself, with longer and longer waits.
- When a quest step fails, press **Show me** and do the step yourself once. It remembers the way you went and whom you talked to, and does it like that next time.
- A quest that keeps failing is skipped, so other quests go on, and gets another try later.
- It looks after itself in fights: walks up to the enemy when the combat plugin doesn't, uses healing skills and potions, asks your chocobo companion to heal you, and rests before a quest's fight.
- It buys items the next quests need while a vendor who sells them is right there, instead of coming back for them.
- It measures how fast the game reacts and keeps its pauses no longer than that. **Shorten pauses** on the same page turns this off.
- It keeps you supplied between quests: buys new healing potions when they run out, and better gear from vendors when yours is far behind your level. Each trip spends a tenth of your gil at most, or half when a story duty needs a higher item level. When gil buys nothing better, Poetics do, and for a story duty also other tomestones and hunt currencies.
- It protects the people who fight along in the story, and starts a failed fight again.
- When Boss Mod stands still in a story fight, it walks to the next enemy itself.
- It learns from a lost story fight: the next try heals earlier, rests first, or helps the people who fight along sooner, depending on why it was lost.
- It watches quest routes that nobody has tried yet more closely. One that fails is set aside with the exact step noted, and your plan goes on with something else.
- It defends you when something attacks while it is stopped and you are away.
- It gets out of standing still: windows nobody answers, fights nobody fights, a death between runs, a duty nothing runs in.
- After a lost connection it can log in again and carry on. This is off at first, and needs Lifestream.
- `/tireless log` shows what went wrong during the night and what was done about it. **What worked** there lists the goals, new routes and fights that worked or failed so far.

**Alerts on your phone** (Settings > Notifications): give it the address of your own Discord webhook or [ntfy](https://ntfy.sh/) topic, and it tells you when a run ends or gives up, and what it got done. It can also send its progress every few hours.

## Installation

You need [XIVLauncher](https://goatcorp.github.io/) with Dalamud turned on. **Turn the original Questionable off first**: Tireless won't start while it is loaded. Your Questionable settings are taken over the first time.

### From a plugin repository

1. Type `/xlsettings` in the game chat and open the **Experimental** tab.
2. Under **Custom Plugin Repositories**, add this address, click **+**, then save:
   `https://raw.githubusercontent.com/Droxous/Aethervault/main/repo.json`
3. Type `/xlplugins`, search for **Tireless** and install it.

This is the link of [Aethervault](https://github.com/Droxous/Aethervault), which has all of my plugins. If you added Tireless's own link before, take it out, or Tireless shows up twice. If it no longer gets updates after that, uninstall it and install it again from the new link. Your settings stay, unless you choose to delete the plugin's data.

### From the zip file

1. Unzip `latest.zip` into a folder of its own, for example `C:\Tireless`.
2. Type `/xlsettings`, open the **Experimental** tab, and under **Dev Plugin Locations** add the full path of the plugin file, for example `C:\Tireless\Tireless.dll`. Click **+**, then save.
3. Type `/xlplugins`, open **Dev Tools > Installed Dev Plugins** and turn on **Tireless**.

### After installing

1. In the setup window, pick your combat plugin, click **Install all required plugins**, then **Finish setup**.
2. The same window lists the plugins for the plan's activities. **Install all of these** gets them in one go.
3. Type `/tireless start` to do quests, or `/tireless plan` to set up a plan. The plan shows under each goal which plugin it still needs, with a button to install it.

## Companion plugins

Tireless decides what to do. Other plugins do the walking, fighting and crafting.

**Required:** [Tireless Navigation](https://github.com/Droxous/FFXIV-NAV) (2.7 or newer) for travel, [TextAdvance](https://github.com/NightmareXIV/TextAdvance) for dialogue, and [Boss Mod](https://github.com/awgil/ffxiv_bossmod) (recommended), [Tireless Boss](https://github.com/Droxous/TirelessBoss) for combat.

Tireless Boss takes the place of Boss Mod, also in story fights. Turn on only one of the two. Other forks of Boss Mod are not supported, and Tireless won't start while BossMod Reborn is loaded.

If you want other rotations, pick [Tireless Combat](https://github.com/Droxous/TirelessCombat) or [Wrath Combo](https://github.com/PunishXIV/WrathCombo) as the combat plugin on the Basics page. It then presses the buttons, and Boss Mod or Tireless Boss only moves you. Tireless Combat only takes over once Wrath Combo is uninstalled. Story fights are always fought by Boss Mod or Tireless Boss.

| Optional plugin | Used for |
|---|---|
| [AutoDuty](https://github.com/erdelf/AutoDuty) | Dungeons and trials. **Needed to level in dungeons**, for Wondrous Tails and for the dungeon enemies in hunting logs. [Tireless Duty](https://github.com/Droxous/TirelessDuty) takes its place while AutoDuty is turned off. It can also queue with real players for quest duties that need a group; allow that in the settings of both. |
| [Gather & Chill](https://github.com/LeontopodiumNivale14/Gather-Chill) | Gathering, also for materials, treasure maps, collectables and Grand Company missions. It needs [vnavmesh](https://github.com/awgil/ffxiv_navmesh) installed to walk; Tireless turns that on while gathering |
| [Artisan](https://github.com/PunishXIV/Artisan) | Crafting, also to level crafters, for collectables and for Grand Company missions |
| [WahTools](https://git.wahapp.com/wah/WahTools) | Fishing, also in quests, through its Feesh module. It doesn't walk with Tireless Navigation, so with that one, also install the original MappingTheRealm and leave it turned off: Tireless switches to it while fishing and back afterwards. |
| [Tireless Shopper](https://github.com/Droxous/TirelessShopper) | Buying quest items, craft materials and the items of the Buy items goal. [Knightshopper](https://github.com/Knightmore/Knightshopper) works as well: allow Tireless in its IPC settings. Tireless Shopper takes over while Knightshopper is turned off. |
| [Satisfy](https://github.com/awgil/ffxiv_satisfy) | Custom deliveries |
| [AutoRetainer](https://github.com/PunishXIV/AutoRetainer) | Several characters in a row, sending out retainers, and handing in dungeon gear for seals |
| [JunkAway](https://github.com/Droxous/JunkAway) | Selling what you don't need when your bags fill up |
| [MogVault](https://github.com/Knightmore/MogVault) | Finding craft materials on your retainers, together with AutoRetainer |
| [Lifestream](https://github.com/NightmareXIV/Lifestream) | Going home after a run, switching characters, and logging in again |
| [Mogmail](https://github.com/Nexaii/Mogmail) | Claiming Mog Station and reward mail |
| [Stylist](https://github.com/NightmareXIV/Stylist) | Equipping gear upgrades |
| [NotificationMaster](https://github.com/NightmareXIV/NotificationMaster) | Notifications outside the game |

## Commands

`/tireless` and `/qst` do the same.

| Command | What it does |
|---|---|
| `/tireless` | Opens the quest window |
| `/tireless start` | Starts doing quests |
| `/tireless plan` | Opens the plan |
| `/tireless plan start` | Starts the plan |
| `/tireless plan continue` | Goes on with the last plan where it stopped, for example after an update or a crash |
| `/tireless plan skip` | Goes on with the plan's next goal |
| `/tireless stop` | Stops everything |
| `/tireless log` | Shows what went wrong during your runs |
| `/tireless test` | Tries what a plan can do, one thing at a time, and shows what worked |
| `/tireless config` | Opens the settings |
| `/tireless journal` | Shows which quests are supported and what you've done |
| `/tireless help` | Lists all commands in chat |

## Not tried in the game yet

These parts depend on things that can only be checked in the game:

- **FATEs:** picking enemies, level sync, and picking up and handing in items where a FATE asks for them. FATEs for crafters and gatherers are skipped. Nine society quests wait up to 20 minutes for the FATE they need.
- **Maps ahead for the plan:** whether the zones that goals name are the ones they go to next, and whether AutoDuty uses the dungeon maps when vnavmesh is off.
- **Hunt bills:** taking bills at the board. If that doesn't work, take them yourself; hunting the marks still works. Marks that only appear in a FATE are skipped.
- **Hunting logs:** finding every enemy, whether kills with Duty Support count, and the promotion at the Grand Company.
- **Wondrous Tails:** getting the journal, collecting stickers and handing it in.
- **Grand Company missions** and **collectables:** handing them in.
- **Dungeons that didn't work:** whether another one is picked right after a failed run, and whether it waits for the next try when no other is left.
- **Goals that can't be done for now:** going on with the others, showing the reason, and coming back to them later.
- **A story duty above your level or item level** in a plan: leveling or running dungeons for gear first.
- **Crafting after a stop:** letting Artisan finish its item, closing the crafting log, and starting the next craft.
- **Originals that are only turned off:** using Tireless Duty and Tireless Shopper next to AutoDuty and Knightshopper.
- **Long ways with cutscenes or several obstacles:** going on instead of giving up.
- **vnavmesh for gathering:** turning it on for Gather & Chill and off again, and waiting for its first map of a zone.
- **Working in the windows of NPCs:** whether missions, promotions, collectables, the Wondrous Tails journal and FATEs that want items go on while a window is open.
- **Going on after a helper plugin fails:** getting up from crafting when Artisan ends early, and going on when a plugin is unloaded in the middle of its work.
- **Rewards over a currency cap:** closing the reward window and setting the quest aside.
- **Sightseeing log:** reaching every spot, and whether the first log opens fully by itself after its first 20 spots.
- **Gear:** moving better pieces from the bags to the Armoury Chest, and saving better gear into the gear set. The same goes for making room when the bags are full.
- **Quest objects that were used already:** going on to the next one instead of waiting.
- **Waiting for a zone's jumps:** staying put until Tireless Navigation has them, and then finding the route.
- **Aetherytes** and **Buy items:** buying with rarer currencies above all.
- **Invisible walls:** how quickly they are noticed and how well it gets around them.
- **Faster fights:** going on to the next enemy at once, and the shorter waits after a fight.
- **Keeping allies alive:** fighting whoever attacks them, and starting a failed fight again.
- **Story fights that stand still:** walking to the next enemy when Boss Mod does nothing, such as the shield reactors in "Escape from Castrum Centri".
- **Tireless Boss instead of Boss Mod:** fights, story fights, and reloading it when it doesn't answer.
- **Tireless Duty instead of AutoDuty:** quest dungeons, leveling and the other goals with dungeons, and building their maps ahead.
- **The Hall of the Novice** and **duties with real players** through Tireless Duty.
- **JunkAway selling between goals:** finding a vendor, waiting for prices, stopping when it's done, and staying put when there is nothing to sell.
- **Fixes from Questionable 16.1.0.9:** how they go together with the recovery of Tireless, above all doing the steps of a quest again when the game did not count them.
- **Several pieces of gear in one trip** with Tireless Shopper.
- **Being attacked during a shopping trip:** ending the trip, fighting back and going shopping again.
- **Keeping what the plan needs** when JunkAway sells.
- **Resting between enemies** and **leaving out enemies it can't get to**, in kill quests, hunt bills and hunting logs.
- **More skills that protect:** Vengeance, Sentinel, Shadow Wall, Nebula, Thrill of Battle and Manaward.
- **Extracting materia** from gear in the bags and the Armoury Chest.
- **A story that can't go on for now:** whether the plan holds it and picks it up again later.
- **Leaving a zone while its map is still being built**, when the next step is in another zone.
- **The gear goal:** which way to better gear it picks, and when it ends.
- **The check of all Tireless plugins** on the Plugins page.
- **What a plan is going to do:** whether the list and the times fit what it does then.
- **Show me:** whether it notices everything you did, and does it the same way next time.
- **Doing nearby things together:** the order of side quests, and buying for the next quests on the way.
- **Shorter pauses:** whether the game keeps up with them, also after attuning, after getting off a mount and between the goals of a plan.
- **The test page:** whether each test ends by itself.
- **Going on inside a story fight:** starting again right there when something stopped the run in the middle of it.
- **Class quests before a story duty** that needs a higher item level: changing to them and back, opening their gear coffers, and buying gear with company seals.
- **Story fights that need other players:** preparing for them, making room when the Duty Finder calls you, and going back to the story afterwards. You always join and play these yourself.
- **Repairs between dungeons** that are run to reach the level of the next story quest.
- **Learning from lost fights:** whether the changes for the next try are the right ones.
- **New routes:** noticing that a quest didn't go on, and setting the route aside.
- **Quests on the striped ray and in magitek armor:** staying on the mount, and using its attack.
- **Defending you while you're away:** noticing that nobody is at the controls, and fighting back while stopped.
- **Staying alive:** walking up to enemies when the combat plugin doesn't, healing skills and potions, the chocobo switching to healing and back, and resting before a fight.
- **Gear for tomestones and hunt currencies:** picking what a vendor really sells to you, and paying another way with Tireless Shopper when gil or tomestones are short.
- **Buying potions and gear:** picking the right pieces, reaching their vendors, putting the new gear on, and going on when Knightshopper hangs.
- **Tireless Combat instead of Wrath Combo:** every kind of fight, next to Boss Mod and next to Tireless Boss.
- **Tireless Shopper instead of Knightshopper:** every kind of purchase, and the hints on the Plugins page.
- **The new look:** checked with pictures drawn outside the game.
- **Kill quests:** noticing by the quest marker that a kind of enemy is done, when a route expects something else.
- **Going on after a fight:** whether the next part of the quest starts by itself within a few seconds.
- **Getting new jobs ready:** unlocking them, putting their first weapon on, making the gear set, and changing from the class to its job at level 30.
- **Leveling several jobs in one goal:** changing between them, and going on when one of them gets nowhere.
- **Unlock plans for one expansion:** whether every duty quest on the list can be done.
- **Weekly tomestones:** whether each dungeon with NPCs gives them. It starts with the newest and leaves out one that gave none.
- **Side quests:** picking quests from a preset one at a time, and 444 routes that are made from the game's own data. Their quests show a comment that says so.
- **Looking around** for enemies when none are in sight.
- **Skipping cutscenes and dialogue** in dungeons, trials and raids you play yourself.
- **Ocean fishing:** catching the boat in time, and other goals making way for it.
- **Catching fish** as a goal of the plan, and switching between Tireless Navigation and the original MappingTheRealm for it.
- **Levequests:** taking them, gathering for them and handing them in. The gathering spots come from ChilledLeves and match the game data.
- **Levequests for fighters:** the fights, picking things up, patrols, leading someone with /beckon and calming enemies with /soothe. Where to go comes from the marks on the map. The 16 quests that unlock levemetes ("Leves of Hawthorne" and so on) do their own levequest the same way.
- **Cactpot tickets:** buying, playing and collecting them. How they are bought follows [Saucy](https://github.com/PunishXIV/Saucy).
- **Treasure maps:** deciphering, digging and opening the coffer.
- **Materia:** extracting it from worn gear, and attaching it for the 13 crafter class quests that want it. How the window is used follows [Reliquary](https://github.com/Kagekazu/Reliquary).
- **Handing in gear:** starting it at the Grand Company through AutoRetainer.
- **Logging in again** after a lost connection.
- **Recovery:** the thresholds for "stuck" may need tuning.

Not included: treasure maps for groups, and the other games of the Gold Saucer.

## Problems

Report them on [this repository's issues page](https://github.com/Droxous/FFXIV-ADDON/issues), **not** to the authors of Questionable. Click **Copy problem report** in the run log (`/tireless log`) and paste it into the report, or add the troubleshooting zip: click **Stuck?** (the life ring) in the quest window to make one. Both hold the log and settings, with your character names removed.

## Building it yourself

```
dotnet build Questionable/Questionable.csproj -c Release -p:DalamudLibPath=<folder of the Dalamud libraries>
```

The plugin ends up in `Questionable/dist/Tireless/latest.zip`. To release a new version, raise the number in `Directory.Build.targets`, write `CHANGELOG.md` and push to `main`; a workflow does the rest.

## Credits

Questionable was created by Liza Carvelli and is maintained by the team at [Puni.sh](https://puni.sh/):
[alydev](https://github.com/alydevs), [Kiarra](https://github.com/Kiarra14), [Kage](https://github.com/Kagekazu), [Jaksuhn](https://github.com/Jaksuhn), [erdelf](https://github.com/erdelf) and [Limiana](https://github.com/NightmareXIV). Nearly all of the quest paths and the code Tireless builds on are theirs.

The levemetes and gathering spots for levequests come from [ChilledLeves](https://github.com/LeontopodiumNivale14/ChilledLeves) (GPL-3.0).

The places of enemies come from [FFXIV Teamcraft](https://github.com/ffxiv-teamcraft/ffxiv-teamcraft) (MIT, Copyright 2017 Flavien Normand) and [Hunty](https://github.com/Infiziert90/Hunty) (MIT, Copyright 2024 Infi). See [their licence](THIRD-PARTY-NOTICES.md).

Licensed under the [AGPL-3.0](LICENSE), like Questionable. If you share a changed version, you have to share its source too.
