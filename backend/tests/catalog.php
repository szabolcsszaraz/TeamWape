<?php

declare(strict_types=1);

// Run on a separate save so the offline/restart fixtures keep their original state.
(function (PDO $db) use (&$token): void {
    $previous = $token;
    $id = PlayerInitialization::create($db);
    $token = ApiAuthentication::issue($db, $id);
    $levels = [
        'hotel_01' => 5, 'restaurant_01' => 3, 'beach_bar_01' => 3,
        'pool_01' => 3, 'bungalow_01' => 3, 'dock_01' => 3,
        'garden_01' => 3, 'animal_01' => 3,
    ];
    $initial = player();
    foreach ($levels as $key => $max) {
        expect(building($initial, $key)['current_level'], 1, "$key initialized");
    }

    $db->exec("UPDATE players SET coins=0, gems=0 WHERE id=$id");
    foreach (['hotel_01', 'beach_bar_01', 'restaurant_01'] as $starter) {
        $state = building($initial, $starter);
        expect($state['repair_status'], 'not_started', "$starter starts ruined");
        expect($state['repair_rules']['cost'], 0, "$starter costs no coins");
        expect($state['repair_rules']['duration_seconds'], 5, "$starter repairs in five seconds");
        $body = ['building_key' => $starter];
        request('/api/buildings/upgrade', 409, $body);
        expect(request('/api/buildings/repair', 200, $body)['coins_remaining'], 0, "$starter free repair");
        request('/api/buildings/repair', 409, $body);
    }
    $db->exec("UPDATE player_buildings SET repair_ends_at=UTC_TIMESTAMP(6) WHERE player_id=$id AND repair_status='in_progress'");
    $restored = player();
    $db->exec(file_get_contents(__DIR__ . '/../database/migrations/019_free_starter_repairs.sql'));
    foreach (['hotel_01', 'beach_bar_01', 'restaurant_01'] as $starter) {
        expect(building($restored, $starter)['repair_status'], 'completed', "$starter restored");
        expect(building(player(), $starter)['repair_status'], 'completed', "$starter stays repaired");
    }

    // Simulate a pre-migration save with an upgraded garden and a missing restaurant.
    $db->exec("DELETE FROM player_buildings WHERE player_id=$id AND building_key IN ('restaurant_01','garden_01')");
    $db->exec("UPDATE garden_productions SET current_level=2 WHERE player_id=$id AND garden_key='garden_01'");
    $db->exec(file_get_contents(__DIR__ . '/../database/migrations/018_complete_building_catalog.sql'));
    expect(building(player(), 'garden_01')['current_level'], 2, 'Preserve existing production level');
    expect(building(player(), 'restaurant_01')['repair_status'], 'not_started', 'Backfill restaurant');
    $db->exec("UPDATE players SET coins=100000 WHERE id=$id");
    $db->exec("UPDATE player_progress SET resort_level=20, last_completed_wave=20 WHERE player_id=$id");
    foreach ($levels as $key => $max) {
        $body = ['building_key' => $key];
        $db->prepare("UPDATE player_buildings SET repair_status='not_started' WHERE player_id=? AND building_key=?")
            ->execute([$id, $key]);
        $before = player();
        $rules = building($before, $key)['repair_rules'];
        request('/api/buildings/upgrade', 409, $body);
        request('/api/buildings/repair', 200, $body);
        $db->exec("UPDATE player_buildings SET repair_ends_at=UTC_TIMESTAMP(6) WHERE player_id=$id AND repair_status='in_progress'");
        $after = player();
        expect((int) $after['coins'], (int) $before['coins'] - $rules['cost'], "$key repair cost");
        expect((int) $after['total_xp'], (int) $before['total_xp'] + $rules['xp_reward'], "$key repair XP");
        for ($level = building($after, $key)['current_level'] + 1; $level <= $max; $level++) {
            $before = $after;
            $rules = building($before, $key)['next_upgrade_rules'];
            $result = request('/api/buildings/upgrade', 200, $body);
            expect($result['duration_seconds'], $rules['duration_seconds'], "$key duration");
            $db->exec("UPDATE player_buildings SET upgrade_ends_at=UTC_TIMESTAMP(6) WHERE player_id=$id AND upgrade_ends_at IS NOT NULL");
            $after = player();
            expect(building($after, $key)['current_level'], $level, "$key level");
            expect((int) $after['coins'], (int) $before['coins'] - $rules['cost'], "$key upgrade cost");
            expect((int) $after['total_xp'], (int) $before['total_xp'] + $rules['xp_reward'], "$key upgrade XP");
            if (in_array($key, ['garden_01', 'animal_01'], true)) {
                expect(production($after, $key)['current_level'], $level, "$key production level");
            }
        }
        expect(building($after, $key)['next_upgrade_rules'], null, "$key at maximum");
        request('/api/buildings/upgrade', 409, $body);
    }
    $token = $previous;
})($db);
