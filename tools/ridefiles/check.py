"""Checks activity files (.fit) with readers other people wrote, never our own code.

    pip install garmin-fit-sdk fitdecode
    python3 -I tools/ridefiles/check.py FILE...

One line a file, then its faults; exit 1 when there is any. A second opinion in other languages: second.sh beside this.
"""
import datetime as dt
import sys

import fitdecode
from garmin_fit_sdk import Decoder, Profile, Stream

SPORTS = {("cycling", "virtual_activity"), ("running", "virtual_activity"), ("walking", "indoor_walking")}
PAUSE = 3    # seconds without a record that need a stopped timer
CLIMB = 0.5  # metres a climb must have to count


def garmin(path, faults):
    """All messages in file order as (name, fields), by Garmin's own decoder."""
    out = []
    if not Decoder(Stream.from_file(path)).check_integrity():
        faults.append("garmin: the file is not whole (header, length or check sum)")
    names = lambda n: Profile["messages"].get(n, {}).get("name", str(n))
    _, errors = Decoder(Stream.from_file(path)).read(mesg_listener=lambda n, m: out.append((names(n), dict(m))))
    faults += [f"garmin: {e!r}" for e in errors]
    return out


def second(path, faults):
    """The same by fitdecode."""
    out = []
    try:
        with fitdecode.FitReader(path, check_crc=fitdecode.CrcCheck.RAISE, error_handling=fitdecode.ErrorHandling.RAISE) as r:
            for m in r:
                if isinstance(m, fitdecode.FitDataMessage):
                    out.append((m.name.removeprefix("unknown_"), {f.name: f.value for f in m.fields if f.value is not None}))
    except Exception as e:
        faults.append(f"fitdecode: {type(e).__name__}: {e}")
    return out


def same(a, b):
    if isinstance(a, (int, float)) and isinstance(b, (int, float)):
        return abs(a - b) < 1e-6
    return a == b


def climbed(heights):
    """From each valley to the next top, where a turn counts only after more than CLIMB the other way."""
    total, low, top, rising = 0.0, heights[0], heights[0], False
    for h in heights:
        if rising:
            top = max(top, h)
            if h < top - CLIMB:
                total, low, rising = total + top - low, h, False
        else:
            low = min(low, h)
            if h > low + CLIMB:
                top, rising = h, True
    return total + (top - low if rising else 0)


