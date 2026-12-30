<?php

declare(strict_types=1);

require_once __DIR__ . '/../src/ResortState.php';
require_once __DIR__ . '/../src/Database.php';

$db = Database::connect();

$playerId = 1;
$db->beginTransaction();

try {
    $stmt = $db->prepare('SELECT id FROM players WHERE id = :player_id FOR UPDATE');
    $stmt->execute(['player_id' => $playerId]);
    if ($stmt->fetchColumn() === false) {
        throw new RuntimeException('Demo player not found. Run the database migrations first.');
    }

    // Reset currencies.
    $stmt = $db->prepare(
        'UPDATE players
         SET coins = 2500,
             gems = :gems,
             resources = 150
         WHERE id = :player_id'
    );

    $stmt->execute([
        'gems' => in_array('--fresh', $argv, true) ? 0 : 1000,
        'player_id' => $playerId
    ]);

    // Reset Resort progression.
    $stmt = $db->prepare(
        "UPDATE player_progress
         SET save_id = UUID(), resort_level = 1,
             last_active_at = NULL,
             current_xp = 0,
             total_xp = 0,
             resort_rating = 50,
             guest_satisfaction = 0,
             current_day = 1,
             day_phase = 'day',
             last_completed_wave = 0,
             last_rewarded_wave = 0
         WHERE player_id = :player_id"
    );

    $stmt->execute([
        'player_id' => $playerId
    ]);

    $stmt = $db->prepare('DELETE FROM player_wave_results WHERE player_id = :player_id');
    $stmt->execute(['player_id' => $playerId]);

    $stmt = $db->prepare('DELETE FROM building_action_receipts WHERE player_id = :player_id');
    $stmt->execute(['player_id' => $playerId]);

    // Reset inventory.
    $stmt = $db->prepare(
        'UPDATE player_inventory
         SET amount = 0
         WHERE player_id = :player_id'
    );

    $stmt->execute([
        'player_id' => $playerId
    ]);

    // Reset production as well as the ingredients it created.
    $stmt = $db->prepare(
        'UPDATE garden_productions
         SET current_level = 1,
             ingredient_type = NULL,
             production_amount = 0,
             production_status = \'idle\',
             production_ends_at = NULL
         WHERE player_id = :player_id'
    );
    $stmt->execute(['player_id' => $playerId]);

    // Use the same building defaults as player initialization.
    $stmt = $db->prepare(
        'INSERT INTO player_buildings (
             player_id, building_key, current_level, repair_status,
             repair_ends_at, upgrade_ends_at
         )
         SELECT :player_id, building_key, 1, initial_repair_status, NULL, NULL
         FROM building_definitions
         WHERE enabled = 1
         ON DUPLICATE KEY UPDATE
             current_level = 1,
             repair_status = VALUES(repair_status),
             repair_ends_at = NULL,
             upgrade_ends_at = NULL'
    );
    $stmt->execute(['player_id' => $playerId]);

    foreach (['player_workers', 'player_areas', 'player_service_boosts'] as $table) {
        $db->prepare("DELETE FROM $table WHERE player_id = ?")->execute([$playerId]);
    }
    ResortState::initialize($db, $playerId);
    $db->commit();

    echo "Demo player reset successfully.\n";

} catch (Throwable $e) {
    if ($db->inTransaction()) {
        $db->rollBack();
    }

    throw $e;
}
