# briefing.json: the next race, for companion apps

Factory Seat writes the open career's next race to `briefing.json`, next to its saves:

```
%AppData%\LmuCareer\briefing.json
```

It's rewritten whenever a career's briefing is shown or changes (opening the career, starting or
cancelling the race weekend, counting a race, signing a sponsor). It's written whole, then swapped
in, so a reader never sees half a file. When a career is deleted, its file goes with it.

The file stays when the player leaves the career or closes Factory Seat, with `open` set to
`false`, so a companion can tell the briefing on screen from the last one viewed. If Factory Seat
didn't close cleanly (a crash, a forced shutdown), `open` can be left `true`; checking that
`FactorySeat.exe` is running covers that.

It's a file, not a server: Factory Seat stays off the network. Read it as often as you like; watch
the folder for changes rather than reading it in a tight loop.

## Versions

`format` is always `factory-seat-briefing`. `version` goes up only when a field you might rely on
changes meaning or goes away. New fields can appear at any time, so ignore ones you don't know.

## Example (version 1)

```json
{
  "format": "factory-seat-briefing",
  "version": 1,
  "app": "1.1.0",
  "writtenAt": "2026-10-09T15:08:50-04:00",
  "open": true,
  "career": {
    "id": "d2481b30-5814-49b9-8539-544ffecf9b00",
    "name": "Road to Hypercar",
    "season": 1,
    "carClass": "GT3",
    "reputation": 0,
    "team": "",
    "targetPosition": 6
  },
  "round": {
    "number": 1,
    "of": 8,
    "state": "Armed",
    "armedAt": "2026-10-09T09:12:52-04:00",
    "guest": false,
    "event": { "id": "qatar-1812", "name": "Qatar 1812 km", "realHours": 10, "pointsWeight": 1.5 },
    "track": {
      "folder": "Qatar_2024",
      "name": "Lusail International Circuit",
      "layoutFile": "layoutQatar",
      "layoutName": "Grand Prix",
      "trackCourse": "Lusail International Circuit"
    },
    "car": {
      "class": "GT3",
      "folder": "Ford_Mustang_GT3_2024",
      "carTypes": ["Ford Mustang LMGT3"],
      "name": "Ford Mustang",
      "number": null,
      "customTeam": false,
      "team": null,
      "liveryNumbers": []
    },
    "settings": { "raceMinutes": 30, "fuelUsage": 3, "tyreWear": 3, "timeScale": 20, "startTime": "11:00" },
    "pitPlan": { "stints": 2, "stintMinutes": 15, "stops": 1 }
  },
  "sponsors": [
    { "name": "Motul", "kind": "Podiums", "objective": "a podium", "status": "InProgress", "done": 0, "needed": 1, "reward": 3 }
  ]
}
```

## Added in 1.2 (still version 1)

Nothing above changed. These fields sit alongside the others, and a reader that doesn't know them
can ignore them.

```json
"round": {
  "...": "the version 1 fields, as above",
  "stakes": {
    "position": 1,
    "points": 139.5,
    "ahead": null,
    "behind": { "name": "Matt Bell", "position": 2, "gap": 76.5, "finish": null, "settled": true },
    "openBet": null,
    "lines": [
      "You're P1 in the championship with 139.5 points.",
      "Matt Bell is 76.5 behind in P2: you stay ahead of them whatever happens this round.",
      "Double points: 50 for a class win."
    ]
  },
  "history": [],
  "practice": {
    "sessions": 1, "laps": 6, "bestLap": 245.9572, "aiBestLap": 249.2532, "aiBestDriver": "Richard Lietz",
    "gap": -3.296, "targetLap": null, "aiStrength": "TooEasy", "aiStrengthStep": 3
  },
  "pace": { "advice": "TooEasy", "step": 3, "source": "Practice", "gap": -3.296, "visits": 0 }
},
"sponsors": [
  { "name": "Motul", "...": "as above", "local": false, "signedAfterRound": 0 }
]
```

## Added in 1.3 (still version 1)

Two more fields on `round`, `null` for an ordinary race in the season's own championship:

