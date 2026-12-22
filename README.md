# KarlsonMP (modded)

**[Download the latest release](https://github.com/disasterpiece-dev/BetterKarlsonMP/releases/latest)** (player installer and ready-made servers)

A modified version of [KarlsonMP reborn](https://github.com/karlsonmodding/KarlsonMP) by devilExE (models by nonagon), the multiplayer mod for Dani's **Karlson** (itch.io version). It runs through the [Loadson](https://github.com/karlsonmodding/Loadson) mod loader.

### About this fork
- **The base** (networking, server, the original FFA/Race gamemodes, the loader) is devilExE's KarlsonMP reborn. All credit for that goes to them, see [Credits](#credits). This repo is a fork, so the commit history shows exactly what's theirs and what was added.
- **The additions** listed below (weapons, inventory, Tag, moderation, installer, auto-update...) were written with [Claude Code](https://claude.com/claude-code), an AI coding tool. I came up with the features, decided how they should work, tested them in game with friends and reported what was broken until it played right. The code itself is mostly AI-written, and I'm saying so up front.

## What this version adds

**Gameplay**
- **FFA:** you get full health back when you kill someone
- **Kill feed** shows which gun was used: `player [Sniper] victim`
- **9 weapons:** AK-47, Shotgun, Sniper, Deagle, Uzi, Pistol, plus the rest of Karlson's arsenal: Pump Shotgun, the real Karlson **Boomer** (same rocket as in Karlson: it drops with gravity, and shooting close to yourself sends you flying) and the real **Grappler**
- **Sniper** always does 100 damage per hit (one shot kill), and knocks you backwards like the shotgun does, only harder
- **Other players see which gun you're holding** instead of everyone always holding a pistol, and they see your **grapple rope**
- **Inventory (`U`):** a 5 slot hotbar, everything else sits in the inventory. Pick which 5 guns you carry, your layout is saved in `hotbar.txt`
- **Weapon switching** with `1` to `5` or the scroll wheel. The hotbar sits in the bottom right and shows a picture of each actual gun model, with the one you're holding lifted and outlined
- **Aiming:** hold right click to zoom, with lower sensitivity and tighter spread. The Sniper gets a scope.
- **Crosshair** color, thickness, gap and length (Settings → Crosshair tab), all saved between launches
- **Player color** in FFA and Race: pick one in Settings → Player (or `playercolor #ff00aa` in the console). Everyone else sees it, saved between launches
- **All 11 original Karlson levels** playable in multiplayer (Tutorial, Sandbox 0 to 2, Escape 0 to 3, Sky 0 to 2)
- **New look:** server picker, pause menu, settings, inventory, hotbar, health/ammo, scoreboard, kill feed and the Tag HUD all share one dark Karlson-style theme (orange accent) and scale up on 1440p/4K screens
- **Tag gamemode:** everyone readies up, random players become taggers, everyone spawns at the map's spawn, taggers have to click runners from up close. Nobody holds a gun, just one arm stuck out (you see your own arm too), and runners can **slap** each other away. See [Tag](#tag-gamemode)

**Server**
- Settings to **disable sliding** and **disable jumping**, live or in the config
- **Kick**, **ban** (name + IP, saved to disk) and **chat timeout** (timed mute), from the server console or in-game as an admin
- **Votes:** players can vote someone off (`!votekick`), and vote for a **map** or **gamemode** from a menu with map pictures (`M`), so a server with no admin online still works. Admins can turn each kind off. See [Votes](#votes)
- **Laser guns** (on by default, admins can turn it off): no spread, no recoil, perfect aim. Shotguns stay shotguns
- **Weapons and loadouts:** admins can give and take weapons, save loadouts and make one the default, so everyone (people who join later too) only gets those guns. The inventory menu can be turned off. See [Weapons and loadouts](#weapons-and-loadouts)
- **Admin panel (`F3`):** everything an admin can do, in one menu with switches and buttons: players (kick, ban, mute, op, give/take guns), rules, votes, weapons and loadouts, map and gamemode, the gamemode's own settings (Tag reach, timer, slaps...) and bans. See [Admin panel](#admin-panel)
- **Admin commands in the console** (`` ` ``): type `kick bob` in the console instead of `!kick bob` in chat, the reply shows up in the console. `clearchat` wipes everyone's chat
- **Server auto-update:** ready-made servers update themselves from the GitHub releases once nobody's online, with a beta channel for test versions. The client has a beta channel too (`updatechannel beta`). See [Server auto-update](#server-auto-update)

---

## Table of contents
1. [Installing the client (players)](#1-installing-the-client-players)
2. [Running a server](#2-running-a-server)
3. [Building from source](#3-building-from-source)
4. [Compatibility notes](#4-compatibility-notes)
5. [Troubleshooting](#5-troubleshooting)

---

## 1. Installing the client (players)

You need:
- **Karlson** from [itch.io](https://danidev.itch.io/karlson), the **Windows** build. Loadson hooks in through a Windows DLL (UnityDoorstop's `winhttp.dll`), so on Linux you run the Windows build through Wine, Proton, Lutris or Bottles.
- **Loadson**, the mod loader: get it from the [Loadson GitHub page](https://github.com/karlsonmodding/Loadson) and follow its install instructions. Start Karlson through it once.
- **The installer package** `KarlsonMP-modded.zip`: download it from the [latest release](https://github.com/disasterpiece-dev/BetterKarlsonMP/releases/latest) (or build it yourself: [3.3](#33-making-the-installer-package)). You **don't** need to install the official KarlsonMP first, the installer downloads what it needs.

### Step 1: run the installer
Close Karlson, unzip `KarlsonMP-modded.zip`, then:

**Windows:** double click `install.bat`. (SmartScreen may complain about a downloaded script: **More info** → **Run anyway**.)

**Linux:**
```bash
bash install.sh
```
It looks for the Loadson folder in your Wine prefixes (`~/.wine`, `$WINEPREFIX`, Steam/Proton `compatdata`, Lutris, Bottles, PlayOnLinux). If it finds several it asks which one, and if it finds none, point it at the folder yourself:
```bash
bash install.sh --dir "/path/to/drive_c/users/<you>/AppData/Roaming/Loadson"
```

What the installer does:
1. Downloads the extra libraries the official KarlsonMP uses (map loader, protobuf and so on) from the official KarlsonMP deploy branch on GitHub, and checks each one against the official MD5 hash. Files that are already up to date are skipped.
2. Copies the 4 modded files (`KarlsonMP.dll`, `Preloader.dll`, `RiptideNetworking.dll`, `karlsonmp.bundle`) into `Loadson/KarlsonMP`.
3. Writes `modded-install.txt` there, so you can tell a modded install apart.

> **Why replace `Preloader.dll` too?** The official Preloader auto-updates from the official KarlsonMP repo, so on every launch it would **overwrite the modded `KarlsonMP.dll`** with the official one. The Preloader in this repo updates from **this** repo instead (see [Updates](#updates)), so you get this mod's updates automatically and no longer get official KarlsonMP ones.

### Manual install (if you don't want to run a script)
1. In the Loadson launcher, click **Download KarlsonMP**, then **Open KarlsonMP**, wait for it to reach the server browser, and close the game. That pulls in the libraries.
2. Copy the 4 files from the package's `KMP` folder (or `build/KMP` after building) into the KarlsonMP folder, replacing what's there:

| Setup | KarlsonMP folder |
|---|---|
| Windows | `%appdata%\Loadson\KarlsonMP\` (paste it into the Explorer address bar) |
| Linux, Wine | `~/.wine/drive_c/users/<you>/AppData/Roaming/Loadson/KarlsonMP/` (or the same path inside whatever prefix Karlson uses) |

### Step 3: play
1. Start Karlson through Loadson and click **Open KarlsonMP**.
2. Type a username at the top (3 to 32 characters: letters, numbers, `_` and `.`).
3. Click **Add Server**, enter `ip:port` (for example `123.45.67.89:11337`), select the server, then click **Connect**.

### Controls
| Key | Action |
|---|---|
| `1` to `5` / scroll wheel | Switch weapon (hotbar slots) |
| `U` | Inventory: click a weapon then a hotbar slot to put it there, click two slots to swap, right click a slot to send it back. `U` or `Esc` closes it |
| Pick up / drop key | Next / previous weapon (old KarlsonMP bindings, still work) |
| Right mouse (hold) | Aim |
| `R` | Reload |
| `Y` or `Enter` | Chat |
| `Tab` | Scoreboard |
| `Esc` | Pause menu (settings, disconnect) |
| `` ` `` | Console |
| `F5` | Network stats |
| `F` | Tag: ready / not ready |
| `M` | Vote menu: pick a map or gamemode and start a vote (also in the pause menu) |
| `F3` | Admin panel (admins only, also in the pause menu) |
| `F1` / `F2` | Vote yes / no when a vote is running |
| Left click | Tag: tag the runner you're aiming at (within the reach, 3.5m by default). Runners clicking runners slap them |

Crosshair color can also be set from the console, for example in `autoexec.txt` inside the KarlsonMP folder:
```
crosshair color #00ff00
crosshair color 255 0 0 200
```

### Updates
Once installed, the mod **updates itself**: every time you click KarlsonMP in Loadson, it checks this repo's `deploy` branch and downloads anything that changed (you'll see "Checking for updates" for a second). If GitHub can't be reached it just starts with what you have.
- To turn it off (for example while testing your own build), create an empty file called `no-autoupdate.txt` in the KarlsonMP folder.
- **Beta channel:** type `updatechannel beta` in the console (`` ` ``) and restart the game. You then get test builds from the `deploy-beta` branch before everyone else (the updater window says "Checking for updates (beta)"). `updatechannel stable` goes back. It's just a file called `update-channel.txt` with `beta` in it, so you can also make that by hand. Needs the Preloader from this version or newer (run the installer once).
- What it did is written to `update-log.txt` in the same folder.
- `Preloader.dll` (the updater itself) can't replace itself while the game is running. When it changes, run the installer again.

### Uninstall / go back to official
Run `uninstall.bat` (Windows) or `bash install.sh --uninstall` (Linux). It downloads the official versions of the 4 files back over the modded ones and leaves your settings alone. Or by hand: delete the KarlsonMP folder from the table above and click **Download KarlsonMP** in Loadson again.

---

## 2. Running a server

The server is a standalone program. Players don't need it, only whoever hosts.

### Folder layout
```
server/
├── ServerNET_CORE          (Linux)  or  ServerNET_CORE.exe (Windows)
├── Gamemodes/
│   ├── FFA.dll
│   ├── Race.dll            (optional)
│   └── Tag.dll             (optional)
├── config                  (created on first start)
├── adminpass               (create this yourself, see below)
├── bans.txt                (created when someone gets banned)
└── Maps/                   (created on first start, custom .kme maps go here)
```
Download a ready-made server from the [latest release](https://github.com/disasterpiece-dev/BetterKarlsonMP/releases/latest): `BetterKarlsonMP-server-win-x64.zip` (Windows), `BetterKarlsonMP-server-linux-x64.tar.gz` (Linux x64) or `BetterKarlsonMP-server-linux-arm64.tar.gz` (Raspberry Pi, ARM VPS; from v1.1.0). Unpack it into a folder and that's the layout above (plus `version.txt`), no .NET needed.

### Server auto-update
Ready-made servers from v1.1.0 on **update themselves** from the GitHub releases:
- On start, and then every hour, it checks for a newer release. At start it installs it right away; while running it waits until **nobody is online**, then installs and restarts by itself (on Linux it stays the same process, so tmux/screen/systemd don't notice).
- It downloads the archive for your platform, checks it against the SHA-256 that GitHub shows for it, and replaces `ServerNET_CORE` and the DLLs in `Gamemodes/`. Your `config`, `adminpass`, bans, loadouts, Tag settings and maps stay. If anything fails it keeps the version it has.
- Commands: `update` checks now (and installs if the server's empty), `update now` warns everyone in chat and restarts 5 seconds later even with people online, `version` shows what you have.
- `autoupdate=false` in `config` turns it off (`update` still works by hand). `update_channel=beta` also installs **pre-releases** (test versions); the default `stable` only takes normal releases.
- A server you built yourself has no `version.txt`, so it never updates itself (otherwise it would "update" back to the last release).
- The old v1.0.0 server can't update itself: replace it by hand once with v1.1.0 or newer.

### Start it
**Windows:** double-click `ServerNET_CORE.exe`, or run it from a terminal:
```powershell
.\ServerNET_CORE.exe
```

**Linux:**
```bash
chmod +x ServerNET_CORE
```
```bash
./ServerNET_CORE
```
To keep it running after you close SSH, start it inside `tmux` or `screen`:
```bash
tmux new -s kmp ./ServerNET_CORE
```
(Detach with `Ctrl+B` then `D`. Reattach with `tmux attach -t kmp`.)

### Open the port
The server uses **UDP** port `11337` by default.
- **Windows:** allow it when the firewall popup appears, or add an inbound UDP rule for the port.
- **Linux with ufw:**
  ```bash
  sudo ufw allow 11337/udp
  ```
- **Hosting from home:** forward UDP `11337` on your router to the PC running the server.

### `config` file
Created on first start. All keys are optional:
```ini
#port to be used by Riptide
port=11337

#startup gamemode (file name in Gamemodes/ without .dll)
gamemode=FFA

max_players=16
motd=My cool server
tps=50

#movement rules, can also be changed live with the 'slide' / 'jump' commands
allow_slide=true
allow_jump=true

#players can open the U menu to change their hotbar (true/false), live with the 'inventory' command
allow_inventory=true

#laser guns (true/false): no spread and no recoil, shotguns stay normal. Live with the 'lasers' command
lasers=true

#player votes (true/false), live with 'votes <kick|map|mode|all> <on|off>'
votekick=true
votemap=true
votemode=true

#auto-update from the GitHub releases (true/false), stable or beta (beta also gets prereleases)
autoupdate=true
update_channel=stable
```
`update_repo=owner/repo` makes it look at a different GitHub repo (for forks).

### Admin password
Create a file called `adminpass` next to the server. Its whole content is the password, with **no newline at the end**:

**Windows (PowerShell):**
```powershell
Set-Content -Path adminpass -Value "yourpassword" -NoNewline
```
**Linux:**
```bash
printf 'yourpassword' > adminpass
```
In game, type `!admin` in chat and enter the password. A wrong password kicks you.

### Commands
Type these into the server window **without** the `!`. As an admin in game, type them into the **console** (`` ` ``) without the `!` (the reply shows up in the console, nothing lands in chat), or in chat **with** the `!`:

| Command | What it does |
|---|---|
| `kick <id\|name> [reason]` | Kick a player |
| `ban <id\|name\|ip> [reason]` | Ban by name **and** IP (or an offline name/IP), saved in `bans.txt` |
| `unban <name\|ip>` | Remove a ban (unbanning a name also lifts the IP ban made with it) |
| `bans` | List bans |
| `timeout <id\|name> <30s\|5m\|1h>` | Mute someone in chat for a while (they can still use `!` commands) |
| `untimeout <id\|name>` | Remove a timeout |
| `slide on\|off` | Allow/disallow sliding (crouching) |
| `jump on\|off` | Allow/disallow jumping |
| `players` | List online players with ID and IP |
| `inventory on\|off` | Let players open the `U` menu (off: everyone keeps the hotbar the server gives them) |
| `lasers on\|off` | Laser guns: no spread and no recoil, every shot goes exactly where the crosshair is. Shotguns stay normal, the boomer keeps its rocket physics. On by default |
| `clearchat` | Wipe the chat for everyone |
| `announce <message>` | A big message in everyone's chat |

| `op <id\|name>` | Make a player admin (until they disconnect) |
| `deop <id\|name>` | Take admin away |
| `admins` | List admins who are online |

**Admins can run every console command from chat** with a `!` in front: `!maps`, `!cmds`, `!map 8Sky0`, `!taggers 2`, `!op <name>` and so on. They get the command's output back in chat, and the server window logs `[ADMIN] <name> ran: ...`. That includes `!exit` (shuts the server down) and `!op` (admins can make other people admin), so only op people you trust.

You become admin either with `op` from the console, or by typing `!admin` in game and entering the password from `adminpass`. It lasts until you disconnect, and it survives gamemode changes.

Also: `map <name>`, `maps`, `gamemode <name>`, `update`, `version`, `cmds`, `exit`. Weapon commands are in [Weapons and loadouts](#weapons-and-loadouts), vote commands in [Votes](#votes).

**The in-game console:** anything the client console doesn't know itself goes to the server, so admins just type `kick bob spamming` or `give all boomer` there. If a server command has the same name as a client one (like `exit` or `cmds`), put `sv` in front: `sv cmds`. Non-admins get told they're not an admin. Players can use it too for their own stuff (`votemap sky0`, `color #ff0000`).
In-game admin only: `!o <message>` (announcement), `!help`.
Anyone (FFA): `!rs` resets your own score.

### Admin panel
Admins press **`F3`** in game (or ADMIN PANEL in the pause menu). It has:

- **Players:** everyone online, with ADMIN / MUTED tags. Pick one to kick or ban them (with a reason), mute them for 30s / 5m / 1h, make them admin, and give or take each gun (lit = they have it) or hand them a saved loadout.
- **Rules:** switches for sliding, jumping, the inventory menu and each kind of vote, cancel a running vote, send an announcement, clear everyone's chat.
- **Weapons** (FFA / Race): give or take a gun from everyone, saved loadouts (make default, give to all, delete), and a builder for new ones.
- **Map & mode:** change the map or gamemode right away, no vote.
- **Gamemode settings:** whatever the gamemode offers. Tag has start/stop round, taggers, round length, head start, reach, hitbox, x-ray, slaps and slap force.
- **Bans:** the ban list with UNBAN buttons, and banning someone who's offline by name or IP.

Kick, ban, making someone admin, clearing the chat and switching gamemode ask for a second click (the button says SURE?). The panel just runs the normal commands for you, so it can't do anything an admin couldn't already type, and the server's reply shows in the bottom left. Gamemode makers can add their own rows by overriding `AdminSettings` (see `ServerNET_CORE/GamemodeApi/Gamemode.cs`).

### Votes
Players can vote on three things, so the server still works when no admin is online:

| Chat | Vote |
|---|---|
| `!votekick <id\|name> [reason]` (or `!vk`) | Kick someone. Needs at least 3 players, admins can't be vote kicked. A kicked player can't rejoin for **5 minutes** (name and IP), and leaving during a vote that's going against them (at least 2 yes, more yes than no) still blocks them |
| `!votemap <map>` (or `!vm`) | Switch map. Loose names work: `!votemap escape0`, `!votemap sky 2` |
| `!votemode <gamemode>` (or `!vg`) | Switch gamemode (anything in `Gamemodes/`) |

On the modded client, **`M`** (or VOTE MAP / MODE in the pause menu) opens a menu with every map and gamemode the server has. Click one and START VOTE, or double click it.

Everyone votes with `!yes` / `!no`, or `F1` / `F2`. A panel on the left shows what the vote is about, the votes and the time left.
- **More than half** of the players who were online when the vote started have to vote yes (for kicks, not counting the target). The starter counts as a yes, so a player who's alone on the server switches straight away.
- A vote lasts 30 seconds and ends early once the result is certain. One vote at a time. The same person can start a kick vote every 90 seconds, and a map/gamemode vote every 45.
- People who join during a vote can't vote on it. A passed map/gamemode vote switches 3 seconds later.

**About the map pictures:** I can't ship pictures of Karlson's levels with the mod (they come from the game files), so the client takes one itself: a few seconds after you spawn on a map you don't have a picture of yet, it saves what your camera sees to `KarlsonMP/mapshots/<map>.png`. Maps you haven't played yet show a plain card with the name. Don't like the shot? Stand somewhere nice, open the menu and hit RETAKE PICTURE. You can also drop your own 16:9 PNGs in that folder.

| Console | What it does |
|---|---|
| `votes <kick\|map\|mode\|all> <on\|off>` | Turn a kind of vote on or off (without arguments: shows the status). The `votekick=` / `votemap=` / `votemode=` config keys set them at startup. `votekicks on\|off` still works too |
| `votecancel` | Cancel the vote that's running (or a switch that's about to happen) |
| `voteunblock <name\|ip>` | Let a vote kicked player back in before the 5 minutes are up |

### Weapons and loadouts
In FFA and Race, admins decide who carries what. Weapon names: `ak47`, `shotgun`, `sniper`, `deagle`, `grappler`, `uzi`, `pistol`, `pump`, `boomer` (also `ak`, `rocket`, `grapple`).

| Command | What it does |
|---|---|
| `give <id\|name\|all> <weapon> [weapon...]` | Give weapons (one of each, it skips ones they have) |
| `take <id\|name\|all> <weapon\|all> [weapon...]` | Take weapons away |
| `weapons [id\|name\|all]` | List the weapons, or what someone has right now |
| `loadout save <name> <player>` | Save what that player has right now as a loadout |
| `loadout create <name> <weapon> [weapon...]` | Make a loadout from a list |
| `loadout default <name>` | Make it the default: everyone who's armed gets it right now, and everyone gets it when they join or respawn |
| `loadout reset` | No default anymore: back to the gamemode's own weapons (FFA all 9, Race AK + Deagle) from the next respawn |
| `loadout apply <name> <player\|all>` | Give a loadout just for now (respawning gives the default again) |
| `loadout list` / `show <name>` / `delete <name>` | Manage them |

Loadouts and the default are saved in the `loadouts` file next to the server, so they survive restarts. Typical use: `take all all`, `give all deagle sniper`, `loadout save snipers <your name>`, `loadout default snipers`. Pair it with `inventory off` if you also don't want people rearranging their hotbar.

> IP bans hit **everyone on that IP**. Players in the same house share one, and so does everyone when you test on localhost. Timeouts only last until the server restarts. Bans are permanent.

### Tag gamemode
Set `gamemode=Tag` in `config` (or `gamemode Tag` in the console, `!gamemode Tag` as an admin).

1. **Lobby:** everyone presses `F` (or types `!ready`). The round starts as soon as there are at least 2 players and **all** of them are ready. The top of the screen shows who's ready.
2. **Round start:** the server randomly picks the taggers (as many as the `taggers` setting, but always leaving at least 1 runner). Everyone spawns at the map's spawn: on the original Karlson levels that's where the vanilla game starts you, on custom maps it's the map's spawn point (a random one if it has several). A big **"You're a TAGGER"** or **"You're a RUNNER"** shows up in the middle of the screen, with TAGGER in red and RUNNER in blue.
3. **Head start:** for 5 seconds (`tagheadstart`) taggers can't move or tag (they can look around), runners get a head start.
4. **Playing:** taggers left click a runner they're aiming at, within 3.5 m (`tagreach`), to tag them. You don't need pixel perfect aim, and `taghitbox` makes runners easier to hit. Tagged runners become spectators. The time left is shown at the top center, with your role (**TAGGER** / **RUNNER**) under it the whole round. Nametags and player models are red for taggers and blue for runners. Taggers see runners through walls as a blue see-through silhouette (only the parts that are hidden behind something get it; turn it off with `tagxray off`).
5. **End:** taggers win if they tag every runner before the time runs out. Runners win if at least one of them is still free when it does (or if all taggers leave). After 6 seconds everyone goes back to the lobby and has to ready up again.

People who join mid-round spectate until the next one. Falling off the map puts you back at the spawn. Nobody has guns in Tag: everyone has one arm stuck straight out in front of them, and you see your own arm in first person (it jabs forward when you click).

**Slapping:** runners can left click another runner within the reach to slap them. Only the one who gets slapped moves: they get knocked away from you (and a bit up), like a weaker shotgun blast. In the lobby and between rounds anyone can slap anyone. One slap every 0.8 seconds, and the kill feed says who slapped who. A tagger's click is always a tag, never a slap.

| Console | In game (admin) | What it does |
|---|---|---|
| `taggers <n>` | `!taggers <n>` | How many taggers each round (default 1) |
| `tagtime <seconds\|90s\|5m>` | `!tagtime ...` | Round length (default 5 minutes) |
| `tagreach <meters>` | `!tagreach ...` | How far taggers can tag, measured from their camera (default 3.5, 0.5 to 50). Applies right away |
| `taghitbox <multiplier>` | `!taghitbox ...` | Makes runners' hitbox bigger for tagging: 1 = normal, 2 = twice as wide and tall (default 1, 0.1 to 10). Only for tagging, it doesn't change collisions. Applies right away |
| `tagheadstart <seconds>` | `!tagheadstart ...` | How long taggers are frozen at the start so runners can get away (default 5, 0 to 120). From the next round |
| `tagxray on\|off` | `!tagxray ...` | Taggers see runners through walls (default on). Applies right away |
| `tagslap on\|off` | `!tagslap ...` | Runners can slap each other (default on) |
| `tagslapforce <0-200>` | `!tagslapforce ...` | How hard a slap pushes (default 22, the shotgun is 42) |
| `tagstart` | `!tagstart` | Start a round now, without waiting for everyone to be ready |
| `tagstop` | `!tagstop` | Stop the current round |
| `tagstatus` | `!tagstatus` | Show the settings and the round state |

All these settings are saved in a `tag_settings` file next to the server, so they survive restarts. The server checks every tag too: it ignores tags from anyone who isn't a tagger, and tags where the two players are further apart than the reach + half the hitbox multiplier + 4.5 m (room for ping, people move fast; 8.5 m with the defaults).

### Maps
Built-in maps (`map <name>`):
`1Sandbox0` (default), `0Tutorial`, `2Sandbox1`, `3Sandbox2`, `4Escape0`, `5Escape1`, `6Escape2`, `7Escape3`, `8Sky0`, `9Sky1`, `10Sky2`.

On the original levels, players spawn at the level start or where enemies used to stand, preferring spots away from other players. Custom KME maps go in `Maps/` as `name.kme` (or `name.kme_raw`) plus `name.kme_data`.

---

## 3. Building from source

### Requirements
| | Windows | Linux |
|---|---|---|
| Server + gamemodes | [.NET 10 SDK](https://dotnet.microsoft.com/download) | .NET 10 SDK (Ubuntu: `sudo apt install dotnet-sdk-10.0`, other distros: [Microsoft docs](https://learn.microsoft.com/dotnet/core/install/linux)) |
| Client + Preloader | .NET 10 SDK, or a Visual Studio version with .NET 10 support | .NET 10 SDK. No Mono or Windows targeting pack needed, the project pulls the .NET Framework 4.7.2 reference assemblies from NuGet. |
| Game files | A Karlson install | A Karlson install (the Windows or Linux build both work for building) |

### Step 0: fill the `lib/` folder (client and Preloader only)
The client compiles against the game's own DLLs, which can't be shipped. You copy them out of your Karlson install once.

**Windows:** run `DevKit.exe` from the repo root and select your `Karlson.exe`.

**Linux:**
```bash
./setup-lib.sh /path/to/Karlson
```
(Point it at the folder that contains `Karlson.x86_64` / `Karlson.exe`. It finds `Karlson_Data`, `Karlson_linux_Data` or `Karlson.app` on its own.)

Both create `lib/` containing `Assembly-CSharp.dll`, `Unity.TextMeshPro.dll`, `UnityEngine*.dll`, `RiptideNetworking.dll` and `KarlsonMapEditor.LevelLoader.dll`. Delete `lib/` if you want to redo it.

### 3.1 Building the client
**Visual Studio (Windows):** open `KarlsonMP reborn.sln`, set the configuration to **Release** and build the `KarlsonMP` and `Preloader` projects.

**Command line (Windows or Linux),** from the repo root:
```bash
dotnet build KarlsonMP/KarlsonMP.csproj -c Release
```
```bash
dotnet build Preloader/Preloader.csproj -c Release
```
Output: `build/KMP/` with `KarlsonMP.dll`, `Preloader.dll`, `RiptideNetworking.dll` and `karlsonmp.bundle`. [Install them](#step-2-copy-the-modded-files-over-it) from there.

> On Linux, build the projects one by one like above, **not** the whole `.sln`. The solution also contains `DevKit`, which is a Windows-only tool.

### 3.2 Building the server
`dotnet publish` makes a single self-contained executable, so the machine running the server **doesn't need .NET installed**. You can build for any OS from any OS.

**Linux x64 server:**
```bash
dotnet publish ServerNET_CORE/ServerNET_CORE.csproj -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -o out/server
```
**Linux ARM64 server** (Raspberry Pi 4/5, ARM VPS):
```bash
dotnet publish ServerNET_CORE/ServerNET_CORE.csproj -c Release -r linux-arm64 --self-contained true -p:PublishSingleFile=true -o out/server
```
**Windows server:**
```bash
dotnet publish ServerNET_CORE/ServerNET_CORE.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o out/server
```
(Visual Studio users can also right-click `ServerNET_CORE` → Publish and use the included `Windows`, `linux-x64` or `Linux-arm64` profiles.)

> The server also needs `lib/RiptideNetworking.dll`. If you skipped Step 0, download it from [RiptideKMP releases](https://github.com/devilExE3/RiptideKMP/releases/tag/v2.2.1) into `lib/`.

**Gamemodes:**
```bash
dotnet build Gamemodes/FFA/FFA.csproj -c Release
```
```bash
dotnet build Gamemodes/Race/Race.csproj -c Release
```
```bash
dotnet build Gamemodes/Tag/Tag.csproj -c Release
```
Then copy the DLLs into the server's `Gamemodes` folder.

Linux:
```bash
mkdir -p out/server/Gamemodes && cp Gamemodes/FFA/bin/Release/net10.0/FFA.dll Gamemodes/Race/bin/Release/net10.0/Race.dll Gamemodes/Tag/bin/Release/net10.0/Tag.dll out/server/Gamemodes/
```
Windows (PowerShell):
```powershell
New-Item -ItemType Directory -Force out\server\Gamemodes; Copy-Item Gamemodes\FFA\bin\Release\net10.0\FFA.dll, Gamemodes\Race\bin\Release\net10.0\Race.dll, Gamemodes\Tag\bin\Release\net10.0\Tag.dll out\server\Gamemodes\
```
`out/server` is now a complete server folder. Add an `adminpass` file and [start it](#start-it). (It doesn't auto-update: that's only for release builds, see [3.4](#34-releasing-an-update-auto-update).)

### 3.3 Making the installer package
After building the client and Preloader (so `build/KMP` has all 4 files), bundle them with the installers into `dist/KarlsonMP-modded.zip`. That one zip works for both Windows and Linux players.

**Windows (PowerShell):**
```powershell
powershell -ExecutionPolicy Bypass -File installer\package.ps1
```

**Linux** (needs `zip`):
```bash
bash installer/package.sh
```

The installer scripts live in `installer/`. They also work straight from the repo: if there's no `KMP` folder next to them they use `build/KMP`, so after building you can just run `installer\install.bat` or `bash installer/install.sh`.

---

### 3.4 Releasing an update (auto-update)
The game downloads updates from the `deploy` branch of the repo named in `Preloader/UpdateConfig.cs`. In this repo it already points at `disasterpiece-dev/BetterKarlsonMP`.

**If you fork this:** put your own repo there, otherwise your players will keep getting updates from this one:
```csharp
public const string Endpoint = "https://raw.githubusercontent.com/<your-github-name>/<repo>/refs/heads/deploy";
```
If it says `OWNER/REPO`, auto-update is off. Rebuild the Preloader after changing it, and give people the new `Preloader.dll` (with the installer) once.

**Every release:** build the client ([3.1](#31-building-the-client)), so the files are in `build/KMP`, then:

Windows (PowerShell):
```powershell
powershell -ExecutionPolicy Bypass -File installer\deploy.ps1
```
Linux:
```bash
bash installer/deploy.sh
```
It puts `KarlsonMP.dll`, `Preloader.dll`, `RiptideNetworking.dll` and `karlsonmp.bundle` on the `deploy` branch with a `hashmap` of their SHA-256 hashes, shows you what's going out and asks before pushing. Players get it the next time they click KarlsonMP. If nothing changed, it pushes nothing.

**Test builds first (beta channel):** add `--beta` (Linux) or `-Beta` (Windows) and it goes to the `deploy-beta` branch instead. Only players who typed `updatechannel beta` get it. When it works, give that exact build to everyone with `--promote` (`-Promote` on Windows). It copies `deploy-beta` to `deploy` byte for byte, so nobody gets anything you didn't test:
```bash
bash installer/deploy.sh --promote
```
```bash
bash installer/deploy.sh --beta
```

**Server releases:** servers update from GitHub releases, not from a branch. Make the three archives (Linux x64, Linux ARM64, Windows) with the version in them:
```bash
bash installer/package-server.sh v1.1.0
```
That needs the .NET SDK and `zip` and puts them in `dist/`. Then make a GitHub release with **exactly that tag** (`v1.1.0`) and attach all three files. Servers pick it up within an hour (once they're empty). Tick **"Set as a pre-release"** to only send it to servers with `update_channel=beta`. Servers install whatever the newest release for their channel is, so don't delete or re-upload files of a release once servers might have it, make a new tag instead.

How the updater keeps this safe: it only talks to GitHub over HTTPS **with** certificate checks (the original KarlsonMP updater turned those off), it checks every file against its hash before replacing anything, it only writes plain file names into the KarlsonMP folder, and if anything goes wrong it starts the game with the files that are already installed.

> **Important:** auto-update means whatever lands on the `deploy` branch runs on every player's PC. Anyone who can push to your repo (or who gets into your GitHub account) could ship them anything. Turn on two-factor authentication on GitHub and be careful who you give write access to.

## 4. Compatibility notes
- **Protocol version is unchanged (5).** The modded client can join official servers, where the new features just don't show up (no extra guns, plain kill feed and so on). Official clients can join modded servers too, **but on the new maps they spawn in the void**, so everyone on a modded server should use the modded client.
- Every new network field is optional and appended at the end of existing packets, so mixed versions don't crash each other.
- Sliding/jumping restrictions are enforced by the client. A cheater with a hacked client can get around them, same as anything else in KarlsonMP, since the game trusts the client.
- **Other players see the gun you're holding** (C2S 11 / S2C 31, the server remembers everyone's current gun and sends it to people who join later). Every gun is drawn exactly where the default pistol sits: same hand, same rotation, its middle on the pistol's middle, so it doesn't matter where a model's pivot is. It's a plain model with no game scripts on it, so nothing can drag it around. Each model has a built-in length compared to the pistol (AK and shotguns about 2.2x, Uzi 1.3x, and so on, see `LengthVsPistol` in `KarlsonMP/Player.cs`). On top of that, an optional extra nudge and size multiplier come from the server's weapon list (the last two values on each weapon in `ServerNET_CORE/Loadouts.cs`: offset in meters right/up/forward, and a size multiplier). They also see your grapple rope (C2S 12 / S2C 32, sent only when it attaches, moves or lets go, so it costs basically nothing). They don't see your muzzle flash. Boomer explosions are relayed too (C2S 10 / S2C 30). Official clients get the old-style weapons on a modded server: no Boomer explosions, the grappler probably shows up as a broken gun, and they cycle through all 9 with no inventory.
- **Tag slaps** use a new packet, S2C 36 (push: an impulse on your rigidbody), which older clients ignore. The **admin panel** gets the server state in the `Admin` gamerule, only sent to admins.
- **Player colors** reuse the old colorPlayer packet (S2C 15) with a `#rrggbb` value. Older clients ignore colors they don't know.
- **Console commands** travel as chat messages starting with the invisible character U+0001 (both ways), only when the server sent `RemoteConsole=1`, so they never show up as chat on an older server.
- **Tag** uses new packets: C2S 14 (tag a player), S2C 34 (freeze), S2C 35 (nametag color), the `TagMode` / `TagReach` / `TagHitbox` / `TagXRay` / `TagHud` gamerules (and, in every gamemode, `Vote` for the vote panel, `VoteTypes` / `MapList` / `ModeList` / `CurMap` / `CurMode` for the vote menu, `Inventory`, `PlayerColors`, `ClearChat` and `RemoteConsole`) (`TagHud` carries the round state so the client draws the timer and role itself; older clients still get the old text HUD) and a spawn marker (`y = -99997`) that means "the level's own start point". (There's also an unused `y = -99998` marker for seeded random points on the nav mesh, from an earlier version.) Official clients can't tag, don't freeze and spawn in the void on the original levels, so Tag needs the modded client.
- The Boomer fires Karlson's own rocket, so the flight, the drop and the knockback are exactly the game's. Damage to other players (90 direct, falling off over 6m) is worked out by the shooter's client where the rocket blows up, like all other damage. Other players see the rocket fly too: the shooter sends its start position, rotation, velocity, gravity and drag once (C2S 13 / S2C 33), and every client flies its own copy with the same physics. The copy is visual only (it can't push or hurt anyone) and disappears when it hits something or the shooter's explosion arrives. If the mod can't find the Boomer's rocket in your game files it says so in the console and falls back to an instant hitscan explosion.
- The Race gamemode needs custom maps with `zones` data. It doesn't work on the built-in maps (that was already the case before these changes).

## 5. Troubleshooting
- **Open the console with `` ` ``.** Errors show up there, and the full log is `KarlsonMP.log` in the KarlsonMP folder.
- **"Failed to apply Harmony patches"** means your game's `Assembly-CSharp.dll` was modified by something else. Reinstall Karlson.
- **"`PlayerMovement.Jump not found`" / "`PlayerMovement.Look not found`"** in the console: the jump block or the aim sensitivity reduction couldn't hook into the game. The rest of the mod still works.
- **A player looks shrunk and their camera is low:** their body got stuck at crouch size. The mod now fixes that by itself within a frame and writes `[Crouch] body was stuck crouched ... fixed it` to the console (once per session). If it still happens, send that console line.
- **Stuck or weird after an update:** look at `update-log.txt` in the KarlsonMP folder. Deleting `KarlsonMP.dll` and starting again re-downloads it.
- **Installer says it can't reach GitHub:** it needs internet to fetch the official KarlsonMP libraries. Check your connection, or do the [manual install](#manual-install-if-you-dont-want-to-run-a-script).
- **Installer says Karlson is running (Windows):** close the game, Windows won't let anything replace DLLs the game has open.
- **The mod went back to the official version by itself:** you didn't replace `Preloader.dll`, so the official auto-updater overwrote your files. Redo [Step 2](#step-2-copy-the-modded-files-over-it).
- **Players can't connect to your server:** check that UDP (not TCP) `11337` is open and forwarded, and that they typed `ip:port`.
- **Hotbar layout is messed up / a gun is missing from the hotbar:** press `U` and fix it, or delete `hotbar.txt` in the KarlsonMP folder to go back to the server's default (first 5 guns).
- **`!admin` doesn't work:** make sure `adminpass` exists next to the server and has no trailing newline.

## Credits
- KarlsonMP reborn: devilExE, models by nonagon ([karlsonmodding/KarlsonMP](https://github.com/karlsonmodding/KarlsonMP), MIT license)
- Loadson: [karlsonmodding/Loadson](https://github.com/karlsonmodding/Loadson)
- Riptide networking: [RiptideKMP fork](https://github.com/devilExE3/RiptideKMP)
- Karlson by Dani
