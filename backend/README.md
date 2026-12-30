# TeamWape backend

## Run the local demo

Install Docker with Compose, OpenSSL, and the Unity Editor version listed in [ProjectVersion.txt](../ProjectSettings/ProjectVersion.txt). Run these commands from the repository root.

```sh
sh backend/scripts/setup-demo-env.sh
cd backend
docker compose up --build --wait
sh scripts/editor-session.sh 1
curl -fsS http://127.0.0.1:8080/api/health/db
```

The setup script creates `.env` with local database credentials. It reuses any existing file. Compose binds the API to loopback and keeps MariaDB data in its named volume. The API container runs the migrations and creates demo player 1 if it is missing. Starting it again preserves that player's progress.

Open `Assets/Scenes/SampleScene.unity` and enter Play Mode. When upgrading an existing checkout, rebuild the API and run the session script once. Old `DEMO_API_TOKEN` values are ignored.

### Local player sessions

The local operator provisions players through the backend CLI. There is no public registration or password login. Each player has one active seven-day session. Issuing a replacement invalidates the previous token. Normal container restarts preserve the session. Exit Play Mode before switching players or renewing a session.

From `backend/`, run `sh scripts/editor-session.sh 1` to renew player 1. The script writes the token to the ignored `.env.editor-token` outside Assets. Keep this file private. The server stores only the token hash. To test another player, use the following commands.

```sh
id=$(docker compose exec -T api php scripts/player_session.php create)
sh scripts/editor-session.sh "$id"
```

To revoke that session, run `docker compose exec -T api php scripts/player_session.php revoke "$id"`. To return to the original save, run `sh scripts/editor-session.sh 1`.

For a local desktop build, launch the executable with `TEAMWAPE_PLAYER_TOKEN="$(cat .env.editor-token)" /path/to/executable` from `backend/`. This runtime variable also takes precedence in the Editor. Both clients restrict requests to localhost, 127.0.0.1 or [::1] on port 8080 and disable redirects. Never package a token with a build. Remote deployment requires separate account provisioning and HTTPS.

Use `docker compose down` from `backend/` to stop the stack. For a fresh rehearsal using the existing database, run `docker compose exec api php scripts/reset_demo_player.php` outside Play Mode. The command replaces demo player 1's progression, inventory, currencies, active production, and building state with demo defaults.

### Use a local PHP installation

If the Docker PHP image is unavailable, the same API can run on a local PHP 8.4 CLI with `pdo_mysql` and a reachable local MariaDB instance. From `backend/`, run the following with the actual MariaDB host and port. Use the same database credentials as the database instance.

```sh
set -a
. ./.env
set +a
export DB_HOST=127.0.0.1
export DB_PORT=3306
php database/migrate.php
php scripts/init_demo_player.php
(umask 077 && php scripts/player_session.php issue 1 > .env.editor-token)
php -S 127.0.0.1:8080 -t public public/index.php
```

## Architecture and data

Unity's `ApiClient` sends JSON to [public/index.php](public/index.php). The entry point validates the method, the player session, and input. PHP services in [src/](src/) apply the rules and persist state through PDO. Unity uses `GET /api/player` to reconcile balances, progression, buildings, and production. Timer calculations use database UTC timestamps.

| MariaDB table | Stored state |
| --- | --- |
| `players` | Coins, Gems, and Resources |
| `player_progress` | Resort level, XP, rating, current day, and wave checkpoints |
| `player_wave_results` | Completed wave and day, plus the rewards recorded for each wave |
| `building_definitions`, `building_levels` | Enabled buildings, repair gates, and level costs, times, rewards, and requirements |
| `player_buildings` | Building level, repair status, and active repair or upgrade deadline |
| `player_inventory` | Quantity per ingredient and player |
| `garden_productions` | Garden and Animal Production levels, current batch, yield, and deadline |
| `building_action_receipts` | Successful mutation responses by player and request ID, including production and conversion |
| `player_sessions` | One token hash and UTC expiry per player |
| `schema_migrations` | Applied migration filenames and checksums |

## Offline progress

| Protected during absence | Allowed changes |
| --- | --- |
| Resort rating, guest satisfaction, Gems, Resources, day and wave | None from elapsed time. Only gameplay can update these values. |
| Coins and ingredient stock | Positive credits within the configured limits and remaining storage space |
| Level and total XP | Completed repairs and upgrades may grant XP. Current XP can roll over on level-up. |
| Buildings, production, workers and areas | Paid construction can finish and batches can rotate. Staffing, worker levels and ownership remain unchanged. Timed boosts still expire at their server deadline. |

Guest simulation stays paused until the authenticated state has loaded and the player
dismisses the return summary. This keeps reconnection and reading time out of guest waits.
A foreground return retains live tickets. A fresh launch derives service availability from
repairs and staffing without inventing a queue. Boost deadlines and paid work use server time.
 Restarting shows the last completed
