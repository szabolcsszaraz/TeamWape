"""Local TeamWape demo save editor. Run with Python 3, outside Unity."""
import json
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path
import subprocess
import sys
import tkinter as tk
from tkinter import messagebox, ttk

BACKEND = Path(__file__).resolve().parents[1] / "backend"
LIMIT = 2_147_483_647
FIELDS = {"coins": "Érme", "xp": "Összes XP", "gems": "Drágakő", "resources": "Nyersanyag"}

# Run inside the existing API container. No new server endpoint or database password.
COMMAND = ["docker", "compose", "exec", "-T", "-w", "/app/scripts", "api", "php", "--"]
PROGRAM = r"""<?php
require_once '../src/Database.php';
require_once '../src/ResortProgression.php';
$db = Database::connect();
$db->beginTransaction();
try {
    $select = 'SELECT p.coins, p.gems, p.resources, s.resort_level, s.current_xp,
                      s.total_xp AS xp, s.current_day, s.last_completed_wave
               FROM players p JOIN player_progress s ON p.id=s.player_id WHERE p.id=1';
    $row = $db->query($select . ' FOR UPDATE')->fetch();
    if (!$row) throw new RuntimeException('Missing demo player');
    $field = $argv[1];
    if ($field !== 'status') {
        if (!in_array($field, ['coins', 'gems', 'resources', 'xp'], true))
            throw new InvalidArgumentException();
        $value = max(0, min(2147483647, (int)$row[$field] + (int)$argv[2]));
        if ($field === 'xp') {
            $progress = ResortProgression::calculateAfterReward(1, 0, 0, $value);
            $db->prepare('UPDATE player_progress SET resort_level=:resort_level,
                current_xp=:current_xp, total_xp=:total_xp WHERE player_id=1')->execute($progress);
        } else {
            $db->prepare("UPDATE players SET $field=? WHERE id=1")->execute([$value]);
        }
    }
    $result = $db->query($select)->fetch();
    $result['required'] = ResortProgression::getRequiredXPForLevel((int)$result['resort_level']);
    $db->commit();
    echo json_encode($result, JSON_THROW_ON_ERROR);
} catch (Throwable $e) {
    if ($db->inTransaction()) $db->rollBack();
    throw $e;
}
"""


def run_php(source, *args):
    try:
        proc = subprocess.run(
            [*COMMAND, *args], input=source, cwd=BACKEND, capture_output=True,
            encoding="utf-8", errors="replace", timeout=30,
            creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0),
        )
    except FileNotFoundError as exc:
        raise RuntimeError("A Docker parancs nem található. Indítsd el a Docker Desktopot.") from exc
    except subprocess.TimeoutExpired as exc:
        raise RuntimeError("Időtúllépés. Frissítsd az állapotot, mielőtt újra próbálkozol.") from exc
    if proc.returncode:
        raise RuntimeError("Ellenőrizd a Docker Desktopot és a backend konténereit.\n" +
                           (proc.stderr or proc.stdout).strip()[-350:])
    return proc.stdout.strip()


def change(field="status", delta=0):
    if field not in (*FIELDS, "status") or type(delta) is not int or abs(delta) > LIMIT:
        raise ValueError("Érvénytelen mező vagy mennyiség.")
    return json.loads(run_php(PROGRAM, field, str(delta)))


def speed_up():
    # Shorten deadlines only. The normal backend awards XP and advances levels.
    return int(run_php(r"""<?php
require_once '../src/Database.php';
$db = Database::connect();
$count = $db->exec("UPDATE player_buildings
    SET repair_ends_at = CASE WHEN repair_status='in_progress'
            THEN LEAST(repair_ends_at, UTC_TIMESTAMP(6) + INTERVAL 1 SECOND)
            ELSE repair_ends_at END,
        upgrade_ends_at = LEAST(upgrade_ends_at, UTC_TIMESTAMP(6) + INTERVAL 1 SECOND)
    WHERE player_id=1 AND (
        (repair_status='in_progress' AND repair_ends_at > UTC_TIMESTAMP(6) + INTERVAL 1 SECOND)
        OR upgrade_ends_at > UTC_TIMESTAMP(6) + INTERVAL 1 SECOND
    )");
echo $count;
"""))


def reset_save():
    # Send the working copy so --fresh also works before rebuilding the API image.
    source = (BACKEND / "scripts/reset_demo_player.php").read_text(encoding="utf-8-sig")
    if "--fresh" not in source:
        raise RuntimeError("Hiányzik az új játék mód a reset scriptből.")
    run_php(source, "--fresh")