```json
"round": {
  "...": "as above",
  "series": "imsa",
  "test": { "team": "Toyota Racing", "minLaps": 8, "passShare": 0.005 }
}
```

## Added in 1.4 (still version 1)

One more field on `round`, `null` in a normal career:

```json
"round": {
  "...": "as above",
  "floor": { "aiStrength": 94, "aiAggression": 2, "wet": true, "minDamage": 100 }
}
```

## Added in 1.5 (still version 1)

An AI Strength number to go with the advice, on `round.pace`, and the strength each earlier race
here was run at, on `round.history`:

```json
"history": [ { "...": "as above", "aiStrength": 96 } ],
"pace": { "advice": "BitEasy", "step": 1, "source": "Track", "gap": -1.2, "visits": 1,
          "aiStrength": 99, "suggested": 99, "measuredAt": 96 }
```

## Added in 1.5.1 (still version 1)

The weekend's weather, when the career has random weather on (`null` when it's off):

```json
"weather": { "mode": "Complete",
  "practice":   [ { "sky": 1, "temperature": 21 }, "... 5 slots" ],
  "qualifying": [ "... 5 slots" ],
  "race":       [ { "sky": 2, "temperature": 20 }, { "sky": 7, "temperature": 17 }, "..." ] }
```

## Added in 2.0 (still version 1)

- `round.sim` and `lastRound.sim`: the game the round is raced in, `Lmu`, `Rf2` or `RaceRoom`. A
  season can mix sims, so check it per round. Track folders, layout files and car types are that
  sim's own, so compare them with that game. A round without `sim` (before 2.0) is LMU.
- `seat`: a Factory Seat career's place on the ladder; `null` for an LMU career. `driver` is the
  driver's name, `id` the highest series of the season (e.g. `lmu-imsa-gtdpro`), `tier` one of
  `Junior`, `Mid`, `Advanced`, `Expert`, `discipline` `Prototype` or `SportsGt` (and others as more
  sims come), `factory` true in a make's factory GT seat, and `series` the names of every series the
  season is raced in, highest first.
- `lastRound`: the newest counted race, this season or the last, for a debrief; `null` before the
  first. `finish` is the class place, `status` as in `history`, `points` what the driver scored,
  `target` the team's target place (`null` for a guest drive), `countedAt` when it was counted, and
  `series` / `gtClass` as on `round`.
- `round.gtClass`: an IMSA GT3 round's class, `GTD` or `GTD Pro`; `null` otherwise. Places and the
  target count in that class only, though LMU's results file has both as one class.

## round-events.jsonl (2.0)

Next to `briefing.json`, one JSON object per line, oldest first, for a companion that wants to know
when something happened to a round without comparing briefings. Read the whole file each time it
changes; it's cut back to its newest 200 lines once it reaches 400. Skip a line that doesn't parse
(one a crash cut short).

```json
{"at":"2026-12-13T19:02:11-05:00","kind":"Armed","career":"5f0c…","season":3,"round":4}
{"at":"2026-12-13T19:31:40-05:00","kind":"Session","career":"5f0c…","season":3,"round":4,"session":"Qualifying","file":"2026_12_13_19_31_40-25Q1.xml"}
{"at":"2026-12-13T20:40:02-05:00","kind":"Counted","career":"5f0c…","season":3,"round":4,"finish":2,"status":"Finished","points":18}
```

- `Armed`: the race weekend was started; brief now.
- `Session`: Factory Seat found a results file for the round (`Practice`, `Qualifying` or `Race`),
  once per file. It's noted when Factory Seat checks the round, so it can come a while after LMU
  wrote the file.