wave's satisfaction, or the last locally observed score if a wave was interrupted on this
device. Starting a new wave clears the score. Guest queues are not replayed.
A pending action sent before disconnecting may still complete and charge its original price.

On game launch and return to the foreground, Unity requests a player snapshot through `POST /api/player/resume`. A local exit timestamp is stored per session. The database limits the reported absence to the time since the last snapshot or heartbeat. Unity sends an activity heartbeat every 30 seconds while active. If the game crashes or the session changes, the last server timestamp is the fallback. The first snapshot establishes the baseline.

Absences of at least 10 seconds enable automatic collection from the garden and animal building. One batch already ready at departure can be collected once. Production follows unlocked recipes and level speeds, carrying partial time into the next batch. Repairs and upgrades finish on their normal deadlines. Waves, days and wave rewards do not advance automatically.

[Offline settings](config/offline.php) control the following defaults per absence. Rebuild the API after changing them.

| Setting | Default |
| --- | --- |
| Eligible time | At least 10 seconds, up to 8 hours |
| Passive coins | 1 per full minute of eligible time, up to 240 |
| Fruit / Vegetable / Meat | 90 / 60 / 60 |
| Herbs / Eggs | 40 / 40 |

The limits apply to new rewards. Existing holdings are preserved. The server also limits each balance to the Unity integer range. The summary distinguishes actual time away (`seconds`) from the production window (`credited_seconds`). It shows only the coins and ingredients added to the save and flags any reduction via `limited`.

The server locks the player, applies coin and inventory credits, advances timers and records activity in the same transaction. The summary shows actual credited quantities. Repeating the request immediately returns current state without paying twice. If a response is lost after commit, the updated balance persists but the summary may be missed.

To check the feature in SampleScene, enter Play Mode, wait for the player to load, exit and restart after 30 seconds. Check the welcome panel, dismiss it with Continue and compare the inventory. Ordinary player refreshes should leave automatic collection disabled.

## API

Requests use the base URL `http://127.0.0.1:8080`. Health checks are public. Game requests require `Authorization: Bearer <player-session-token>`. Send POST bodies as `application/json`. The session determines the player. Query parameters and extra JSON fields are rejected.

| Method and path | Request fields | Success response |
| --- | --- | --- |
| `GET /api/health` | â€” | `status`, `service` |
| `GET /api/health/db` | â€” | `status`, `database` |
| `GET /api/player` | â€” | `status`, `player` with balances, XP, rating, day, last completed wave, inventory, buildings, production, conversion rates, workers, unlocked areas, and service boosts |
| `POST /api/workers/upgrade` | `worker_key`, `request_id` | Raises performance by one level up to 5 for 100 Coins |
| `POST /api/workers/transfer` | `worker_key`, destination `building_key`, `request_id` | Moves one worker to an available service building |
| `POST /api/areas/unlock` | `area_key` (`second_island`), `request_id` | Costs 1500 Coins after wave 3 at resort level 2 or higher |
| `POST /api/services/boost` | `building_key`, `request_id` | Once per building per day. Hotel costs 1 Gem for 10 seconds, other staffed services cost 3 Gems for 30 seconds |
| `POST /api/player/next-day` | Current `day_number`, `request_id` | Advance one day when no wave already advanced it |
| `POST /api/player/activity` | Empty JSON object | `status` |
| `POST /api/player/resume` | `away_seconds` as a nonnegative 32-bit integer | Player snapshot with optional `offline` summary |
| `POST /api/waves/complete` | `wave_number`, `day_number`, `total_requests`, `successful_requests`, `performance` and optional `guest_satisfaction` from 0 to 100 | `status`, wave number, awarded Coins and XP, current Coins and XP, level, and rating |
| `POST /api/buildings/repair` | `building_key`, `request_id` | `status`, `building_key`, `coins_remaining`, `duration_seconds` |
| `POST /api/buildings/upgrade` | `building_key`, `request_id` | Repair-start fields plus `current_level` and `target_level` |
| `POST /api/buildings/skip-repair` | `building_key`, `request_id` | `status`, `building_key`, Gems spent and remaining, awarded XP, and current progression |
| `POST /api/buildings/skip-upgrade` | `building_key`, `request_id` | Skip-repair fields plus `current_level` |
| `POST /api/production/collect` | `building_key`, `request_id` | `status`. Fetch player state to get inventory and the next batch |
| `POST /api/production/upgrade` | `building_key`, `request_id` | `status`. Fetch player state to get Coins, the production level, and its timer |
| `POST /api/inventory/convert` | `ingredient_type` from 0 to 4, `request_id` | `status`. Fetch player state to get inventory and Resources |

Unity refreshes the player snapshot after each successful resort action. Keep serialized worker, assignment and area keys stable across scene edits. Existing saves receive one worker each at the hotel, beach bar and restaurant. Boost timers use server time. Restart resumes from the last completed wave. Guests and queues in an unfinished wave are temporary.

