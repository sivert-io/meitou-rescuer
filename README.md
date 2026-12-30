![Meitou Rescuer](images/banner.jpg)

# Meitou Rescuer

Your wounded get carried to a bed.

> **Early Alpha.** It's been tested in the game, but nobody has played with it for long yet. If something is off, or you want it to work differently, [open an issue](https://github.com/sivert-io/meitou-rescuer/issues).

| | |
|---|---|
| **Website** | [mods.sivert.io/rescuer](https://mods.sivert.io/rescuer) |
| **Needs** | Meitou 0.51.0 or newer |
| **Tested on** | Meitou 0.53.0 |
| **License** | [PolyForm Noncommercial 1.0.0](LICENSE.md) |

An unofficial community mod for [Meitou](https://github.com/VlcekM/MeitouClient), the open-source Kenshi client. The Meitou team didn't make it and doesn't endorse it.

![Two people running along the wall of a base](images/re_1_running.jpg)

## Install

1. [Subscribe on the Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3866558545).
2. Enable **Rescuer** in the Meitou launcher's mod list.
3. Click **Main menu** in the launcher and load your save from there. Don't use **Continue** the first time. It loads the mods your save was made with, so this one won't be on.

![Main menu in the Meitou launcher, next to Continue](images/launcher.jpg)

Steam keeps it up to date.

<details>
<summary><b>Install without Steam</b></summary>

1. Download **Rescuer.zip** from the [latest release](https://github.com/sivert-io/meitou-rescuer/releases/latest).
2. Unzip it into Kenshi's `mods` folder, so you get `Kenshi\mods\Rescuer\Rescuer.dll`. With Steam that's usually `C:\Program Files (x86)\Steam\steamapps\common\Kenshi\mods`.
3. Enable it and start with **Main menu**, as above.

To update, close the game and unzip the new release over the old folder. The game locks the mod while it runs.

</details>

<details>
<summary><b>Build from source</b></summary>

Needs the .NET 11 SDK. Run `.\build.ps1`. It builds the mod and copies it to Kenshi's `mods\Rescuer`. Set `KENSHI_PATH` or pass `-KenshiPath` if Kenshi isn't in Steam's default folder.

</details>

## How to use it

**1. Pick a rescuer.** Right-click one of your people and choose **Make rescuer**. Somebody good at first aid is a safe choice. You can have as many as you like.

![Make rescuer in the right-click menu on Kang](images/re_2_menu.jpg)

**2. Check who has the job.** Click someone, and their panel in the bottom left says **Rescuer** with On or Off. Click that line to change it.

![Kang's panel says Rescuer On](images/re_3_panel.jpg)

**3. Give them what they need.** They need first aid kits in your storage and a free bed at home. If there's no free bed, you get a message.

## Good to know

- Work first, rescue when needed. When nobody is hurt, they do their normal work like everyone else.
- They stay out of the fight. Rescuers keep their distance from enemies and back off if any get close. You choose how far away is safe.
- The worst off goes first. If several people are down, they start with the one who needs it the most.
- They get their own first aid kits. When they run out, they take more from your storage.
- You're still in charge. Give a rescuer an order yourself, and they do that first.
- It needs the Meitou interface, not the classic one.
- They start with a safe distance of 30 metres and go up to 300 metres to get someone. You can change both in the game's mod settings.
- They also treat people who are hurt but can still walk. You can turn that off.
- It works together with my Alarm Bell mod.
- They're careful, but an enemy can still catch them.

## Something not working?

- Check that the mod is on in the launcher, and that you started with **Main menu**, not **Continue**.
- Is your rescuer only standing there? There may be an enemy close to the wounded. They go in when it's clear, or when you set a shorter **Safe distance**.
- Do you get a message that they can't get to someone? There's a locked gate or a cliff in the way.
- Still stuck? [Open an issue](https://github.com/sivert-io/meitou-rescuer/issues) with your Meitou version and what you see. A screenshot helps a lot.

<details>
<summary><b>Releasing (for maintainers)</b></summary>

- **GitHub:** push a tag like `v0.2.0`. GitHub Actions builds the mod and attaches the zip to a release.
- **Steam Workshop:** run `.\publish.ps1 -Note "What changed"` on Windows. It uploads through the Steam that's running, so there's nothing to sign in to. You need Kenshi installed. The first run creates a private item and saves its id in `workshop/id.txt` (commit it). Add `-Public` to make it public. An optional `workshop/preview.png` (under 1 MB) becomes the Workshop picture.

</details>

## License

[PolyForm Noncommercial 1.0.0](LICENSE.md). Free to use, share and change for anything noncommercial. Commercial use isn't allowed.

## My other mods

Each mod works on its own. [Get them all in one collection.](https://steamcommunity.com/sharedfiles/filedetails/?id=3861093187) Or see them all at [mods.sivert.io](https://mods.sivert.io).

[![Meitou Work Manager](https://raw.githubusercontent.com/sivert-io/meitou-work-manager/main/images/banner.jpg)](https://github.com/sivert-io/meitou-work-manager)

**[Meitou Work Manager](https://github.com/sivert-io/meitou-work-manager)**: Puts everyone in your base on the job they're best at.

[![Meitou Alt Overview](https://raw.githubusercontent.com/sivert-io/meitou-alt-overview/main/images/banner.jpg)](https://github.com/sivert-io/meitou-alt-overview)

**[Meitou Alt Overview](https://github.com/sivert-io/meitou-alt-overview)**: Hold Alt to see what every farm and machine is doing.

[![Meitou Recruit](https://raw.githubusercontent.com/sivert-io/meitou-recruit/main/images/banner.jpg)](https://github.com/sivert-io/meitou-recruit)

**[Meitou Recruit](https://github.com/sivert-io/meitou-recruit)**: Pay people to join, or turn your prisoners into recruits.

[![Meitou Item Finder](https://raw.githubusercontent.com/sivert-io/meitou-item-finder/main/images/banner.jpg)](https://github.com/sivert-io/meitou-item-finder)

**[Meitou Item Finder](https://github.com/sivert-io/meitou-item-finder)**: Type a name, and every chest, machine and person that has it lights up.

[![Meitou Alarm Bell](https://raw.githubusercontent.com/sivert-io/meitou-alarm-bell/main/images/banner.jpg)](https://github.com/sivert-io/meitou-alarm-bell)

**[Meitou Alarm Bell](https://github.com/sivert-io/meitou-alarm-bell)**: Ring a bell when raiders come. Fighters take their posts, everyone else hides.

[![Meitou Raid Warning](https://raw.githubusercontent.com/sivert-io/meitou-raid-warning/main/images/banner.jpg)](https://github.com/sivert-io/meitou-raid-warning)

**[Meitou Raid Warning](https://github.com/sivert-io/meitou-raid-warning)**: See who's coming to your base, how many they are and when they get there.

[![Meitou Auto Equip](https://raw.githubusercontent.com/sivert-io/meitou-auto-equip/main/images/banner.jpg)](https://github.com/sivert-io/meitou-auto-equip)

**[Meitou Auto Equip](https://github.com/sivert-io/meitou-auto-equip)**: One click, and everyone puts on the best gear you own.

[![Meitou Shop](https://raw.githubusercontent.com/sivert-io/meitou-shop/main/images/banner.jpg)](https://github.com/sivert-io/meitou-shop)

**[Meitou Shop](https://github.com/sivert-io/meitou-shop)**: People from the towns near you come to your base and buy your stuff.

[![Meitou Stock Warning](https://raw.githubusercontent.com/sivert-io/meitou-stock-warning/main/images/banner.jpg)](https://github.com/sivert-io/meitou-stock-warning)

**[Meitou Stock Warning](https://github.com/sivert-io/meitou-stock-warning)**: Tells you before the food runs out.

[![Meitou Unload](https://raw.githubusercontent.com/sivert-io/meitou-unload/main/images/banner.jpg)](https://github.com/sivert-io/meitou-unload)

**[Meitou Unload](https://github.com/sivert-io/meitou-unload)**: Everyone empties their bags into the right chests.

[![Meitou Sell Junk](https://raw.githubusercontent.com/sivert-io/meitou-sell-junk/main/images/banner.jpg)](https://github.com/sivert-io/meitou-sell-junk)

**[Meitou Sell Junk](https://github.com/sivert-io/meitou-sell-junk)**: Sell all your rusted swords with one click.
