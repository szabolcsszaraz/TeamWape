<?php

declare(strict_types=1);

// Run on the disposable database, once on each side of a PHP process restart.
$upgrade = ['worker_key' => 'worker_01', 'request_id' => str_repeat('a', 32)];
$unlock = ['area_key' => 'second_island', 'request_id' => str_repeat('b', 32)];
$transfer = ['worker_key' => 'worker_01', 'building_key' => 'restaurant_01', 'request_id' => str_repeat('c', 32)];
$boost = ['building_key' => 'restaurant_01', 'request_id' => str_repeat('d', 32)];

$next = ['day_number' => 4, 'request_id' => str_repeat('6', 32)];
$completed = ['day_number' => 5, 'wave_number' => 4, 'total_requests' => 0,
    'successful_requests' => 0, 'performance' => 0];

if (!$restarted) {
    passthru(escapeshellarg(PHP_BINARY) . ' scripts/reset_demo_player.php', $status);
    expect($status, 0, 'Reset before restart test');
    $db->exec("UPDATE player_buildings SET repair_status='completed'
               WHERE player_id=1 AND building_key IN ('hotel_01','restaurant_01','beach_bar_01')");
    request('/api/workers/upgrade', 401, $upgrade, false);
    request('/api/workers/upgrade', 400, $upgrade + ['performance_level' => 5]);
    request('/api/workers/transfer', 400, ['building_key' => 'pool_01']);
    request('/api/workers/transfer', 409, ['building_key' => 'pool_01'] + $transfer);
    request('/api/areas/unlock', 409, $unlock);
    $db->exec('UPDATE players SET coins = 0, gems = 10 WHERE id = 1');
    $db->exec('UPDATE player_progress SET resort_level = 2, last_completed_wave = 3, current_day = 4 WHERE player_id = 1');
    request('/api/areas/unlock', 409, $unlock);
    request('/api/workers/upgrade', 409, $upgrade);
    expect(player()['unlocked_areas'], ['main_island'], 'Failed purchase rolled back');
    expect(player()['workers'][0]['performance_level'], 1, 'Failed upgrade rolled back');
    $db->exec('UPDATE players SET coins = 2500 WHERE id = 1');
    request('/api/workers/upgrade', 200, $upgrade);
    request('/api/workers/transfer', 200, $transfer);
    request('/api/workers/transfer', 409, ['building_key' => 'hotel_01'] + $transfer);
    request('/api/areas/unlock', 200, $unlock);
    request('/api/services/boost', 200, $boost);
    request('/api/player/next-day', 401, $next, false);
    request('/api/player/next-day', 400, ['day_number' => 4]);
    request('/api/player/next-day', 400, $next + ['coins' => 10]);
    request('/api/player/next-day', 409, ['day_number' => 7] + $next);
    $before = player();
    request('/api/player/next-day', 200, $next);
    expect(player()['total_xp'], $before['total_xp'], 'Empty day grants no XP');
    request('/api/waves/complete', 200, $completed);
    expect(player()['total_xp'], $before['total_xp'] + 50, 'Completed wave grants XP');
    return;
}

$saved = request('/api/player/resume', 200, ['away_seconds' => 0])['player'];
expect($saved['workers'][0], ['worker_key'=>'worker_01', 'building_key'=>'restaurant_01', 'performance_level'=>2], 'Worker restored');
expect($saved['unlocked_areas'], ['main_island', 'second_island'], 'Purchase restored');
expect($saved['last_completed_wave'], 4, 'Wave checkpoint restored');
expect($saved['current_day'], 6, 'Empty day and wave each advanced once');
request('/api/player/next-day', 200, $next);
request('/api/player/next-day', 409, ['request_id' => str_repeat('7', 32)] + $next);
request('/api/waves/complete', 200, $completed);
expect(player()['current_day'], 6, 'Lost responses never advance twice');
expect(player()['total_xp'], $saved['total_xp'], 'Wave replay never duplicates XP');
expect(strlen($saved['save_id']), 36, 'Save identity returned');
expect($saved['service_boosts'][0]['used_day'], 4, 'Daily boost restored');
request('/api/workers/upgrade', 200, $upgrade);
request('/api/areas/unlock', 200, $unlock);
request('/api/services/boost', 200, $boost);
expect(player()['coins'], 900, 'Restart retries never double-charge coins');
expect(player()['gems'], 7, 'Restart retries never double-charge gems');
$db->exec('UPDATE player_service_boosts SET ends_at = UTC_TIMESTAMP(), used_day = 6 WHERE player_id = 1');
request('/api/services/boost', 409, ['request_id' => str_repeat('e', 32)] + $boost);
expect((float) player()['service_boosts'][0]['remaining_seconds'], 0.0, 'Expired boost stays expired');
$token = ApiAuthentication::issue($db, 2);
expect(player()['save_id'] !== $saved['save_id'], true, 'Other player has a separate journal');
expect(player()['workers'][0]['performance_level'], 1, 'Other worker unaffected');
expect(player()['unlocked_areas'], ['main_island'], 'Other island unaffected');
$token = ApiAuthentication::issue($db, 1);
expect(player()['save_id'], $saved['save_id'], 'Session renewal retains journal identity');
require __DIR__ . '/conditions.php';
passthru(escapeshellarg(PHP_BINARY) . ' scripts/reset_demo_player.php', $status);
expect($status, 0, 'Demo reset after restart');
expect(player()['save_id'] !== $saved['save_id'], true, 'Demo reset isolates pending saves');
expect(player()['workers'][0]['building_key'], 'hotel_01', 'Initial assignment restored');
expect(player()['service_boosts'], [], 'Boost reset');
expect(player()['unlocked_areas'], ['main_island'], 'Area reset');
echo "Resort restart tests passed.\n";
