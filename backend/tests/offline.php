<?php

declare(strict_types=1);

// Called by integration.php against its disposable database.
$resume = '/api/player/resume';
request($resume, 401, ['away_seconds'=>60], false);
request($resume, 400, ['away_seconds'=>-1]);
request($resume, 400, ['away_seconds'=>60, 'player_id'=>2]);
request('/api/player/activity', 200, []);
$before = player();
expect($before['guest_satisfaction'], 83.75, 'Legacy requests retain the last reported score');
$protected = static function (array $start, array $end): void {
    foreach (['save_id', 'gems', 'resources', 'current_day', 'last_completed_wave', 'resort_rating',
              'guest_satisfaction', 'workers', 'unlocked_areas'] as $field) {
        expect($end[$field], $start[$field], 'Offline preserves ' . $field);
    }
    foreach (['total_xp', 'resort_level', 'coins'] as $field) {
        expect($end[$field] >= $start[$field], true, 'No offline loss of ' . $field);
    }
    if ($end['resort_level'] === $start['resort_level']) {
        expect($end['current_xp'] >= $start['current_xp'], true, 'No XP loss within level');
    }
    foreach ($start['inventory'] as $slot) {
        expect(stock($end, $slot['ingredient_type']) >= $slot['amount'], true, 'No ingredient loss');
    }
    foreach ($start['buildings'] as $item) {
        $current = building($end, $item['building_key']);
        expect($current['current_level'] >= $item['current_level'], true, 'Building level preserved');
        if ($item['repair_status'] === 'completed') {
            expect($current['repair_status'], 'completed', 'Building remains repaired');
        }
    }
};
$otherCoins = $db->query('SELECT coins FROM players WHERE id = 2')->fetchColumn();
$other = $db->query('SELECT SUM(amount) FROM player_inventory WHERE player_id = 2')->fetchColumn();

