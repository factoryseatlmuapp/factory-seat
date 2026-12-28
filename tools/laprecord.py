"""Records a lap of a RaceRoom layout for its track outline, where OpenStreetMap has none.

    python tools/laprecord.py

Start it, then run a session in RaceRoom on the layout: a single race against the AI is enough,
nobody has to drive. It watches every car through the game's shared memory and keeps the first
clean lap any of them completes (line to line, never in the pit lane), then writes
tools/laps/<track id>-<layout id>.json. It keeps running, so one sitting can cover every layout:
quit the session, start the next layout, and it picks that one up. Layouts already saved
are skipped, and it lists the ones still to do. `trackmaps.py laps` then draws the outlines.

The points are where the cars drove, read while the game runs; nothing comes from its files.
Windows only, like RaceRoom. Field offsets are from r3e.h in sector3studios/r3e-api, version 3.x.
"""
import json
import mmap
import struct
import sys
import time
from pathlib import Path

LAPS = Path(__file__).with_name("laps")
SOURCES = Path(__file__).with_name("trackmaps.sources.json")
CATALOG = Path(__file__).resolve().parent.parent / "src/LmuCareer.Core/Content/catalog.r3e.json"
MEMORY = "$R3E"
SIZE = 44024
MAJOR = 3

# r3e_shared
DRIVER_DATA_SIZE = 12
PAUSED, IN_MENUS, IN_REPLAY = 20, 24, 28
TRACK_ID, LAYOUT_ID, LAYOUT_LENGTH = 728, 732, 736
NUM_CARS, DRIVERS = 2008, 2012
# r3e_driver_data
DRIVER_SIZE = 328
SLOT_ID, LAP_DISTANCE, POSITION, COMPLETED_LAPS, IN_PITLANE = 92, 140, 148, 164, 224

STEP_M = 4.0
# A lap counts if it has a point for nearly every step: a car sampled at 60 Hz never moves 4 m
# between reads below ~860 km/h, so gaps mean a jump (a reset, a tow), not speed.
COVERAGE = 0.95


def i32(buf: bytes, at: int) -> int:
    return struct.unpack_from("<i", buf, at)[0]


def f32(buf: bytes, at: int) -> float:
    return struct.unpack_from("<f", buf, at)[0]


def open_memory():
    """The game's shared memory, once RaceRoom has it running; None until then."""
    try:
        memory = mmap.mmap(-1, SIZE, tagname=MEMORY, access=mmap.ACCESS_READ)
    except OSError:
        return None
    # Opening the name before the game does gets an empty block, so check it holds a version.
    if i32(memory[:4], 0) != MAJOR:
        memory.close()
        return None
    return memory


class Car:
    def __init__(self, lap: int):
        self.lap = lap
        self.points: dict[int, tuple[float, float]] = {}
        # Seen mid-lap: this lap didn't start at the line, so it can't count.
        self.clean = False

    def next_lap(self, lap: int) -> None:
        self.lap, self.points, self.clean = lap, {}, True


def record() -> None:
    memory = None
    while memory is None:
        memory = open_memory()
        if memory is None:
            print("Waiting for RaceRoom...", end="\r")
            time.sleep(2)
    print("RaceRoom found. Start a session on the layout you want; any car's clean lap will do. Ctrl+C when finished.")

    layout = None
    done = False
    cars: dict[int, Car] = {}
    while True:
        time.sleep(1 / 60)
        buf = memory[:SIZE]
        if i32(buf, DRIVER_DATA_SIZE) != DRIVER_SIZE:
            sys.exit(f"RaceRoom's shared memory changed shape (driver data is {i32(buf, DRIVER_DATA_SIZE)} bytes, "
                     f"this tool expects {DRIVER_SIZE}). Update the offsets from the latest r3e.h.")
        if i32(buf, PAUSED) or i32(buf, IN_MENUS) or i32(buf, IN_REPLAY):
            continue
        here = (i32(buf, TRACK_ID), i32(buf, LAYOUT_ID))
        length = f32(buf, LAYOUT_LENGTH)
        if here[1] <= 0 or length <= 0:
            continue
        if here != layout:
            layout, cars = here, {}
            done = (LAPS / f"{here[0]}-{here[1]}.json").exists()
            print(f"Track {here[0]}, layout {here[1]}, {length / 1000:.2f} km: "
                  + ("already saved, start the next layout." if done else "watching for a clean lap."))
        if done:
            continue

        for n in range(min(i32(buf, NUM_CARS), 128)):
            at = DRIVERS + n * DRIVER_SIZE
            slot, lap = i32(buf, at + SLOT_ID), i32(buf, at + COMPLETED_LAPS)
            if lap < 0:
                continue
            car = cars.get(slot)
            if car is None:
                cars[slot] = Car(lap)
                continue
            if lap != car.lap:
                if car.clean and len(car.points) >= COVERAGE * length / STEP_M:
                    save(layout, length, car.points)
                    done = True
                    break
                car.next_lap(lap)
            if i32(buf, at + IN_PITLANE):
                car.clean = False
            distance = f32(buf, at + LAP_DISTANCE)
            if 0 <= distance <= length:
                x, z = f32(buf, at + POSITION), f32(buf, at + POSITION + 8)
                car.points.setdefault(int(distance // STEP_M), (round(x, 2), round(z, 2)))


def remaining() -> list[str]:
    """The layouts with no outline and no saved lap, the ones on a calendar first."""
    catalog = json.loads(CATALOG.read_text(encoding="utf-8"))
    mapped = json.loads(SOURCES.read_text(encoding="utf-8"))["layouts"]
    raced = {(e["folder"], e.get("layout")) for e in catalog["events"]}
    left = [((track["folder"], layout) not in raced, f"{track['name']}: {name}")
            for track in catalog["tracks"] for layout, name in track["layouts"].items()
            if f"{track['folder']}/{layout}" not in mapped and not (LAPS / f"{track['folder']}-{layout}.json").exists()]
    return [name + ("" if library else "  (on a calendar)") for library, name in sorted(left, key=lambda x: x[0])]


def show_remaining() -> None:
    left = remaining()
    print(f"\n{len(left)} layouts to go:" if left else "\nEvery layout is done. Ctrl+C to finish.")
    for name in left:
        print("  " + name)


def save(layout: tuple[int, int], length: float, points: dict[int, tuple[float, float]]) -> None:
    LAPS.mkdir(exist_ok=True)
    out = LAPS / f"{layout[0]}-{layout[1]}.json"
    line = [points[k] for k in sorted(points)]
    out.write_text(json.dumps({"track": layout[0], "layout": layout[1], "lengthM": round(length, 1),
                               "stepM": STEP_M, "points": line}), encoding="utf-8")
    print(f"Saved {len(line)} points to {out}.")
    show_remaining()


if __name__ == "__main__":
    show_remaining()
    try:
        record()
    except KeyboardInterrupt:
        print("\nStopped. Saved laps are in tools/laps; "
              "run trackmaps.py laps to draw them.")
