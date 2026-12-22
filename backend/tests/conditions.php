<?php

declare(strict_types=1);

// Disposable restart fixture with a purchased island, trained worker and used boost.
$resume = '/api/player/resume';
$simulateReturn = static function (int $seconds) use ($db, $resume): array {
    $db->exec("UPDATE player_progress SET last_active_at = UTC_TIMESTAMP(6) - INTERVAL $seconds SECOND WHERE player_id = 1");
    return request($resume, 200, ['away_seconds' => $seconds])['player'];
};
$db->exec("UPDATE player_buildings SET repair_status='in_progress', repair_ends_at=UTC_TIMESTAMP(6) + INTERVAL 1 HOUR
           WHERE player_id=1 AND building_key='pool_01'");
$db->exec("UPDATE player_buildings SET upgrade_ends_at=UTC_TIMESTAMP(6) + INTERVAL 1 HOUR
           WHERE player_id=1 AND building_key='hotel_01'");
$db->exec("UPDATE player_service_boosts SET ends_at=UTC_TIMESTAMP(6) + INTERVAL 20 SECOND WHERE player_id=1");
$start = player();
$short = $simulateReturn(5);
expect(building($short, 'pool_01')['is_repairing'], true, 'Repair stays scheduled during a short absence');
expect(building($short, 'hotel_01')['is_upgrading'], true, 'Upgrade stays scheduled during a short absence');
expect($short['service_boosts'][0]['remaining_seconds'] > 0, true, 'Active boost restored');
expect($short['service_boosts'][0]['remaining_seconds'] <= $start['service_boosts'][0]['remaining_seconds'], true, 'Boost not extended');

// The server clock, not the client duration, decides when work is complete.
$early = $simulateReturn(120);
expect(building($early, 'pool_01')['repair_ends_at'], building($start, 'pool_01')['repair_ends_at'], 'No early repair');
expect(building($early, 'hotel_01')['upgrade_ends_at'], building($start, 'hotel_01')['upgrade_ends_at'], 'No early upgrade');
$db->exec("UPDATE player_buildings SET repair_ends_at=UTC_TIMESTAMP(6) - INTERVAL 1 SECOND
           WHERE player_id=1 AND building_key='pool_01'");
$db->exec("UPDATE player_buildings SET upgrade_ends_at=UTC_TIMESTAMP(6) - INTERVAL 1 SECOND
           WHERE player_id=1 AND building_key='hotel_01'");
$db->exec("UPDATE player_service_boosts SET ends_at=UTC_TIMESTAMP(6) - INTERVAL 1 SECOND WHERE player_id=1");
$long = $simulateReturn(30 * 86400);
expect($long['offline']['repairs'], 1, 'Only the scheduled repair completed');
expect($long['offline']['upgrades'], 1, 'Only the scheduled upgrade completed');
expect(building($long, 'pool_01')['repair_status'], 'completed', 'Pool ready');
expect(building($long, 'hotel_01')['current_level'], building($start, 'hotel_01')['current_level'] + 1, 'Hotel upgraded once');
expect(building($long, 'bungalow_01')['repair_status'], 'not_started', 'Unpurchased repair unchanged');
expect($long['service_boosts'][0]['remaining_seconds'], 0, 'Expired boost not reactivated');
expect($long['service_boosts'][0]['used_day'], $start['service_boosts'][0]['used_day'], 'Usage retained');
$again = $simulateReturn(86400);
expect($again['buildings'], $long['buildings'], 'No building decay or repeated completion');
expect($again['total_xp'], $long['total_xp'], 'No repeated building XP');
foreach ([$short, $early, $long, $again] as $snapshot) {
    foreach (['workers', 'unlocked_areas', 'guest_satisfaction', 'resort_rating', 'current_day', 'last_completed_wave'] as $field) {
        expect($snapshot[$field], $start[$field], "Return preserves $field");
    }
}

// Inject an unintended side effect into a reward and verify full rollback.
foreach (["UPDATE player_workers SET performance_level=1 WHERE player_id=1",
          "UPDATE player_buildings SET repair_status='not_started' WHERE player_id=1 AND building_key='pool_01'"] as $damage) {
    $db->exec("UPDATE player_progress SET last_active_at=UTC_TIMESTAMP(6) - INTERVAL 2 MINUTE WHERE player_id=1");
    $db->exec("CREATE TRIGGER test_offline_damage AFTER UPDATE ON players FOR EACH ROW $damage");
    try {
        request($resume, 503, ['away_seconds'=>120]);
    } finally {
        $db->exec('DROP TRIGGER test_offline_damage');
    }
    $intact = player();
    foreach (['workers', 'buildings', 'coins', 'inventory'] as $field) {
        expect($intact[$field], $again[$field], "Rejected resume rolls back $field");
    }
}
echo "Resort condition tests passed.\n";