- `Counted`: the race counted; debrief now (`briefing.json`'s `lastRound` has the rest). A test day
  says `passed` instead of a place.
- `Disarmed` and `Skipped`: the weekend was called off, or the round skipped.

## Starting the race weekend from a companion (1.5)

A companion can press **Start race weekend** for the player, so they don't have to Alt-Tab out of
LMU. Write the career's `career.id` from `briefing.json`, and nothing else, to a file named
`start-weekend.request` in the same folder:

```
%AppData%\LmuCareer\start-weekend.request
```

Write it to a temporary name and rename it into place, the way `briefing.json` is written. Factory
Seat reads it within a few seconds, deletes it, and starts the weekend only when:

- the id is the career open on screen (`open` is `true` and `career.id` matches), and
- its next round is waiting to start (`round.state` is `Upcoming`; a test day counts, as its
  weekend is started the same way), and
- the file was written in the last minute.

Otherwise it deletes the file and does nothing. A file left over from before Factory Seat started
is deleted unread, so an old request never starts a weekend later. There's no reply file: watch
`briefing.json`, where `round.state` turns `Armed` and `round.armedAt` gets the time. That's also
the signal to show the player that the weekend is recording.

Factory Seat never talks to LMU itself; setting the race up in LMU stays with the player (or with
your companion, if it does that).

## Fields

Values are LMU's own, not the words on Factory Seat's screens, so they can be compared with what
the game reports.

**open**: `true` while this career is open in Factory Seat; `false` once the player leaves it or
closes the app.

**career**: the career. `season` is its number; `team` is the team signed with (empty when
the first race decides it); `targetPosition` is the team's target in the class standings.

**round**: the race to set up next, or `null` between seasons.
- `state`: `Upcoming`, or `Armed` once the race weekend is started in Factory Seat. Only races
  that finish after `armedAt` can count.
- `guest`: a one-off guest drive in another team's car, outside the championship.
- `event`: `id` is null for a custom event. `realHours` is the real race's length; `pointsWeight`
  its points multiplier.
- `track`: `folder` is the track's folder under LMU's `Installed\Locations`; `layoutFile` the
  layout's file without `.mas`, which is what a race is matched on. `trackCourse` is the layout as
  LMU names it in results files.
- `car`: `folder` is the car's folder under LMU's `Installed\Vehicles` (e.g. `BMW_M4_LMGT3_2023`),
  the same name the selected vehicle's `.VEH` path carries; `null` if not known. `carTypes` are how
  LMU names the car in results files (a car can have more than one; empty
  until a race shows it). `number` is the number to race, or `null` when any livery will do and the
  first race decides. `customTeam` means a Race Control custom team car, where any number counts.
  `liveryNumbers` are the team's numbers on LMU's grid, to find its livery. Since 1.5.1, at a round in
  the other championship than the number's (an ELMS round for an LMGT3 numbered on the WEC grid),
  `number` is `null` and `liveryNumbers` empty: that grid doesn't have the number, so any livery counts.
- `settings`: `raceMinutes` is one of LMU's race length steps. `fuelUsage` and `tyreWear`: 1 is
  Real, 2 is x2, 3 is x3. `timeScale`: 1 is Normal, otherwise Xn. `startTime` is the race start as
  `HH:mm`, or `null` for LMU's default.
- `pitPlan`: the plan in the briefing. `stintMinutes` is about how long a tank lasts at the
  briefing's Fuel Usage.
- `stakes` (1.2): what's riding on the race; `null` for a guest drive. `position` and `points` are
  the player's in the class drivers' standings (`position` is `null` before any points).
  `ahead` and `behind` are the drivers either side (`null` when there's none), with `gap` in points,
  always positive. For `ahead`, `finish` is the place they'd have to finish or lower, with the player
  winning, for the player to pass them; for `behind`, the place the player needs or better to stay
  ahead even if they win. `finish` is `null` when no result settles it; `settled` (behind only) means
  the player stays ahead whatever happens. `openBet` is a confident interview answer this race
  settles: `event` it was given after, `needs` (`podium`, or `target` for the team's target) and
  `cost` in reputation. `lines` are the briefing's stakes, in English, most important first:
  `lines[0]` is always the championship position (or "no points on the board yet"), then the drivers
  ahead and behind, then double points, an interview bet and a sponsor's podium ask, when they apply.
  An overlay short on room can show just the first one or two.
- `history` (1.2): earlier counted races at this layout in this class, newest first: `season`,
  `round`, `event`, `finish` (class position, `null` when not classified), `status` and `bestLap` in
  seconds. Empty on a first visit. `aiStrength` (1.5) is the AI Strength LMU proved the race was run
  at (the weekend's save, else `Settings.JSON`); `null` when nothing proved it, and for races before 1.5.
- `practice` (1.2): practice run since the race weekend started, read for pace; `null` until there's
  been some. Lap times are in seconds: `bestLap` is the player's, `aiBestLap` the fastest AI in class
  (`aiBestDriver`), `gap` the difference (negative when the player was quicker). `targetLap` is the
  engineer's target for the race, only when the player was slower than the AI. `aiStrength` is the
  advice it gives: `TooEasy`, `BitEasy`, `Matched`, `BitHard` or `TooHard`, and `aiStrengthStep` the
  same advice as points to move LMU's AI Strength slider: `3`, `1`, `0`, `-1` or `-3`.
- `pace` (1.2): AI Strength advice for this race, the same values as `aiStrength`, `step` as points on
  the slider (as `aiStrengthStep`), and where it comes
  from in `source`: `Practice` (this weekend), `Track` (earlier races here, the latest counting most;
  `visits` says how many) or `Season` (recent rounds elsewhere, kept to a small change on a first
  visit). `gap` is seconds a lap against the fastest AI. `null` before any race has counted.
  Since 1.5: `aiStrength` is LMU's AI Strength as last seen (LMU writes `Settings.JSON` when it
  closes, so it's the level it had last time; else the last race's proven strength), `suggested` the
  AI Strength Factory Seat suggests racing at (70 to 105, LMU's top), and `measuredAt` the strength `gap` was
  measured at (the latest visit's, for `Track`). Each is `null` when unknown. About 0.4% of a lap per
  point, so on a 100 s lap 1 s quicker is about +2.5 points; a first visit moves at most 2.

- `series` (1.3): the championship raced beside the season's own that the round counts for (`imsa`),
  or `null` for the season's own. A season can run both; each keeps its own standings, and `stakes`
  are this round's championship's.
- `test` (1.3): a test day rather than a race: a team trying the player out in its car, in practice.
  `team` is the team, `minLaps` the practice laps it wants to see, and `passShare` how close to the
  fastest AI lap in class impresses it (0.005 = within 0.5%). The race settings and pit plan don't
  apply; `null` for a race.
- `floor` (1.4): a New Game+ round's floor, what the race must be run at to count for New Game+;
  `null` in a normal career. `aiStrength` is LMU's AI Strength exactly (`94` = 94%), `aiAggression`
  LMU's AI Aggression Mode (`2` = High), `wet` a round set for rain (it counts as wet once any car
  runs a lap on wet tyres), and `minDamage` LMU's damage percent or more (never Invulnerable).
  Mechanical failures must be on, and fuel and tyre use at Real or more. Factory Seat checks the
  results file, LMU's saves and Settings.JSON when the race is counted.

- `weather` (1.5.1): five slots per session, as LMU's weather editor splits it. `sky` is LMU's own
  number (0 Clear to 4 Overcast are dry; 5 to 10, drizzle to a storm, rain) and `temperature` is in
  °C, as LMU stores it. `mode` is `Simplified` (one kind of sky all session) or `Complete`. Only dry
  against wet is checked, from the weekend's save or the track's `.wet` file, and a miss is a note.

**sponsors**: the season's personal sponsor deals. `kind` is one of `FinishEveryRound`, `Podiums`,
`Wins`, `Poles`, `PodiumAt`, `ChampionshipTop`, `CleanSeason`, `BeatRival`; `objective` describes it
in English. `status` is `InProgress`, `Met` or `Failed`; `done` and `needed` count progress where
that makes sense (podiums so far, championship position…). `reward` is reputation. Since 1.2,
`local` marks a small local brand, and `signedAfterRound` is the round a deal was signed after when
it was signed mid-season (it counts only the rounds after that); `0` for one signed before the
season.

## What counts

A race counts when LMU's results file matches the briefing: the same layout, car, race length, fuel
usage and tyre wear. Time Scale and start time aren't in LMU's results, so they're never checked.
A near miss (the right layout and car with one or more settings off) asks the player whether to count it anyway.
