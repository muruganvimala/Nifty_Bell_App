"""Compile the same exchange-day table for .NET, offline Python and Angular. No network."""
from datetime import date, timedelta
from pathlib import Path
import json
import sys

# NSE CMTR65587, 71775, 72260, 76941, 78111 and corresponding F&O circulars.
holidays = {
    2024: "1225",  # coverage begins in December
    2025: "0226 0314 0331 0410 0414 0418 0501 0815 0827 1002 1022 1105 1225",
    2026: "0115 0126 0303 0326 0331 0403 0414 0501 0528 0626 0914 1002 1020 1110 1124 1225",
    2027: "0126 0310 0322 0326 0414 0415 0419 0517 0616",
}
# Minutes since IST midnight. Zero denotes no continuous session.
# CAS columns describe order entry through matching, excluding transition and confirmation.
def session(day):
    key = day.isoformat()
    if key == "2025-10-21":
        return "diwali25"
    if key == "2027-10-29":
        return "unverified"
    special = key in ("2025-02-01", "2026-02-01", "2026-11-08")
    if not special and (day.weekday() >= 5 or day.strftime("%m%d") in holidays[day.year].split()):
        return "closed"
    if key == "2026-11-08":
        return "muhurat"
    if special:
        return "budget"
    if key < "2026-08-03":
        return "regular"
    return "cas1" if key < "2026-12-07" else "cas2"

def compile_table():
    def hours(start, eligible, fo, auction=None):
        return dict(start=start, eligible=eligible, cash=930, index=930,
                    derivatives=fo, auction=auction)
    hours_by_type = dict(diwali25=dict(start=825,eligible=885,cash=885,index=885,derivatives=885,auction=None),
                         regular=hours(555,930,930), budget=hours(555,930,930),
                         cas1=hours(555,915,940,[920,930]),
                         muhurat=hours(860,915,940,[920,930]),
                         cas2=hours(555,930,945,[931,940]))
    days = {}
    day = date(2024,12,1)
    while day.year <= 2027:
        days[day.isoformat()] = session(day)
        day += timedelta(days=1)
    return dict(hours=hours_by_type, days=days)

if __name__ == "__main__":
    root = Path(__file__).resolve().parents[1]
    ml = Path(sys.argv[1])
    data = compile_table()
    targets = [root/"backend/NiftyPrediction.Application/nse-sessions.json",
               ml/"src/nse-sessions.json", ml/"app/frontend/src/app/nse-sessions.json"]
    for path in targets:
        if "--check" in sys.argv:
            if json.loads(path.read_text()) != data:
                raise SystemExit(f"Stale calendar: {path}")
        else:
            path.write_text(json.dumps(data, indent=2)+"\n",encoding="utf-8")
