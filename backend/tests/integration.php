<?php

declare(strict_types=1);

require_once __DIR__ . '/../src/Database.php';
require_once __DIR__ . '/../src/ApiAuthentication.php';
require_once __DIR__ . '/../src/PlayerInitialization.php';
require_once __DIR__ . '/../src/WaveProgression.php';

function expect(mixed $actual, mixed $expected, string $label): void
{
    if ($actual !== $expected) {
        throw new RuntimeException(
            $label . ': expected ' . var_export($expected, true)
            . ', got ' . var_export($actual, true)
        );
    }
}

function request(
    string $path,
    int $expectedStatus,
    ?array $payload = null,
    bool $authenticated = true
): array {
    global $baseUrl, $token;

    $headers = ['Accept: application/json'];
    if ($authenticated) {
        $headers[] = 'Authorization: Bearer ' . $token;
    }
    if ($payload !== null) {
        $headers[] = 'Content-Type: application/json';
    }

    $body = file_get_contents($baseUrl . $path, false, stream_context_create([
        'http' => [
            'method' => $payload === null ? 'GET' : 'POST',
            'header' => $headers,
            'content' => $payload === null ? '' : json_encode($payload, JSON_THROW_ON_ERROR),
            'ignore_errors' => true,
            'timeout' => 5,
        ],
    ]));
    expect($body === false, false, $path . ' response received');
    expect((int) explode(' ', $http_response_header[0] ?? '')[1], $expectedStatus, $path . ' status');

    return json_decode($body, true, 512, JSON_THROW_ON_ERROR);
}

function player(): array
{
    return request('/api/player', 200)['player'];
}

function building(array $player, string $key): array
{
    foreach ($player['buildings'] as $building) {
        if ($building['building_key'] === $key) {
            return $building;
        }
    }

    throw new RuntimeException('Missing player building: ' . $key);
}

function production(array $player, string $key): array
{
    $byKey = array_column($player['productions'], null, 'building_key');
    return $byKey[$key] ?? throw new RuntimeException('Missing production building: ' . $key);
}

function stock(array $player, int $ingredient): int
{
    return (int) (array_column($player['inventory'], 'amount', 'ingredient_type')[$ingredient] ?? 0);
}

$baseUrl = $argv[1];
for ($attempt = 0; $attempt < 50; $attempt++) {
    if (@file_get_contents($baseUrl . '/api/health') !== false) {
        break;
    }
    usleep(100000);
}

expect(request('/api/health', 200, authenticated: false)['status'], 'ok', 'API health');
expect(request('/api/health/db', 200, authenticated: false)['database'], 'connected', 'DB health');
request('/api/player', 401, authenticated: false);
$token = bin2hex(random_bytes(32));
request('/api/player', 401);