def check(path):
    faults = []
    say = faults.append
    a, b = garmin(path, faults), second(path, faults)

    # both readers saw the same
    if [n for n, _ in a] != [n for n, _ in b]:
        say(f"the readers disagree on the messages: {len(a)} and {len(b)}")
    ra, rb = ([m for n, m in x if n == "record"] for x in (a, b))
    wrong = [(i, k, x.get(k), y.get(k)) for i, (x, y) in enumerate(zip(ra, rb)) for k in sorted(x.keys() | y.keys(), key=str)
             if not same(x.get(k), y.get(k))]
    if wrong:
        say("the readers disagree on %d values, first: record %d %s is %s and %s" % (len(wrong), *wrong[0]))

    of = lambda name: [m for n, m in a if n == name]
    one = {}
    for name in ("file_id", "activity", "session"):
        got = of(name)
        one[name] = got[0] if got else {}
        if len(got) != 1:
            say(f"{len(got)} {name} messages, not one")
    ident, activity, session, laps, records = one["file_id"], one["activity"], one["session"], of("lap"), of("record")

    if not a or a[0][0] != "file_id":
        say("file_id is not the first message")
    if ident.get("type") != "activity":
        say(f"file type is {ident.get('type')}, not activity")
    if ident.get("manufacturer") in (None, 0):
        say("no manufacturer")
    if not ident.get("time_created"):
        say("no time_created")
    maker = [d for d in of("device_info") if d.get("device_index") in (0, "creator")]
    if not maker:
        say("no device_info of the creator")
    elif maker[0].get("product_name") != "RS Rider":
        say(f"device_info product_name is {maker[0].get('product_name')!r}, not 'RS Rider'")

    places = sorted({f"{n}.{k}" for x in (a, b) for n, m in x for k, v in m.items() if v is not None
                     and (str(k).endswith(("_lat", "_long")) or "latitude" in str(k) or "longitude" in str(k))})
    if places:
        say("has places on the globe: " + ", ".join(places))

    sport = (session.get("sport"), session.get("sub_sport"))
    if sport not in SPORTS:
        say(f"sport is {sport[0]}, {sport[1]}")
    if sport[0] in ("running", "walking"):
        power = sorted({f"{n}.{k}" for n, m in a for k, v in m.items() if "power" in str(k) and v is not None})
        if power:
            say(f"{sport[0]} with power: " + ", ".join(power))
    for i, l in enumerate(laps):
        if l.get("sport", sport[0]) != sport[0] or l.get("sub_sport", sport[1]) != sport[1]:
            say(f"lap {i + 1} is another sport than the session")

    if activity.get("num_sessions") != 1:
        say(f"activity.num_sessions is {activity.get('num_sessions')}")
    if session.get("num_laps") != len(laps):
        say(f"session.num_laps is {session.get('num_laps')}, there are {len(laps)}")
    local, utc = activity.get("local_timestamp"), activity.get("timestamp")
    if local is None:
        say("activity has no local_timestamp")
    elif utc:
        if isinstance(local, int):
            local = dt.datetime(1989, 12, 31) + dt.timedelta(seconds=local)
        hours = (local.replace(tzinfo=None) - utc.replace(tzinfo=None)).total_seconds() / 3600
        if abs(hours) > 14:
            say(f"local time is {hours:.1f} h from UTC")

    if not records or any("timestamp" not in r for r in records):
        say("no records" if not records else "a record without a time")
        return faults, "unreadable"
    zero = records[0]["timestamp"]
    sec = lambda t: (t - zero).total_seconds()
    times = [sec(r["timestamp"]) for r in records]
    back = sum(q <= p for p, q in zip(times, times[1:]))
    if back:
        say(f"time does not go on at {back} records")

    # the timer
    events = [(i, sec(m["timestamp"]), str(m.get("event_type"))) for i, (n, m) in enumerate(a) if n == "event" and m.get("event") == "timer" and "timestamp" in m]
    where = [i for i, (n, _) in enumerate(a) if n == "record"]
    starts = [e for e in events if e[2] == "start"]
    stops = [e for e in events if e[2].startswith("stop")]
    if not starts or starts[0][0] > where[0] or starts[0][1] > 0:
        say("no timer start before the first record")
    if not stops or stops[-1][0] < where[-1] or stops[-1][1] < times[-1] or events[-1] is not stops[-1]:
        say("no timer stop after the last record")
    if any(q[2] == "start" if p[2] == "start" else q[2] != "start" for p, q in zip(events, events[1:])):
        say("timer starts and stops do not take turns")
    if any(q[1] < p[1] for p, q in zip(events, events[1:])):
        say("timer events go back in time")
    gaps = [(p, q) for p, q in zip(times, times[1:]) if q - p > PAUSE]
    pauses = [(p[1], q[1]) for p, q in zip(events, events[1:]) if p[2] != "start" and q[2] == "start"]
    bare = [g for g in gaps if not any(g[0] <= p and q <= g[1] for p, q in pauses)]
    if bare:
        say(f"{len(bare)} of {len(gaps)} gaps without a timer stop and start, first after {bare[0][0]:.0f} s")
    if any(p < t < q for p, q in pauses for t in times):
        say("records while the timer is stopped")

    # the sums
    def near(what, said, is_, slack):
        if said is None:
            say(f"{what} is missing, the records say {is_:.2f}")
        elif abs(said - is_) > slack:
            say(f"{what} is {said:g}, the records say {is_:.2f}")

    speed = [r.get("enhanced_speed", r.get("speed")) for r in records]
    dist = [r.get("distance") for r in records]
    if None in dist or None in speed:
        say("records without distance or speed")
        return faults, "incomplete"
    falls = sum(q < p for p, q in zip(dist, dist[1:]))
    if falls:
        say(f"distance falls at {falls} records")
    steps = [(speed[i], dist[i] - dist[i - 1]) for i in range(1, len(dist)) if times[i] - times[i - 1] == 1]
    if steps:
        v, d = (sum(x) / len(steps) for x in zip(*steps))
        if abs(v - d) > 0.03 + 0.02 * d:
            say(f"mean speed is {v:.3f} m/s, the distance grows by {d:.3f} a second")

    def sums(what, m, i, j):
        """What a lap or the session says against records i to j."""
        rs = records[i:j]
        if not rs:
            say(f"{what} has no records")
            return
        near(f"{what} distance", m.get("total_distance"), dist[j - 1] - (dist[i - 1] if i else max(0, dist[0] - speed[0])), 2 + 0.0005 * dist[-1])
        for field, zeros in (("power", True), ("heart_rate", False), ("cadence", False)):
            v = [r[field] for r in rs if r.get(field) is not None and (zeros or r[field] > 0)]
            if v and max(v) > 0:
                near(f"{what} average {field}", m.get("avg_" + field, m.get("avg_running_" + field)), sum(v) / len(v), 1.01)
                near(f"{what} max {field}", m.get("max_" + field, m.get("max_running_" + field)), max(v), 1 if field == "cadence" else 0)
        h = [r.get("enhanced_altitude", r.get("altitude")) for r in rs]
        if None not in h:
            up = climbed(h)
            near(f"{what} ascent", m.get("total_ascent"), up, 3 + 0.05 * up)
        el, ti = m.get("total_elapsed_time"), m.get("total_timer_time")
        if el is None or ti is None or "start_time" not in m or "timestamp" not in m:
            say(f"{what} lacks a time")
            return
        if ti > el:
            say(f"{what} timer {ti:g} s is more than elapsed {el:g} s")
        near(f"{what} elapsed time (by its own start and end)", el, (m["timestamp"] - m["start_time"]).total_seconds(), 1.01)
        # the timer may leave out short stands that are no pause, but never more
        begin, end = sec(m["start_time"]), sec(m["start_time"]) + el
        run = el - sum(max(0, min(q, end) - max(p, begin)) for p, q in pauses)
        slack = 2 + sum(begin <= p < end for p, _ in pauses)
        if not len(rs) - slack <= ti <= run + slack:
            say(f"{what} timer is {ti:g} s, with {len(rs)} records in {run:g} s that it ran")
        top = m.get("enhanced_max_speed", m.get("max_speed"))
        if top is not None:
            near(f"{what} max speed", top, max(speed[i:j]), 0.02)
        mean = m.get("enhanced_avg_speed", m.get("avg_speed"))
        if mean is not None and ti:
            near(f"{what} average speed (by distance and timer)", mean, m.get("total_distance", 0) / ti, 0.02)

    if session:
        sums("session", session, 0, len(records))
        if "start_time" in session and "timestamp" in session and (sec(session["start_time"]) > 0 or sec(session["timestamp"]) < times[-1]):
            say("records outside the session")
        near("activity timer", activity.get("total_timer_time"), session.get("total_timer_time", 0), 0.01)
    if not laps:
        say("no laps")
    elif all("start_time" in l for l in laps):
        begin = [sec(l["start_time"]) for l in laps]
        first = [sum(t < x for t in times) for x in begin[1:]]
        for n, (l, i, j) in enumerate(zip(laps, [0, *first], [*first, len(records)])):
            sums(f"lap {n + 1}", l, i, j)
            if n + 1 < len(laps) and abs(begin[n] + l.get("total_elapsed_time", 0) - begin[n + 1]) > 1:
                say(f"lap {n + 1} ends at {begin[n] + l.get('total_elapsed_time', 0):g} s, the next starts at {begin[n + 1]:g} s")
        if session.get("start_time") != laps[0]["start_time"]:
            say("the first lap does not start with the session")
        for f, slack in (("total_elapsed_time", 1), ("total_timer_time", 1), ("total_distance", 0.02 * len(laps))):
            total = sum(l.get(f, 0) for l in laps)
            if abs(total - session.get(f, 0)) > slack:
                say(f"laps add up to {f} {total:g}, the session has {session.get(f)}")
    else:
        say("a lap without a start")
    return faults, f"{sport[0]}, {len(records)} records, {len(laps)} laps, {len(gaps)} pauses, {dist[-1] / 1000:.2f} km"


def main(paths):
    if not paths:
        print(__doc__)
        return 2
    bad = False
    for p in paths:
        try:
            faults, what = check(p)
        except Exception as e:  # a file the decoder itself falls over is a fault, not the end of the run
            faults, what = [f"{type(e).__name__}: {e}"], "unreadable"
        print(f"{p}: {what}: " + (f"{len(faults)} FAULTS" if faults else "sound"))
        for f in faults:
            print("   " + f)
        bad |= bool(faults)
    return int(bad)


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
