# Factory Seat

**A career mode for Le Mans Ultimate, RaceRoom and rFactor 2.** Free and unofficial.

Race your way to a Hypercar seat, one season at a time: up the GT road from LMGT3, or the prototype road through LMP3 and LMP2. Or start a Factory Seat career: one driver and one record, climbing a four-tier ladder across the sims you have. You need Le Mans Ultimate for either one; RaceRoom and rFactor 2 are optional. You race in the sim as usual. Factory Seat gives you each race weekend's briefing, picks up your results when you finish, and runs the championship, your reputation, loyalty, sponsors and the team offers between seasons.

> Factory Seat is a fan project. It is not affiliated with, endorsed by or connected to Studio 397, Motorsport Games, KW Studios, the ACO, the FIA WEC or IMSA.

**New here?** [Watch the 4-minute setup video](https://youtu.be/5sPuL5LckAg): download, first career, your first counted race.

![One career across three sims: seven seasons, from the Radical Cup in rFactor 2 and the Aquila CR1 Cup in RaceRoom to a Hypercar seat in Le Mans Ultimate](docs/screenshots/career.png)

| Race briefing | Off-season offers |
| :---: | :---: |
| [![Race briefing for the Spa 4 Hours](docs/screenshots/briefing.png)](docs/screenshots/briefing.png) | [![Season review and team offers](docs/screenshots/off-season.png)](docs/screenshots/off-season.png) |
| **Season calendar** | **Championship standings** |
| [![Season calendar](docs/screenshots/calendar.png)](docs/screenshots/calendar.png) | [![Championship standings](docs/screenshots/standings.png)](docs/screenshots/standings.png) |

## Features

- **Three sims, one career.** A Factory Seat career takes one driver up four tiers in LMU, RaceRoom and rFactor 2. It only offers seats in sims it finds on your PC, and asks before a season or a race moves to another one.
- **Two roads to Hypercar.** The GT road (LMGT3, better GT teams, then a make's factory Hypercar) or the prototype road (LMP3, LMP2, Hypercar). You only move up when a team offers you a seat.
- **Loyalty.** Seasons with a make (or, in LMP3 and LMP2, a team) take you from Unknown to Factory driver, and makes that know you call more often. How you leave a team counts, and every offer says what signing it does.
- **Test days.** A team a class up, or from the other road, may try you out before a season: 8 laps in their car against the fastest AI lap.
- **IMSA beside the WEC.** Teams with the budget run both championships, each with its own standings (needs three IMSA rounds in packs you own).
- **GTE Classic,** a career of its own in the 2023 WEC: start in a privateer Am seat and earn a factory Pro drive.
- **Rivals.** Keep tangling with, or finishing next to, the same AI driver and they become your rival in the paddock press.
- **Achievements and a 3D trophy room.** 20 achievements to earn (a few of them secret), a trophy for every track and a cup for every title, records, and a season card to share.
- **New Game+.** Retire a career into the Hall of Fame, then climb the ladder again on a raised floor: tougher AI, a third of the races wet, damage on, and every race checked against it. Your retired careers unlock head starts.
- **Season builder.** A default world or European calendar for your class, with every race's length adjustable and events you can add, reorder or make up yourself.
- **Race briefings** in each sim's own menu names, so you can copy them straight across: track and layout, car, race length, fuel use and tire wear. LMU briefings add Time Scale, start time and a pit plan.
- **Automatic results.** Leave the app open while you race. It watches your sims' results folders and pops up when the race ends. Only races that match the briefing count, so test drives and online races never do.
- **Championship standings** for every class, with WEC-style points, double points at the 24-hour races, and pole points.
- **Reputation and team offers.** Results against your team's target, wins, clean racing and big-event wins build your reputation. Better teams call as it grows, and big wins get you noticed mid-season.
- **Sponsors.** Personal deals with their own goals. Brands from your car's home region call more often, especially once you've built their livery, and you can add your own brands.
- **Guest drives** at Daytona, Sebring and Petit Le Mans, outside the championship.
- **Pace check.** Compares your best laps with the fastest AI in your class and tells you whether to raise or lower AI Strength.
- **Track maps** traced from OpenStreetMap.
- **Streaming.** An OBS overlay for the next race, and a row for Milky28's free [SimHub Companion](https://github.com/Milky28/factory-seat-companion).
- Several careers side by side, automatic backups, export and import, dark and light themes.
- **8 languages:** English, German, French, Spanish, Brazilian Portuguese, Italian, Hungarian and Korean. [Spot a bad translation?](../../issues/new?template=translation.yml)

## Install

Prefer to watch? The [setup video](https://youtu.be/5sPuL5LckAg) walks through all of this in 4 minutes.

1. Download `FactorySeat-Setup-x.y.z.exe` from [Releases](../../releases).
2. Run it. It installs for your Windows user and doesn't need admin rights. The installer isn't code-signed, so you may get a warning or two:
   - **Edge** may say the file "isn't commonly downloaded" in its download list. Choose **⋯ → Keep**, then **Keep anyway**.
   - **Windows SmartScreen** may warn about an unrecognized app when you run it. Choose **More info → Run anyway**.
3. On first start, point the app at your Le Mans Ultimate folder. It finds it through Steam if it can.

It needs Le Mans Ultimate, Windows 10 or 11 (64-bit) and the Microsoft Edge WebView2 Runtime, which Windows 11 and most Windows 10 PCs already have.

Every release lists the installer's SHA-256 checksum and a link to its VirusTotal scan, so you can check the download before running it. The full source is in this repo too.

### Linux

For LMU through Steam's Proton on a 64-bit Linux desktop.

1. Install WebKitGTK, which draws the app's window. On Ubuntu, Mint or Debian:
   ```
   sudo apt install libwebkit2gtk-4.1-0 gstreamer1.0-plugins-good
   ```
2. Download `FactorySeat-x.y.z-linux-x64.tar.gz` from [Releases](../../releases), unpack it, and run `./install.sh` in the unpacked folder. It installs for your user (no root) and adds Factory Seat to your applications menu. `./install.sh --uninstall` removes it.
3. On first start, point the app at your Le Mans Ultimate folder. It finds it through Steam if it can (native, Flatpak or Snap Steam).

The Linux build is new, so if something doesn't work, a [bug report](../../issues/new/choose) helps a lot. Starting it from a terminal as `FACTORY_SEAT_DEBUG=1 ~/.local/share/factory-seat/factory-seat` prints what the app is doing, which is useful to paste in. Known so far: the interface sounds may be silent.

## How a race weekend works

1. Open your career and read the **Next race** briefing.
2. Press **Start race weekend**. Only results written after this count.
3. Set up the race in the sim the briefing names, with the briefing's settings, and race. That's an offline Race Weekend in LMU, and a single-player race in RaceRoom or rFactor 2. Practice and qualifying are optional.
4. When the race ends, the app pops up with your result. Count it, and the standings update.

At the end of the season you get a review, a reputation change, and offers for next season.

## Good to know

- **The app only reads the files your sims save.** It never changes game files or settings, and it doesn't automate anything in any of the games.
- **What you own.** LMU and RaceRoom install everything whether you own it or not, so you tick what you've bought (RaceRoom's free content always counts). rFactor 2 only installs what you own, so the app reads that itself. Offers and calendars only use what you have.
- **Your careers** are saved in `%AppData%\LmuCareer` (`~/.config/LmuCareer` on Linux). Uninstalling asks before it deletes them.
- **Network:** the app's only online request is an optional check for a newer release on GitHub when it starts. You can turn it off in Settings. The app collects no data and has no accounts or servers. Its window is drawn by Microsoft's WebView2 runtime, a Windows component that may contact Microsoft for its own updates, just as it does for other apps that use it.
- **Factory Seat Companion** is a free SimHub overlay by Milky28, a community project separate from Factory Seat. It checks LMU's race setup against your briefing right over LMU's menus, so you don't have to switch windows, which helps when you're streaming or recording. Get it on [its GitHub page](https://github.com/Milky28/factory-seat-companion).
- **Code signing:** official Windows releases are built by GitHub Actions from this public source; see the [code signing policy](docs/CODE_SIGNING.md).

## FAQ

**Do I need all three sims?**
No. You need Le Mans Ultimate; RaceRoom and rFactor 2 are optional. A Factory Seat career only offers seats in the sims it finds on your PC, and with only LMU it starts in the European Le Mans Series. RaceRoom is free on Steam, and so are three of its junior series. A version that doesn't need LMU is planned.

**Factory Seat can't find my rFactor 2 or RaceRoom. What now?**
It looks for them through Steam when it starts. If you've only just installed rFactor 2, run it once and make sure it has a track installed, then restart Factory Seat. If it still isn't found, set the folder yourself in **Settings**: pick the game's main folder, not one inside it.

**Does it work online?**
No, a career is raced offline against the AI, in all three sims:

- **Le Mans Ultimate:** an offline Race Weekend.
- **RaceRoom:** a single-player race.
- **rFactor 2:** a single-player race weekend.

Only the race that matches your current briefing counts. Online races, test drives and any other offline races are ignored, so you can race whatever else you like in any of them without affecting your career.

**Does the LMU API ban affect Factory Seat?**
No. Factory Seat doesn't use any LMU API, online or local. It only reads the files LMU saves on your own PC (race results, settings and saves). RaceRoom and rFactor 2 work the same way: files on your PC, nothing else. It never talks to any of the sims' servers, never logs in to your accounts, and never changes the games. Its only internet connection is checking GitHub for app updates.

**Do I need all the DLC?**
No. Calendars, cars and offers stick to what you have in each sim:

- **Le Mans Ultimate:** tick the packs you've bought when you start a career. With only the base game, calendars use the base tracks, and LMP3 is raced in the free ADESS AD25.
- **RaceRoom:** tick the cars and tracks you've bought. The free ones always count, and they're enough to start with: Formula RaceRoom Junior, the Alpine A110 Cup and the Aquila CR1 Cup are all free junior series.
- **rFactor 2:** nothing to tick. The app uses the cars and tracks you have installed. Many of them are free on the Steam Workshop, so subscribe to the ones you want, then start rFactor 2 to let it install them.

Bought something later? On your career's **Career** tab, under **Your content**, press **Edit packs** and tick it. New rFactor 2 content is picked up by itself.

**Edge says the file "isn't commonly downloaded", or Windows says "Windows protected your PC". Is it safe?**
Both are SmartScreen. It shows for any installer that isn't code-signed, and code signing costs money a free fan project doesn't have. Choose **More info → Run anyway**. If you'd like to check first, every release lists the installer's SHA-256 checksum and a VirusTotal scan, and the full source is in this repo.

**Can I save a race partway and finish it later?**
In LMU, yes. Save it as usual. When you leave the race, LMU writes a results file that looks like you quit. Factory Seat spots the save and waits instead of asking whether to count a DNF. Don't press **Start race weekend** again: the weekend is still running. Load the save from LMU's race weekend saves, finish the race, and the result pops up then. RaceRoom and rFactor 2 races have to be finished in one go. If you quit a RaceRoom race early, it doesn't save a result, so the round is still there to race again.

**Can my teammate drive a stint?**
Not yet. LMU removed the AI takeover button in 2024, so you drive the whole race. The briefing gives you a pit plan instead of driver swaps. Your teammate shares the car's points.

**I race a custom team (Race Control) or a real team's livery. Does that work?**
Yes. Leave the car number and team blank when you start a career, and the app learns them from your first race. Race Control custom-team cars in LMU are recognized whatever number they run.

**A race didn't count. Why?**
A race only counts if it matches the briefing: the right track and layout, your career car, an offline race, and started after you pressed **Start race weekend**. Forgot to press it? If a matching race finished in the hour before you do, the app asks whether to count it. If the track, layout and car are right but settings are off (race length, fuel use, tire wear), or there are fewer than 8 cars in your class, the app asks whether to count it anyway, however many are off. In LMU, Fuel Usage, Tyre Wear and Time Scale only take effect from LMU's **Event Settings › Advanced** page. If nothing popped up, open the career and press **Check now**, which tells you why the race didn't match.

## Feedback and ideas

Got an idea, a question, or a career story to share? [Start a discussion](../../discussions). Ideas and Q&A both have their own categories, and there's **Show and tell** for your careers.

**Spot a bad translation?** Something in your language reads wrong or gets cut off? [Send a translation fix](../../issues/new?template=translation.yml): no code needed, just what it says and what it should say. Fixes go in the next update, credited in the release notes.

## Reporting a bug

[Open an issue](../../issues/new/choose) using the bug report form. The things that help most:

- Your version, from **Settings › About**.
- What happened, and what you expected to happen.
- The error log at `%AppData%\LmuCareer\page-errors.log`, if there is one. You can paste that path into the Explorer address bar.
- For a race that wasn't picked up correctly, the race's results file, zipped. LMU and rFactor 2 keep them in the game's folder under `UserData\Log\Results`, and RaceRoom in `Documents\My Games\SimBin\RaceRoom Racing Experience\UserData\Player1\SessionReports`. Results files and career saves contain your in-game driver name.

Your careers are saved in `%AppData%\LmuCareer\careers`, with the last three versions of each kept as `.bak1` to `.bak3`.

## Building from source

You need the .NET 10 SDK on Windows.

```
dotnet test tests/LmuCareer.Core.Tests
dotnet run --project src/LmuCareer.App
```

To build the installer, install [Inno Setup 6](https://jrsoftware.org/isinfo.php) and run `installer\build.ps1`. The installer is written to `publish\installer\`.

To build the Linux release (with Python and Pillow), run `python installer/build-linux.py`. The tarball is written to `publish/linux/`.

The code is split like this:

- `src/LmuCareer.Core` has the results parser, scoring, careers, offers, sponsors and the content catalog.
- `src/LmuCareer.Host` is everything behind the app's window, shared by Windows and Linux.
- `src/LmuCareer.App` is the Windows app (WPF + WebView2), with its screens in `wwwroot` and translations in `locales`.
- `src/LmuCareer.Linux` is the Linux app (Photino + WebKitGTK).
- `src/LmuCareer.Cli` is a small developer tool.

Track outlines are rebuilt with `python tools/trackmaps.py build`.

## Support

Factory Seat is free and always will be. If it's put some extra miles on your sims, you can [buy me a coffee on Ko-fi](https://ko-fi.com/factoryseatlmuapp). Totally optional, and very appreciated.

## Credits

- Track outlines: map data © [OpenStreetMap](https://www.openstreetmap.org/copyright) contributors, ODbL.
- Barlow Condensed font by The Barlow Project Authors, SIL Open Font License 1.1.
- Montserrat font by The Montserrat Project Authors, SIL Open Font License 1.1.
- Ubuntu font by Canonical Ltd., Ubuntu Font Licence 1.0.
- 3D trophy room built with [three.js](https://threejs.org/) (MIT).
- Team and event names are used only to describe the racing. No logos or game assets are included.

## License

[MIT](LICENSE). Third-party credits are in [NOTICE](NOTICE).