$db = Database::connect();
$restarted = ($argv[2] ?? '') === 'restart';
if ($restarted) {
    $token = ApiAuthentication::issue($db, 1);
    require __DIR__ . '/resort.php';
    exit;
}
passthru(escapeshellarg(PHP_BINARY) . ' scripts/init_demo_player.php', $initStatus);
expect($initStatus, 0, 'Fresh demo initialization succeeds');
expect(PlayerInitialization::create($db), 2, 'Explicit demo ID preserves automatic IDs');
// The following upgrade tests start after the free starter repairs.
$db->exec("UPDATE player_buildings SET repair_status='completed'
           WHERE player_id IN (1,2) AND building_key IN ('hotel_01','restaurant_01','beach_bar_01')");
$first = ApiAuthentication::issue($db, 1);
$token = ApiAuthentication::issue($db, 2);
expect((int) player()['id'], 2, 'Second player receives own snapshot');
request('/api/player?player_id=1', 400);
$db->exec('UPDATE player_progress SET resort_level = 3 WHERE player_id = 2');
$action = ['building_key'=>'hotel_01', 'request_id'=>str_repeat('a', 32)];
request('/api/buildings/upgrade', 400, $action + ['player_id'=>1]);
request('/api/buildings/upgrade', 400, $action + ['coins'=>9999]);
request('/api/buildings/upgrade', 200, $action);
expect((int) player()['coins'], 1500, 'Only second player charged');
$rotated = ApiAuthentication::issue($db, 2);
request('/api/player', 401);
$token = $rotated;
expect((int) player()['id'], 2, 'Rotation preserves player');
$db->exec('UPDATE player_sessions SET expires_at = UTC_TIMESTAMP() WHERE player_id = 2');
request('/api/player', 401);
request('/api/buildings/upgrade', 401, $action);
$token = ApiAuthentication::issue($db, 2);
ApiAuthentication::revoke($db, 2);
request('/api/player', 401);
$token = $first;
$initial = player();
expect((int) $initial['id'], 1, 'Demo player ID');
expect((int) $initial['coins'], 2500, 'Initial coins');
expect(count($initial['inventory']), 5, 'Initial ingredient slots');
expect(building($initial, 'hotel_01')['current_level'], 1, 'Initial hotel level');
expect(building($initial, 'hotel_01')['next_upgrade_rules']['cost'], 1000, 'Catalog upgrade cost returned');
expect(building($initial, 'pool_01')['repair_rules']['required_completed_waves'], 3, 'Catalog repair requirement returned');

$pool = ['building_key' => 'pool_01'];
request('/api/buildings/repair', 400, ['building_key' => 'unknown']);
request('/api/buildings/repair', 409, $pool);
expect((int) player()['coins'], 2500, 'Wave-locked repair preserves coins');

// Exercise repair completion with an unlocked test fixture.
$db->exec("UPDATE building_definitions SET repair_required_completed_waves = 0 WHERE building_key = 'pool_01'");
expect((int) request('/api/buildings/repair', 200, $pool)['coins_remaining'], 2400, 'Repair deducts coins');
request('/api/buildings/repair', 409, $pool);
expect((int) player()['coins'], 2400, 'Duplicate repair preserves coins');
$db->exec("UPDATE player_buildings SET repair_ends_at = UTC_TIMESTAMP(6) WHERE player_id = 1 AND building_key = 'pool_01'");

$completed = player();
expect(building($completed, 'pool_01')['repair_status'], 'completed', 'Expired repair completes');
expect((int) $completed['total_xp'], 100, 'Repair grants XP');
expect((int) player()['total_xp'], 100, 'Repeated reads do not grant more XP');

$hotel = ['building_key' => 'hotel_01'];
request('/api/buildings/upgrade', 409, $hotel);
expect((int) player()['coins'], 2400, 'Level requirement preserves Coins');
$db->exec('UPDATE player_progress SET resort_level = 3 WHERE player_id = 1');
$upgradeRequest = $hotel + ['request_id' => str_repeat('a', 32)];
request('/api/buildings/upgrade', 400, $hotel + ['request_id' => 'invalid']);
$upgradeReceipt = request('/api/buildings/upgrade', 200, $upgradeRequest);
expect($upgradeReceipt['coins_remaining'], 1400, 'Starting upgrade deducts Coins');
expect(request('/api/buildings/upgrade', 200, $upgradeRequest), $upgradeReceipt, 'Repeated request replays receipt');
request('/api/buildings/skip-upgrade', 409, $upgradeRequest);
request('/api/buildings/upgrade', 409, array_replace($upgradeRequest, $pool));
request('/api/buildings/upgrade', 409, $hotel);
expect((int) player()['coins'], 1400, 'Duplicate upgrade preserves Coins');
$pendingHotel = building(player(), 'hotel_01');
expect($pendingHotel['is_upgrading'], true, 'Ongoing upgrade can be restored');
expect($pendingHotel['current_level'], 1, 'Upgrade does not change level before completion');
expect($pendingHotel['upgrade_remaining_seconds'] > 0, true, 'Remaining upgrade duration restored');

request('/api/buildings/skip-upgrade', 409, $hotel);
expect((int) player()['gems'], 0, 'Insufficient Gems does not charge');
$db->exec('UPDATE players SET gems = 10 WHERE id = 1');
$db->exec("UPDATE player_buildings SET upgrade_ends_at = UTC_TIMESTAMP(6) WHERE player_id = 1 AND building_key = 'hotel_01'");
request('/api/buildings/skip-upgrade', 409, $hotel);
expect(building(player(), 'hotel_01')['current_level'], 2, 'Expired upgrade increments level');
expect(building(player(), 'hotel_01')['current_level'], 2, 'Repeated reads do not increment level');
expect(building(player(), 'hotel_01')['next_upgrade_rules']['cost'], 1800, 'Hotel level 3 is available');
expect((int) player()['total_xp'], 600, 'Expired upgrade grants XP once');
expect((int) player()['gems'], 10, 'Expired upgrade does not charge Gems');
expect(request('/api/buildings/upgrade', 200, $upgradeRequest), $upgradeReceipt, 'Completed action receipt remains replayable');
expect((int) player()['coins'], 1400, 'Replayed receipt leaves balance unchanged');
request('/api/buildings/upgrade', 409, $hotel);

$db->exec("UPDATE player_buildings SET current_level = 1 WHERE player_id = 1 AND building_key = 'hotel_01'");
$failedRequest = $hotel + ['request_id' => str_repeat('c', 32)];
$db->exec('UPDATE players SET coins = 999 WHERE id = 1');
request('/api/buildings/upgrade', 409, $failedRequest);
expect((int) player()['coins'], 999, 'Insufficient Coins does not charge');
expect(
    (int) $db->query("SELECT COUNT(*) FROM building_action_receipts WHERE request_id = REPEAT('c', 32)")->fetchColumn(),
    0,
    'Failed action rolls back its receipt'
);
$db->exec('UPDATE players SET coins = 1000 WHERE id = 1');
request('/api/buildings/upgrade', 200, $failedRequest);
$db->exec("UPDATE player_buildings SET upgrade_ends_at = UTC_TIMESTAMP(6) + INTERVAL 15 SECOND WHERE player_id = 1 AND building_key = 'hotel_01'");
$skipRequest = $hotel + ['request_id' => str_repeat('b', 32)];
$skip = request('/api/buildings/skip-upgrade', 200, $skipRequest);
expect($skip['gems_spent'], 2, 'Gem Skip rounds remaining upgrade time up');
expect($skip['gems_remaining'], 8, 'Upgrade skip deducts Gems');
expect($skip['xp_reward'], 500, 'Upgrade skip grants configured XP');
expect(request('/api/buildings/skip-upgrade', 200, $skipRequest), $skip, 'Repeated Gem Skip replays receipt');
request('/api/buildings/skip-upgrade', 409, $hotel);
expect((int) player()['total_xp'], 1100, 'Upgrade skip grants XP once');
expect((int) player()['gems'], 8, 'Upgrade skip deducts Gems once');

$db->beginTransaction();
expect(WaveProgression::recordCompletion($db, 1, 1, 2), true, 'First wave recorded');
$db->rollBack();
expect((int) player()['last_completed_wave'], 0, 'Rollback clears progress');
expect((int) $db->query('SELECT COUNT(*) FROM player_wave_results')->fetchColumn(), 0, 'Rollback clears wave result');

$db->beginTransaction();
expect(WaveProgression::recordCompletion($db, 1, 1, 2), true, 'Retried wave recorded');
$db->commit();
expect((int) player()['last_completed_wave'], 1, 'Player API returns completed wave');

$db->beginTransaction();
expect(WaveProgression::recordCompletion($db, 1, 1, 2), false, 'Duplicate wave ignored');
try {
    WaveProgression::recordCompletion($db, 1, 3, 3);
    throw new RuntimeException('Out-of-order wave was accepted');
} catch (DomainException $error) {
    expect($error->getMessage(), 'Wave is out of order', 'Out-of-order wave rejected');
}
$db->commit();
expect((int) $db->query('SELECT COUNT(*) FROM player_wave_results')->fetchColumn(), 1, 'Only one wave stored');
expect((int) $db->query('SELECT day_number FROM player_wave_results WHERE player_id = 1 AND wave_number = 1')->fetchColumn(), 2, 'Wave day persisted');

passthru(PHP_BINARY . ' scripts/reset_demo_player.php', $exitStatus);
expect($exitStatus, 0, 'Demo reset exit status');
$reset = player();
expect((int) $reset['coins'], 2500, 'Reset restores coins');
expect((int) $reset['total_xp'], 0, 'Reset clears XP');
expect(building($reset, 'hotel_01')['current_level'], 1, 'Reset restores hotel level');
expect(building($reset, 'pool_01')['repair_status'], 'not_started', 'Reset restores pool state');
expect((int) $reset['last_completed_wave'], 0, 'Reset clears wave progress');
expect((int) $db->query('SELECT COUNT(*) FROM player_wave_results')->fetchColumn(), 0, 'Reset clears saved waves');
expect((int) $db->query('SELECT COUNT(*) FROM building_action_receipts WHERE player_id = 1')->fetchColumn(), 0, 'Reset clears action receipts');
expect((int) $db->query('SELECT COUNT(*) FROM building_action_receipts WHERE player_id = 2')->fetchColumn(), 1, 'Reset preserves other player receipts');

$wave = [
    'wave_number' => 1,
    'day_number' => 1,
    'total_requests' => 8,
    'successful_requests' => 6,
    'performance' => 60.0,
    'guest_satisfaction' => 83.75,
];
foreach ([-1, 101, '80', null] as $invalidScore) {
    request('/api/waves/complete', 400, ['guest_satisfaction' => $invalidScore] + $wave);
}
request('/api/waves/complete', 401, $wave, authenticated: false);
request('/api/waves/complete', 400, array_replace($wave, ['successful_requests' => 9]));
request('/api/waves/complete', 400, array_replace($wave, ['performance' => 90]));
request('/api/waves/complete', 409, array_replace($wave, ['wave_number' => 2]));
expect((int) player()['coins'], 2500, 'Rejected waves preserve coins');

$reward = request('/api/waves/complete', 200, $wave);
expect($reward['coins_awarded'], 37, 'Coin reward uses performance and rating');
expect($reward['xp_awarded'], 80, 'XP reward uses served requests');
expect($reward['resort_rating'], 53, 'Rating follows wave performance');
expect(request('/api/waves/complete', 200, $wave), $reward, 'Retry returns original rewards');
request('/api/waves/complete', 409, array_replace($wave, ['day_number' => 2]));
request('/api/waves/complete', 409, array_replace($wave, ['wave_number' => 2]));

request('/api/waves/complete', 200, ['guest_satisfaction' => 0] + $wave);
$savedPlayer = player();
expect($savedPlayer['guest_satisfaction'], 83.75, 'Retry cannot replace satisfaction');
expect((int) $savedPlayer['coins'], 2537, 'Wave balance persisted once');
expect((int) $savedPlayer['total_xp'], 80, 'Wave XP persisted once');
expect((int) $savedPlayer['current_day'], 2, 'Restart resumes on the next day');
expect((int) $savedPlayer['last_completed_wave'], 1, 'Wave completion persisted');

$db->exec("UPDATE building_definitions SET repair_required_completed_waves = 3 WHERE building_key = 'pool_01'");
request('/api/buildings/repair', 409, $pool);
for ($number = 2; $number <= 3; $number++) {
    $emptyWave = [
        'wave_number' => $number, 'day_number' => $number,
        'total_requests' => 0, 'successful_requests' => 0, 'performance' => 0,
    ];
    $emptyReward = request('/api/waves/complete', 200, $emptyWave);
    expect($emptyReward['coins_awarded'], 0, 'Empty wave grants no coins');
    expect($emptyReward['xp_awarded'], 50, 'Empty wave grants base XP');
}
expect(request('/api/buildings/repair', 200, $pool)['coins_remaining'], 2437, 'Third wave unlocks pool repair');
$pendingPool = building(player(), 'pool_01');
expect($pendingPool['is_repairing'], true, 'Ongoing repair can be restored');
expect($pendingPool['repair_remaining_seconds'] > 0, true, 'Remaining repair duration restored');
$db->exec("UPDATE player_buildings SET repair_ends_at = UTC_TIMESTAMP(6) + INTERVAL 15 SECOND WHERE player_id = 1 AND building_key = 'pool_01'");
$repairSkip = request('/api/buildings/skip-repair', 200, $pool);
expect($repairSkip['gems_spent'], 2, 'Repair skip rounds remaining time up');
expect($repairSkip['gems_remaining'], 998, 'Repair skip deducts Gems');
expect($repairSkip['xp_reward'], 100, 'Repair skip grants configured XP');
request('/api/buildings/skip-repair', 409, $pool);
expect((int) player()['total_xp'], 280, 'Repair skip grants XP once');
expect((int) player()['gems'], 998, 'Repair skip deducts Gems once');
request('/api/buildings/repair', 409, ['building_key' => 'bungalow_01']);

$garden = ['building_key' => 'garden_01'];
$animal = ['building_key' => 'animal_01'];
$startingProduction = player();
expect(production($startingProduction, 'garden_01')['ingredient_type'], 0, 'Garden starts with Fruit');
expect(production($startingProduction, 'animal_01')['ingredient_type'], 2, 'Animal production starts with Meat');

$gardenCollect = $garden + ['request_id' => str_repeat('d', 32)];
request('/api/production/collect', 400, $garden);
$db->exec("UPDATE garden_productions SET production_status = 'producing', production_ends_at = UTC_TIMESTAMP(6) + INTERVAL 10 SECOND WHERE player_id = 1 AND garden_key = 'garden_01'");
request('/api/production/collect', 409, $gardenCollect);
expect(stock(player(), 0), 0, 'Unfinished production grants no ingredients');

$gardenUpgrade = $garden + ['request_id' => str_repeat('e', 32)];
$priorCoins = (int) player()['coins'];
expect(request('/api/production/upgrade', 200, $gardenUpgrade), ['status' => 'ok'], 'Garden upgrade accepted');
request('/api/production/upgrade', 200, $gardenUpgrade);
$upgraded = player();
expect((int) $upgraded['coins'], $priorCoins - 150, 'Production upgrade charges once');
expect(production($upgraded, 'garden_01')['current_level'], 2, 'Production level persists');
expect(production($upgraded, 'garden_01')['speed_multiplier'], 1.25, 'In-flight production speeds up');
expect(production($upgraded, 'garden_01')['remaining_seconds'] <= 8, true, 'Remaining time is rescaled');

$db->exec("UPDATE garden_productions SET production_ends_at = UTC_TIMESTAMP(6) WHERE player_id = 1 AND garden_key = 'garden_01'");
expect(production(player(), 'garden_01')['production_status'], 'ready', 'Expired batch is restored as ready');
request('/api/production/collect', 200, $gardenCollect);
$db->exec("UPDATE garden_productions SET production_ends_at = UTC_TIMESTAMP(6) WHERE player_id = 1 AND garden_key = 'garden_01'");
request('/api/production/collect', 200, $gardenCollect);
$afterCollect = player();
expect(stock($afterCollect, 0), 3, 'Fruit credited exactly once');
expect(stock($afterCollect, 1), 0, 'Replayed request does not collect the next batch');
expect(production($afterCollect, 'garden_01')['ingredient_type'], 1, 'Garden rotates recipes');

$animalUpgrade = $animal + ['request_id' => str_repeat('f', 32)];
request('/api/production/upgrade', 200, $animalUpgrade);
$db->exec("UPDATE garden_productions SET production_ends_at = UTC_TIMESTAMP(6) WHERE player_id = 1 AND garden_key = 'animal_01'");
request('/api/production/collect', 200, $animal + ['request_id' => str_repeat('1', 32)]);
$animalsCollected = player();
expect(stock($animalsCollected, 2), 2, 'Animal production credits Meat');
expect(production($animalsCollected, 'animal_01')['ingredient_type'], 4, 'Upgraded animal production unlocks Eggs');

$conversion = ['ingredient_type' => 0, 'request_id' => str_repeat('2', 32)];
request('/api/inventory/convert', 400, ['ingredient_type' => 5, 'request_id' => str_repeat('3', 32)]);
request('/api/inventory/convert', 409, $conversion);
expect((int) player()['resources'], 150, 'Insufficient ingredients preserve Resources');
$db->exec('UPDATE player_inventory SET amount = 20 WHERE player_id = 1 AND ingredient_type = 0');
request('/api/inventory/convert', 200, $conversion);
request('/api/inventory/convert', 200, $conversion);
$converted = player();
expect(stock($converted, 0), 10, 'Conversion consumes ingredients once');
expect((int) $converted['resources'], 155, 'Conversion grants Resources once');

passthru(escapeshellarg(PHP_BINARY) . ' scripts/init_demo_player.php', $initStatus);
expect($initStatus, 0, 'Demo initialization can run twice');
expect((int) player()['resources'], 155, 'Repeated initialization preserves progress');

require __DIR__ . '/catalog.php';
require __DIR__ . "/offline.php";
require __DIR__ . '/resort.php';
echo "Backend integration tests passed.\n";