def main():
    root = tk.Tk()
    root.title("TeamWape | Mentésszerkesztő")
    root.resizable(False, False)
    panel = ttk.Frame(root, padding=22)
    panel.grid()
    ttk.Label(panel, text="TeamWape  /  1-es demójátékos", font=("Segoe UI", 15, "bold")).grid(
        row=0, columnspan=5, sticky="w")
    ttk.Label(panel, text="Egyenlegmódosítás és újrakezdés előtt állítsd le a Play Mode-ot.").grid(
        row=1, columnspan=5, sticky="w", pady=(4, 14))
    summary = tk.StringVar(value="Kapcsolódás…")
    ttk.Label(panel, textvariable=summary, font=("Segoe UI", 10, "bold")).grid(
        row=2, columnspan=5, sticky="w", pady=(0, 12))
    values = {key: tk.StringVar(value="–") for key in FIELDS}
    amounts = {}
    status = tk.StringVar()
    buttons = []
    worker = ThreadPoolExecutor(max_workers=1)
    fast = False
    pending = None
    shortened = 0
    speed_label = tk.StringVar(value="Gyorsítás bekapcsolása")
    speed_info = tk.StringVar(value="Javítások és fejlesztések • 1 mp • játék közben is használható")

    def toggle_speed():
        nonlocal fast, shortened
        fast = not fast
        shortened = 0
        speed_label.set("Gyorsítás kikapcsolása" if fast else "Gyorsítás bekapcsolása")
        speed_info.set("Aktív • várakozás a fejlesztésekre…" if fast else
                       "Kikapcsolva • a már lerövidített időzítők rövidek maradnak.")

    def tick():
        nonlocal pending, shortened
        if pending is not None and pending.done():
            try:
                count = pending.result()
                if fast:
                    shortened += count
                    speed_info.set(f"Aktív • 1 mp-re rövidített időzítők száma: {shortened}")
            except (RuntimeError, ValueError, OSError) as exc:
                if fast:
                    toggle_speed()
                    speed_info.set("A gyorsítás leállt. Ellenőrizd a Dockert.")
                    messagebox.showerror("TeamWape", str(exc))
            finally:
                pending = None
        if fast and pending is None:
            pending = worker.submit(speed_up)
        root.after(1000, tick)

    def refresh(key="status", sign=0):
        try:
            if key == "reset":
                if not messagebox.askyesno("Újrakezdés", "Az 1-es játékos teljes mentése elvész.\n"
                        "1. nap, 1. szint, 2500 érme, 0 XP, 0 drágakő, 150 nyersanyag.\n\n"
                        "Leállítottad a Play Mode-ot, és biztosan újrakezded?", default="no"):
                    return
                reset_save()
                data = change()
            else:
                amount = 0
                if sign:
                    raw = amounts[key].get().strip()
                    if not raw.isdecimal() or not 1 <= int(raw) <= LIMIT:
                        raise ValueError("Adj meg egy pozitív egész számot 1 és 2147483647 között.")
                    amount = sign * int(raw)
                data = change(key, amount)
            for field, value in values.items():
                value.set(f"{int(data[field]):,}".replace(",", " "))
            summary.set(f"Resort Lv. {data['resort_level']}    ·    XP {data['current_xp']}/{data['required']}"
                        f"    ·    {data['current_day']}. nap    ·    {data['last_completed_wave']} hullám")
            status.set("Mentés frissítve. Indíthatod a Play Mode-ot." if key != "status" else "Docker csatlakoztatva.")
            for btn in buttons:
                btn.state(["!disabled"])
        except (RuntimeError, ValueError, OSError, KeyError) as exc:
            status.set("Nem sikerült. Ellenőrizd a kapcsolatot és frissíts.")
            for btn in buttons:
                btn.state(["disabled"])
            messagebox.showerror("TeamWape", str(exc))

    for col, label in enumerate(["Típus", "Egyenleg", "Mennyiség"]):
        ttk.Label(panel, text=label).grid(row=3, column=col, sticky="w", padx=4)
    for row, (key, title) in enumerate(FIELDS.items(), 4):
        ttk.Label(panel, text=title, width=14).grid(row=row, column=0, sticky="w", padx=4)
        ttk.Label(panel, textvariable=values[key], width=15).grid(row=row, column=1, sticky="w", padx=4)
        amounts[key] = tk.StringVar(value="500" if key == "coins" else "100")
        ttk.Entry(panel, textvariable=amounts[key], width=12).grid(row=row, column=2, padx=4)
        for col, sign, label in [(3, 1, "+ Hozzáad"), (4, -1, "− Levon")]:
            btn = ttk.Button(panel, text=label, command=lambda k=key, s=sign: refresh(k, s))
            btn.grid(row=row, column=col, padx=3, pady=4)
            buttons.append(btn)
    ttk.Separator(panel).grid(row=8, columnspan=5, sticky="ew", pady=14)
    ttk.Button(panel, text="Frissítés", command=refresh).grid(row=9, column=0, sticky="w")
    reset = ttk.Button(panel, text="Teljes újrakezdés…", command=lambda: refresh("reset"))
    reset.grid(row=9, column=2, columnspan=3, sticky="e")
    buttons.append(reset)
    ttk.Label(panel, textvariable=status).grid(row=10, columnspan=5, sticky="w", pady=(12, 0))
    ttk.Separator(panel).grid(row=11, columnspan=5, sticky="ew", pady=12)
    ttk.Button(panel, textvariable=speed_label, command=toggle_speed).grid(
        row=12, columnspan=5, sticky="ew")
    ttk.Label(panel, textvariable=speed_info).grid(row=13, columnspan=5, sticky="w", pady=(6, 0))
    root.after(100, refresh)
    root.after(250, tick)
    root.mainloop()
    worker.shutdown(wait=False, cancel_futures=True)


if __name__ == "__main__":
    if sys.argv[1:] == ["--status"]:
        print(change())
    else:
        main()