For a new action, generate a unique 32-character lowercase hexadecimal `request_id`. On retry, send the same ID with the same action and target. Production, conversion, worker, area and boost actions require the ID. Current Unity clients also send it for building actions. Wave retries use the original wave and day numbers. The server replays committed results without charging or rewarding a player again.

Errors return `{"status":"error","message":"..."}`.

| HTTP status | Meaning |
| --- | --- |
| 400 | Invalid JSON, fields, or action target |
| 401 | Player session missing, expired or rejected |
| 404 | Unknown route or missing player or building state |
| 405 | Method is unavailable for that route |
| 409 | Action conflicts with current state, a requirement, or the request ID |
| 413 / 415 | Request exceeds the body limit or has the wrong content type |
| 500 / 503 | API or database error |

## Building catalog

[Migration 018](database/migrations/018_complete_building_catalog.sql) adds the restaurant, beach bar, dock, garden and animal building to the existing hotel, pool and bungalow. It fills missing player rows and carries over existing production levels. New players start with the pool and bungalow in ruins, gated by waves 3 and 6 respectively. Migration 019 starts the hotel, beach bar and restaurant in ruins on new or reset saves. These repairs cost zero coins and take five seconds from migration 020 onward. Existing repairs and upgrades are preserved. The dock, garden and animal building start repaired.

The hotel has five levels. The other seven buildings have three each. The garden and animal building use the same catalog costs through both upgrade endpoints. Their upgrades take effect immediately, preserve the current batch's progress and grant no XP. The remaining upgrades use server timers. See [catalog tests](tests/catalog.php) for progression and save migration checks.

## Add a building or migration

1. Choose a stable lowercase key such as `hotel_01`. Use the same key on the Unity building component.
2. Add a new numbered SQL file under [database/migrations](database/migrations/). Insert the definition and any level rules, including repair and upgrade costs, timers, XP, and requirements. Add rows for existing players when the new building needs initial state. Leave their existing rows intact.
3. For a producer, add its stable key and recipe sequence in [GardenProgression.php](src/GardenProgression.php) and match the recipe configuration and key in Unity. The server owns duration, cost, and yield.
4. Keep previously applied migration files unchanged. Apply new files by restarting the API with `docker compose up --build --wait`, or run `php database/migrate.php` with the local database environment.
5. Exercise the new behavior with the integration runner and in `SampleScene` before merging.

## Troubleshooting

| Symptom | Check |
| --- | --- |
| Unity reports a missing session or HTTP 401 | From `backend/`, run `sh scripts/editor-session.sh 1` for the demo player and restart Play Mode. Remove stale `TEAMWAPE_PLAYER_TOKEN` overrides before launching Unity. |
| Unity cannot connect | Run the database health check above. Use `docker compose ps` and `docker compose logs api db` from `backend/` to check startup. Only one local API can listen on port 8080. |
| Player data is unavailable | Check that the migrations ran and `scripts/init_demo_player.php` completed. Use `docker compose exec api php scripts/init_demo_player.php` to initialize a migrated database. |
| A migration reports a checksum mismatch | Restore the applied SQL file from Git and put changes in a new numbered migration. |

Run the backend integration suite with `sh backend/tests/run.sh` from the repository root. It uses a disposable MariaDB container, PHP CLI, and temporary credentials. It restarts the PHP server and opens a new player session to verify restoration and retry safety. Set `TEAMWAPE_TEST_DB_IMAGE=mariadb:11.4` if that is the supported image already available locally.

## Automatic saving

| Event | Saved checkpoint |
| --- | --- |
| Building repair, upgrade or timer skip | Payment, building state, completion time and any XP granted |
| Worker upgrade or transfer, island purchase, service boost | Staffing, ownership, daily usage, boost expiry and payment |
| Production collection, production upgrade or ingredient conversion | Inventory, resources, production timer and payment |
| Completed wave | Wave result, coins, XP, level, rating and next day in one transaction |
| Start Next Day without a wave | Next day only, without wave rewards |
| Pause, focus loss or quit | Flush outstanding requests and exit time locally. Confirmed changes already live in MariaDB. |

The client records an action before sending it. A completed wave can wait behind that action.
On restart Unity uses the authenticated save ID to recover those requests in order, then reads
the current server state. Retries reuse the original request ID or wave number. A demo reset
creates a new save ID, so a fresh game does not inherit pending requests from the previous save.
Unfinished guest queues are not checkpoints. Do not clear local application data while offline
if requests still need to sync.

Run `sh backend/tests/run.sh` for the server restart, day progression and duplicate reward tests.
To test local recovery, set `UNITY_EDITOR` to the Unity executable and run
`sh tests/autosave/run.sh` from the repository root. Two batch-mode Unity processes share
a temporary project. The first records an upgrade followed by a wave. The second verifies
order, identity isolation, original payloads and acknowledgement cleanup.