$away = static function (int $seconds) use ($db): void {
    $db->exec("UPDATE player_progress SET last_active_at = UTC_TIMESTAMP(6) - INTERVAL $seconds SECOND WHERE player_id = 1");
    $db->exec("UPDATE garden_productions SET production_status = 'producing', current_level = 1,
        ingredient_type = IF(garden_key='garden_01', 0, 2), production_amount = IF(garden_key='garden_01', 3, 2),
        production_ends_at = UTC_TIMESTAMP(6) - INTERVAL $seconds SECOND + INTERVAL 5 SECOND WHERE player_id = 1");
};
$away(2);
$short = request($resume, 200, ['away_seconds'=>3600])['player'];
$protected($before, $short);
expect(isset($short['offline']), false, 'Client cannot extend absence beyond server time');
expect($short['inventory'], $before['inventory'], 'Incomplete production gives no credit');

$away(30);
$db->exec("UPDATE player_buildings SET upgrade_ends_at = UTC_TIMESTAMP(6) - INTERVAL 1 SECOND
           WHERE player_id = 1 AND building_key = 'hotel_01'");
$medium = request($resume, 200, ['away_seconds'=>30])['player'];
$protected($short, $medium);
expect($medium['offline']['upgrades'], 1, 'Offline upgrade completes');
expect($medium['offline']['seconds'], 30, 'Offline time');
expect(stock($medium, 0) - stock($before, 0), 6, 'Two fruit cycles');
expect(stock($medium, 1) - stock($before, 1), 2, 'One vegetable cycle');
expect(stock($medium, 2) - stock($before, 2), 4, 'Two meat cycles');
expect(production($medium, 'garden_01')['ingredient_type'], 1, 'Recipe rotation resumes');
$retry = request($resume, 200, ['away_seconds'=>30])['player'];
expect($retry['inventory'], $medium['inventory'], 'Resume retry cannot duplicate inventory');
expect(isset($retry['offline']), false, 'No duplicate summary');

$away(86400);
$long = request($resume, 200, ['away_seconds'=>86400])['player'];
$limits = require __DIR__ . '/../config/offline.php';
foreach ([0, 1, 2] as $type) {
    expect(stock($long, $type) - stock($medium, $type), $limits['ingredient_limits'][$type], 'Long absence bounded');
}
foreach ($long['offline']['ingredients'] as $gain) {
    $type = $gain['ingredient_type'];
    expect($gain['amount'], stock($long, $type) - stock($medium, $type), 'Summary matches applied inventory');
}
$protected($medium, $long);
expect($db->query('SELECT SUM(amount) FROM player_inventory WHERE player_id = 2')->fetchColumn(), $other, 'Other player unaffected');
expect($medium['offline']['limited'], false, 'Normal production has no limit notice');
expect($long['offline']['limited'], true, 'Long absence has a limit notice');
expect($long['offline']['credited_seconds'], $limits['max_seconds'], 'Offline duration capped');
expect($long['offline']['coins'], $limits['coin_limit'], 'Long absence capped coins');
expect($long['coins'] - $medium['coins'], $long['offline']['coins'], 'Summary matches wallet');
expect(request($resume, 200, ['away_seconds'=>86400])['player']['coins'], $long['coins'], 'Retry never pays twice');

$simulate = static function (int $seconds) use ($away, $resume, $limits, $protected): array {
    $previous = player();
    $away($seconds);
    $next = request($resume, 200, ['away_seconds'=>$seconds])['player'];
    $protected($previous, $next);
    expect($next['coins'] - $previous['coins'], $next['offline']['coins'], 'Actual coin credit');
    expect($next['offline']['credited_seconds'], min($seconds, $limits['max_seconds']), 'Credited production interval');
    return $next['offline'];
};

$period = $limits['seconds_per_coin'];
$cap = $limits['coin_limit'];
foreach ([$period - 1 => 0, $period => 1, $period * $cap - 1 => $cap - 1,
          $period * $cap => $cap, $period * ($cap + 1) => $cap] as $seconds => $expected) {
    expect($simulate($seconds)['coins'], $expected, 'Coin boundary at ' . $seconds);
}
foreach ([-1, 0, 1] as $offset) {
    $simulate($limits['max_seconds'] + $offset);
}

// Level 1 meat starts after five seconds, then repeats every 20 seconds.
foreach ([584 => 58, 585 => 60, 605 => 60] as $seconds => $expected) {
    $summary = $simulate($seconds);
    $gains = array_column($summary['ingredients'], 'amount', 'ingredient_type');
    expect($gains[2], $expected, 'Meat boundary at ' . $seconds);
    expect($summary['limited'], $seconds > 585, 'Notice only when production is truncated');
}
// Simulate a regression in the disposable DB. The reward and penalty must both roll back.
$baseline = player();
$away(120);
$db->exec('CREATE TRIGGER test_offline_penalty BEFORE UPDATE ON players FOR EACH ROW
           SET NEW.resources = OLD.resources - 1');
try {
    request($resume, 503, ['away_seconds'=>120]);
} finally {
    $db->exec('DROP TRIGGER test_offline_penalty');
}
$recovered = request($resume, 200, ['away_seconds'=>120])['player'];
$protected($baseline, $recovered);
expect($recovered['coins'], $baseline['coins'] + 2, 'Retry after rollback pays once');
expect($recovered['offline']['seconds'], 120, 'Rollback retained offline time');
$simulate(30 * 86400);
$db->exec('UPDATE players SET coins = 2147483646 WHERE id = 1');
$db->exec('UPDATE player_inventory SET amount = 2147483646 WHERE player_id = 1 AND ingredient_type = 0');
$nearFull = $simulate(120);
expect($nearFull['coins'], 1, 'Wallet capacity limits displayed coins');
expect(array_column($nearFull['ingredients'], 'amount', 'ingredient_type')[0], 1, 'Inventory capacity limits displayed fruit');
expect($simulate(120)['coins'], 0, 'Full wallet never overflows');
expect(player()['coins'], 2147483647, 'Wallet remains at capacity');
expect($db->query('SELECT coins FROM players WHERE id = 2')->fetchColumn(), $otherCoins, 'Other wallet unchanged');
echo "Offline progress tests passed.\n";
