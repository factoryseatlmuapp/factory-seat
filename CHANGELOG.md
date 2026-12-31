# Changelog

## 2.0.0

- **Factory Seat careers: one driver, three sims.** A new kind of career climbs a four-tier ladder across Le Mans Ultimate, RaceRoom and rFactor 2, with one record, one reputation and one trophy room. Factory Seat finds the sims you have and only offers seats in those; with only LMU, you start in the ELMS. Le Mans Ultimate is still required; RaceRoom and rFactor 2 are optional. Briefings use each game's own menu names, and a season wears its sim's colors.
- **Your LMU careers carry over unchanged.** They stay LMU careers and open where you left them.
- **Two short tours.** One shows players with careers what's new in 2.0; the other walks through a new career's first race: the seat, the settings, the button that makes a race count, and the ladder. Settings › What's new tour shows them again.
- **It asks before you switch sims.** The season builder, the first race in another sim and signing early for one all say so in a big box, and ask you to confirm.
- **Test days look like test days.** The page says it isn't a race and which race comes next, with tick boxes and the practice weather. Test days no longer take a race number, so round 4 is the fourth race.
- **Sponsors show what they'll really pay.** Rewards scale with race length, and the card now shows the number for your season. Starting the first race with offers still open asks first, since they close once it counts.
- **A mid-season sponsor's livery bonus counts from the race after you sign,** not from round 1.
- **A team's status is judged on a whole season,** not on the table after one race.
- **Win the title and people notice:** a headline, a word from the boss, and "Champion" on the season's review.
- **DNF and DQ show in the standings,** in place of a dash.
- **An ELMS LMP2 title reviewed before 1.5.3 gets its review back.** 1.5.3 fixed the standings (#37) but left seasons already reviewed as they were, so a championship won could still read NC or P17 with the target missed, and without the reputation and loyalty it earned. Opening the career now reviews such a season again and pays the difference. Only LMP2 seasons are checked; nothing else moves. Thanks to Aysedasi for the report.
- **IMSA's sprints at their real length.** Indianapolis, Laguna Seca and COTA can run the full 2 h 40, and Long Beach its 1 h 40. Before, the choices were only the steps LMU's arrows take (2 h 24, then 3 h). LMU's slider stops in between, so the briefing says to drag it. Thanks to alejandro__________07 for the report.
- **Achievements for all three sims.** One-Make Man, Long Way Round, Am to Pro and The Sonny Hayes Experience can now be earned in any sim that has the cars for them, and there are three new ones for Factory Seat careers.
- **An offer on another road says what it costs.** Teams in another discipline see less of your reputation: the offer's card now shows how much before you sign.
- **Offers are harder to miss.** After a test day, the improved offer is right there in the message, and the Next race page gives a last call when an offer runs out with this race.
- **Closing Factory Seat and opening it again right away no longer crashes it** with "The requested resource is in use".
- **Formula Renault 3.5 and Formula 2 each race their own calendar** in rFactor 2, Circuit d'Azur in May for one and Brands Hatch in July for the other.
- **Any class a tier up can call you,** so an open-wheel driver can end up in Formula E, not only IndyCar.
- **The intro waits for its sound,** so the fly-by plays on a first launch too, and it's louder.
- **Factory Seat is free and always will be.** If you're enjoying it, you can buy me a coffee: the Ko-fi link from Settings › About is now at the bottom of the season's end screen too.

## 1.5.3

- **Fixed: an ELMS LMP2 season was reviewed on Le Mans alone.** LMU calls the ELMS LMP2 class "LMP2_ELMS" and the WEC one, Le Mans included, plain "LMP2", and Factory Seat kept them apart: the season split into two tables, and the end-of-season review read only the Le Mans one. Win the ELMS and retire at Le Mans, and the review called it P17 and took reputation for it. Now they're one class everywhere: standings, the review, sponsor objectives and your target. A season that's running corrects itself when you open it; a season already reviewed keeps its review. Thanks to Romutti for the report. (#37)

## 1.5.2

- **Fixed: nothing could be clicked after the opening animation.** When the Valkyrie fly-by played, the animation ended but stayed over the app, invisible, and took every click. Thanks to Countdow for the quick report. (#36)

## 1.5.1

- **Random weather.** Pick it for a career (when you make it, or any time on the Career tab): **Simplified** rolls each session dry or wet; **Complete** gives a sky and a temperature for each of the five parts LMU splits a session into, in your LMU units (°F or °C). It rains as often as it really does there: Spa and Fuji often, Qatar and Bahrain almost never. Set it in LMU's weather editor; when the race comes in, Factory Seat reads LMU's weather (the weekend's save, or the track's weather file) and checks dry against wet, part by part. A miss is a note after the race, never a lost race. On New Game+, a wet round rains all race long. Factory Seat still only reads LMU's files: now the weather files and Settings.JSON too. Thanks to carbdaymau for the idea. (#31)
- A test day or guest drive accepted before 1.5 at an ELMS venue now gets the ELMS car too. The 1.5.0 fix (#30) only covered ones made after it, so an older LMP2 test at Silverstone's ELMS layout still asked for the WEC Oreca and its laps didn't count. Opening the career sets it right; finished rounds are left as they were. Thanks to Hendrix27x for the report.
- **Seasons that mix WEC and ELMS rounds.** In LMU each championship's season has its own layouts and its own grid, so the briefing now says which season to pick the car from at each round (ELMS 2026 at Le Castellet, WEC 2026 at Spa's WEC layout), or warns when LMU doesn't list the car in that championship. Your car's number is from one grid only (the WEC's for LMGT3 and Hypercar, the ELMS's for LMP3 and LMP2), so in the other championship any livery of your car counts, and racing there doesn't change your number. Before, an LMGT3 at an ELMS round was asked for a WEC number that isn't on the ELMS grid. Thanks to Low_Alternative425 for the report.
- **Teams and cars: open or true to life.** Pick it for a career (when you make it, or any time on the Career tab). **Open** is as before: any team on LMU's grids can call, in any car LMU has for it. **True to life** keeps offers, test days and guest drives to the real 2026 grid: no Porsche 963 or Glickenhaus seat in a 2026 season, no one-off Le Mans entry calling all year, and guest drives at Daytona, Sebring and Petit Le Mans only in cars that ran in IMSA (a Cadillac, not a Ferrari 499P). Offers already made stay. Older careers stay open. Thanks to carbdaymau for the idea.
- **A custom event keeps its month.** The month you pick when you make one placed it in the season, then was dropped: once the career started, the calendar showed no month for it, and guest races and IMSA rounds went in as if it had none (a January Daytona landed after a February custom opener). Custom events made before 1.5.1 can't get theirs back. Thanks to carbdaymau for the report.
- **A short grid asks first.** A race with fewer than 8 cars in your class (you included) is now a near miss: "only 3 cars in your class on the grid, a full field is at least 8". If your PC needs a smaller field, count it anyway; it just isn't counted without asking anymore, since a win against two AI cars isn't much of a win. Other classes on the grid don't count toward the 8. Weekends started before 1.5.1 aren't checked.
- **Lighter on the GPU with Preferred garage space.** The dark theme's slow glint of light across the carbon repainted the whole window all the time and used about 30% more GPU. It's now off unless you turn on **Settings > Display > Light sweep**. **Premium garage look** (on by default) next to it turns the perk's carbon-and-colour look off altogether if you'd rather have the standard screens; the perk itself still counts. Both apply right away. Thanks to thebaz for the report. (#34)
- **Teams' standings count all your results for your team.** LMU writes the team of whichever livery you raced, so a round counted in another team's livery gave that team your points and win in the teams' table (the drivers' table was right). Now every result of yours counts for your career team, and an existing season's table corrects itself when you open it.
- Settings: Language has its own section at the top, and its buttons no longer squeeze the description into a thin column.
- Hungarian: four spelling fixes. Thanks to NegÆntropie.
- **The opening animation has sound:** a real Aston Martin Valkyrie flying past, with the lap finishing as it goes by. It follows the Settings volume and mute; a click or key still skips it.
- **Indianapolis and Watkins Glen** (LMU 1.5's US Track Pack 3) are in. IMSA seasons get two more rounds: the Six Hours of The Glen in June (LMP2 races it too, like the real series) and the Battle on the Bricks at Indianapolis in September (a 2h40 sprint, GTP and GTD only). They join only when US Track Pack 3 is ticked in your packs, and only from the next season you build. Both tracks, including Watkins Glen's short course, are there for custom events, named the way LMU's layout list names them ("Default", "Short Circuit"), each with its track map.
- **The NASCAR Garage 56 Camaro isn't part of careers.** It's a one-off with a class of its own, and LMU's AI can't drive it, so there are no rival Camaros to race and every result would be a class win by default. Drive it in LMU as much as you like; Factory Seat leaves it out. A one-off special for it may come later, but don't expect one soon.

## 1.5.0 "White Flag"

A career already under way switches to the new rules at its next season; a season that's running keeps the old ones.

- **Talk terms.** Off-season offers can be negotiated: what a season's reputation gains and losses are multiplied by, and up to 3 perks. Two counters, then the team's "Final offer". A team takes an ask, meets it part way, or refuses one past its limits (that costs no counter). Push too hard and it may walk away: 15% a counter, less when your form beats what it expects. A walked-away seat is gone, but a seat is always left: if every team walks, a back-marker takes you. After a season that fell short with only back-marker offers, take one or retire ("Retired, no seat", no Hall of Fame).
- **Seven perks:** Team backing (the season's first DNF costs no reputation), Preferred sponsors (one more offer and a third slot), Guest drive priority (one more guest seat, whatever your reputation), Development driver (a pre-season test a class up), Expert engineer (a debrief with every sector against the best AI, the ideal lap, and the lap your pace started to fade), Release clause, and Preferred garage space: while you hold it, the career's screens take on a premium look in the make's colours.
- **Mid-season offers.** After round 2, a team a tier or a class up can offer next season's seat when you're at or better than its target (always after a double-points win). At most 2 a season, never after the last round. Each arrives in the inbox with an answer-by round: sign early, talk terms, or turn it down. Signing early is announced and costs no reputation; you finish the season with your team. Unanswered, an offer lapses.
- **Test days that sway an offer.** A mid-season offer from a class up always brings a test day in its car before the deadline (from your own class, half the time). A good run moves the offer up a step; a poor or skipped one leaves it as it was.
- **Release clause:** under a contract that runs past this season, only this perk lets other teams call, mid-season and at the season's end.
- **Team prestige:** a team opens its offer at its standing, ×1.3 gains and losses at a front-runner, ×1.1 midfield, ×1.0 back-marker.
- **Reputation rules:** no cap on a season's gains; losses stop at 12 × the team's prestige (16, 13 or 12). Race items scale with race length up to 45 minutes. A back-marker finishing P7 or better earns a giant-killer bonus (+3, P5 +5, P3 +8). A Triple Crown race (Daytona, Sebring 12 Hours or 1000 Miles, Le Mans) won at 6 hours or more is worth +10.
- **More or fewer pit stops:** the race length window, now "Race length and pit stops" (also opened from "More or fewer stops" on the pit plan), lists one plan per number of stops: a 60-minute run of a 6-hour race offers 1 stop at Real (usual), 2 at x2 or 3 at x3. The race is checked against your pick. Thanks to carbdaymau.
- **The pace check suggests an AI Strength number:** "You're on AI Strength 87. Try 88." It reads the strength LMU saved for each race you ran, and stops at 105, LMU's top setting. Thanks to Phantoniso- for the idea.
- **Local sponsors** for South America, Switzerland, India and Hungary: 70 brands picked by players, each with its home city. Thanks to carbdaymau, AnthoxPointu and NaDs.
- A plan whose tank doesn't reach halfway now counts a stop each time it runs out (a 2-hour run of a 6-hour race at Real is 2 stops), instead of "pit around halfway".
- Test days and guest drives at an ELMS venue get the ELMS car, so LMU puts it on the layout. Thanks to DePylos for the report. (#30)
- **The briefing names layouts the way LMU's layout list does:** "Default" for a track's main layout (with the season where WEC and ELMS each have their own), "Layout 1A-V2", "Outer Circuit" and so on, with the calendar's name underneath. A race on the right circuit but another layout is now a near miss you can count, not ignored. Thanks to TheAlmightyHippo for the report, and Giacomo Chiappe and NegÆntropie for pointing at "Default".
- **For companion apps:** writing the career id to `start-weekend.request` next to `briefing.json` starts the race weekend, as the button does. `briefing.json` adds `pace.aiStrength`, `pace.suggested`, `pace.measuredAt` and `history[].aiStrength`. See `docs/briefing-json.md`.

## 1.4.0 "Full Push"

- **Achievements:** 20 in all, 15 for any career and 5 that only New Game+ can earn. A pop-up as each is earned, and the Career tab lists them all with progress; secret ones stay hidden until earned. A career from before 1.4 is credited with what it had already done. (#7)
- **The trophy room:** a 3D shelf with a trophy per track (a plate for each class win there) and a cup per title, for this career or all of them.
- **Records:** wins and poles in a season, win streak, title margin, seasons with one make, fastest to Hypercar, longest race won, hours raced.
- **Season card:** a finished season as a shareable image (copy, or save as PNG), with new records stamped.
- **New Game+.** Retire a career into the Hall of Fame once it has finished a season of 5 or more counted races in its first class. Its achievements unlock head starts for a New Game+ career: the ladder again on a raised floor. Each round sets its AI Strength from the class's band (LMGT3 90–95, LMP3 92–95, LMGTE 93–96, LMP2 95–98, Hypercar 99–104) with aggression on High; a third of the rounds are wet, picked by each track's chance of rain; damage is on by race length (100% up to 30 minutes, 75% to 90, 60% to 6 hours, 50% beyond) and never invulnerable; mechanical failures on; fuel and tyre use at Real or more. Each race is checked from the results file, LMU's weekend saves and Settings.JSON (a pace check stands in when neither proves the AI Strength). A race below its floor still scores but earns no New Game+ credit; three in a season make the career a normal one. Penalties (−1), a disqualification (−3) and a DNF into the wall (−2) cost reputation as they're counted. From LMP3 up, a team lets the player go mid-season 10 below the class's bar; being let go costs one loyalty stage, and the offers come from the class the reputation fits. Test days are checked too: one below the floor earns no offer.
- **New Game+ achievements and the gold wing:** pole, win from pole, a full 24-hour win, Daytona + Sebring + Le Mans at full length, WEC and IMSA titles in one season. Only races that passed their floor count, and their trophies stand in the trophy room's New Game+ wing.
- **Press answers:** outcomes are hidden until an answer is given (Settings › Press, or peek per question). Roll the dice (on by default): an answer can land more than one way, and how it landed is kept. Older answers keep their fixed worth.
- **Change the next race's length** from the briefing before its weekend; Time Scale, Fuel Usage, Tyre Wear and stints follow. (#23)
- **A race finished in the hour before Start race weekend** is offered when the weekend starts: count it, or race again.
- **Stream overlay:** Settings › Streaming › Set up writes an OBS browser source for the next race next to `briefing.json`.
- **Shuffle** in the season builder: a random calendar from the tracks you own, one event per track, sorted by month. 24-hour races already on it stay. The Calendar tab says where to change tracks next season.
- Settings › Streaming links Milky28's free SimHub Companion overlay.
- Short races where a full tank lasts at Fuel Usage x3 (15 or 20 minutes in most classes) no longer plan a pit stop: the briefing says the stop isn't required, as the AI won't stop either. Seasons already under way pick up the new plan for the rounds still to race.
- Lusail's pit plans for LMGT3 and Hypercar use a second measured race, pooled car by car: a tank lasts about 58 minutes in both, not 54 and 57, so stops there no longer come early. Thanks to davehenrie for the results file. (#17)
- Test days in an LMP3 count their practice laps again. The team's car had no LMU name yet, so no session ever matched and the test could never be finished. Any car still unnamed now takes practice in its class, as a race already did. Thanks to MCParradox for the report.
- On Windows, an error that closes the app (at startup or later) now says so and saves the details to `%LocalAppData%\LmuCareer\crash.log`, instead of the app just vanishing. Thanks to Mvster10 for the report.
- LMP2 IMSA seasons race the endurance rounds only (Daytona, Sebring, Petit Le Mans).
- Settings › Language › Suggest a fix opens the translation form on GitHub.
- Italian: the front-runner budget badge reads "Budget da podio" (Luca Bassini).
- `briefing.json` adds `round.floor`, a New Game+ round's floor. Nothing that was there changes. See `docs/briefing-json.md`.

## 1.3.1

- **Linux build,** for LMU through Steam's Proton: a tarball with an `install.sh` that adds Factory Seat to your applications menu. It finds LMU through native, Flatpak or Snap Steam. Known so far: the interface sounds may be silent. (#19)
- The Genesis GMR-001 and ADESS AD25 are free base-game cars, and teams racing them now offer seats and test days. Thanks to SpringCarol for the report. (#27)
- Prototype-road careers with only the base game get an LMP3 season in the ADESS instead of going straight to LMP2.

## 1.3.0 "Split Strategy"

- **Two roads to Hypercar.** A new career picks the GT road (LMGT3, better GT teams, then a make's factory Hypercar) or the prototype road (LMP3, LMP2, Hypercar). A career from before 1.3 picks its road once, at the end of a season, and its offers are made again to match.
- **Loyalty.** Every season with a make (LMGT3, LMGTE, Hypercar) or, in LMP3 and LMP2, a team builds loyalty: being there counts, results count more. Unknown, On their radar, Development driver, Factory driver. Makes and teams that know you call more often, and teams that race more than one class can take you up with them. The Career tab shows where you stand with each. (#21)
- **How you leave matters.** Let go, your loyalty stays. Walk away from a new deal and it drops, more from a front-runner, less for a step up, and fades after. Break a contract, or choose a rival make or a rival driver's team, and the bridge is burned. Every offer says what signing it does before you sign.
- **Three doors to Hypercar:** a make's (or team's) factory driver from reputation 50, the prototype road at 60 with two strong prototype seasons, or reputation 70 on its own, when smaller Hypercar teams call whatever you race.
- **Test days.** Before a season, a team a class up (or from the other road) may try you out: 8 laps in their car in practice, against the fastest AI lap. Impress them and they call when the season's over; fall short and nothing's lost. A big win can bring a test day straight after it.
- **IMSA beside the WEC.** Teams have a status (struggling, stable, growing, front-runner budget) that moves with their results, and the ones with the money run IMSA too. A seat can come with both championships, each with its own standings; a make that rates you can place you with a partner team. IMSA races Daytona, Sebring, Long Beach, Laguna Seca, COTA and Petit Le Mans, and needs three of them in packs you own. Watkins Glen and Indianapolis join when LMU has them. (#15, #21)
- **Rivals.** An AI driver you keep making contact with, or keep finishing next to, becomes a rival, and the paddock press says so.
- **GTE Classic,** a career of its own: the 2023 WEC in LMGTE. Start in a privateer Am seat and earn a factory Pro drive (reputation 35, or an Am title); Pro races get tougher AI advice. It stays in GTE. (#4)
- **LMP2 can race the full WEC** instead of the ELMS and Le Mans: pick it in the season builder.
- **How careers work:** every rule in one place, on the new career's Path tab and any time from the Career tab.
- `briefing.json` adds the round's championship (`series`) and test days (`test`). Nothing that was there changes. See `docs/briefing-json.md`.
- The briefing says which LMU season to pick your car from (Race Weekend lists cars by season): the Glickenhaus is only in WEC 2023, the Ginetta only in ELMS 2025, and so on.
- A short tour of what's new the first time you open 1.3.
- The update card now says plainly, with a check mark, that your careers carry over to the new version.
- All of it is translated into Korean, German, French, Spanish and Brazilian Portuguese.
- **Two new languages:** Italian, translated by Luca Bassini (thebaz), and Hungarian, a first draft (corrections welcome).

## 1.2.0 "Green Flag"

- **An Inbox between races.** After every race that counts, mail arrives: your race engineer's debrief, your team principal on the result against your contract, and your manager on what the season is worth so far. The Inbox tab shows how many are unread, and the newest is on the Next race page. A career from before 1.2 opens with mail for its last race.
- **The engineer's debrief** is built from LMU's own lap data: where you started and finished, your best lap and each sector against the fastest AI in your class, every stint and how your pace held up, track limits, penalties, contacts and damage. It tells a slow end of stint from low fuel or energy apart from tyre wear.
- **The press and one interview question.** A big result makes the headlines, and after the big moments (a win, the championship lead changing hands, a podium or retirement at a big race) the press asks one question. Humble is always safe; confident is a bet your next race settles; blaming the team works once a season. It's all paid in reputation at the season review, and each answer shows what it does before you pick.
- **Sponsors through the season.** Season-start offers now grow with your reputation: a rookie gets one small deal from a local brand, an established driver up to three. A result above expectations brings a sponsor's offer mid-season, for the rounds left, which you sign or turn down in the Inbox.
- **Local sponsors and your nationality.** A new tier of independent, regional brands (32 of them, in 8 countries) backs drivers from their own country. Pick your driver's nationality on New Career, or set it on the Career tab.
- **What's at stake, before each race:** the championship maths ("finish P4 or better and you stay ahead, whatever they do"), the points weight, an interview bet the race settles, and a sponsor who wants a podium here.
- **Preparation and practice.** The briefing shows your record at this track and layout, and a practice session run after you start the race weekend is read for pace: your best lap against the AI's, and a target lap. The pace check now uses practice first, then your earlier races here, then your season form.
- **Full race results** for every counted round on the Calendar, class by class, including races run before 1.2. (#9)
- **Lap analysis** from those results: every lap with its time, sectors, top speed, fuel, tyres and pit stops, with your bests and anything quicker than the best AI marked. (#14)
- **Championship only,** picked on New Career: seasons and points, no reputation, sponsors, offers, guest drives or interviews, and any car you like for each season. (#5)
- **Past seasons' final standings.** Click a finished season on the Career tab for its final drivers' and teams' tables, class by class, with the champions marked.
- **Pit plans fit the car.** The planner now knows how long a tank lasts for each class at each track, measured from races, instead of one 50-minute guess. An LMP3 race at Imola no longer gets a planned stop it never needs. LMP3 is measured at Barcelona so far and estimated elsewhere; more measured numbers come in later updates.
- A race on the right circuit but the wrong layout now says so in the briefing's words, like "you raced the ELMS layout of Imola; this round uses Grand Prix".
- A race saved part-way says plainly not to start the weekend again: load the save in LMU and finish it. The briefing's Race weekend panel shows it too.
- The briefing points Fuel Usage and Tyre Wear to LMU's Event Settings › Advanced, where they take effect.
- When a new version is out, the app opens with a card saying what's in it, once, with Get it and Not now.
- An opening animation, and a short tour of what's new the first time you open 1.2 (Settings › Show the tour again).
- `briefing.json` for companion apps adds the stakes, your history at the track, practice and AI Strength advice, with the advice also as a step on LMU's AI Strength slider. Nothing that was there changes. See `docs/briefing-json.md`.
- All of it is translated into Korean, German, French, Spanish and Brazilian Portuguese.

Fixed:

- A long race saved more than once no longer turns into a "Race ended early" pop-up asking for a DNF, on every tab, while it's still in progress. It stays "saved to finish later".

## 1.1.1

- A guest drive raced in the team's car, under its number, now counts straight away. Before, the first guest race asked you to confirm "first race of the season: you raced as #…", because the guest car didn't have a number yet. Raced under another number, it now says which numbers the team runs. (#10)
- When a team from the class above calls you after a big result, you still get an offer from a team in your own class at the end of the season. Before, that call could take the only seat in your class, so a promoted driver whose team didn't keep them saw only step-up offers.

## 1.1.0

- Factory Seat speaks your language: Korean, German, French, Spanish and Brazilian Portuguese, picked from LMU's own language in Steam (or in Settings › Language). Briefings use the exact names LMU gives its settings in that language. Translations are files anyone can fix or add to; see `src/LmuCareer.App/locales`. Thanks to arch642 for the Korean translation and review.
- A new career's briefing opens with "Your first race in 3 steps": start the race weekend here, set the race up yourself in LMU's Race Weekend, then race with the app open. It goes away once your first race counts, or when you press Got it. The Race weekend panel (the Start race weekend button) is now at the top of the right column.
- Adding your own brand, and the sponsor livery switch, now say plainly that Factory Seat doesn't paint cars: you make the livery in LMU, and the brand brings its sponsor deals.
- The briefing has a tick box on each setting, so you can tick them off as you set them in LMU, with a count of how many are done. It's only a helper: nothing waits on it. Ticks are kept until the round counts.
- The briefing's Fuel Usage and Tyre Wear now say "Real" at x1, as LMU's event screen does, and point to that screen.
- A race you saved to finish later is recognised however long you sat in the menus before leaving, and when you load the save another day and back out without saving again. Before, it had to be saved within 10 minutes of leaving, or you got asked whether to rerun or take a DNF.
- A 12 or 24 hour race run at its full real length (Time Scale X1) now gets Real fuel and tyres, so it has the real race's stops instead of twice as many. Compressed races are unchanged. Rounds already on a calendar keep their settings until you change their length.
- For companion apps (like an overlay that checks your LMU settings): the next race's settings are written to `briefing.json` next to your saves. See `docs/briefing-json.md`.
- The app no longer sends its internal page address to your DNS server or to Microsoft's SmartScreen when it starts. Its only network request is still the optional update check.

## 1.0.3

- Leaving straight after the checkered flag, without a cool-down lap, could make a finished race look like a quit, because LMU writes the cars still on their last lap as unfinished. Once you've taken the flag the race now counts, and those cars keep the places they were running in.

## 1.0.2

- Saving a race part-way in LMU (to finish it another time) no longer looks like quitting. The app sees the save, tells you the race is saved to finish later, and counts it when you finish. A real quit still asks whether to rerun or take the DNF.
- The pit-plan tip for long races now says how saving actually works: save it yourself during a pit stop.

## 1.0.1

- Settings › About has a Ko-fi link for anyone who'd like to support the project. Factory Seat stays free.

## 1.0.0

The first public release of Factory Seat (called Endurance Career during development; installing 1.0 replaces an earlier install and keeps your careers).

- Multi-season driver careers from LMGT3 to Hypercar, with a season builder and default calendars that only use the DLC you own.
- Race briefings with LMU's setting names, a pit plan and a track map.
- Automatic results: the app watches LMU's results folder and counts only races that match the briefing.
- Championship standings, season reviews and reputation.
- Team offers between seasons, two-season contracts, and teams that notice a big win mid-season.
- Personal sponsors with objectives, including brands of your own.
- Guest drives at Daytona, Sebring and Petit Le Mans.
- Race Control custom team cars are recognised whatever number they carry.
- Pace check with AI Strength advice.
- Editable DLC ownership per career, multiple careers, backups, export and import.
- Optional new-version notice from GitHub Releases.
