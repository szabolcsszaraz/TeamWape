<?php

declare(strict_types=1);

require_once __DIR__ . '/src/Database.php';

$db = Database::connect();

$playerId = 1;
$config = require __DIR__ . '/config/buildings.php';

$db->beginTransaction();

try {
    // Reset currencies.
    $stmt = $db->prepare(
        'UPDATE players
         SET coins = 2500,
             gems = 1000,
             resources = 150
         WHERE id = :player_id'
    );

    $stmt->execute([
        'player_id' => $playerId
    ]);

    // Reset Resort progression.
    $stmt = $db->prepare(
        'UPDATE player_progress
         SET resort_level = 1,
             current_xp = 0,
             total_xp = 0,
             current_day = 1
         WHERE player_id = :player_id'
    );

    $stmt->execute([
        'player_id' => $playerId
    ]);

    // Reset inventory.
    $stmt = $db->prepare(
        'UPDATE player_inventory
         SET amount = 0
         WHERE player_id = :player_id'
    );

    $stmt->execute([
        'player_id' => $playerId
    ]);

    // Reset all existing buildings.
    $stmt = $db->prepare(
        'UPDATE player_buildings
         SET current_level = 1,
             repair_status = :repair_status,
             repair_ends_at = NULL,
             upgrade_ends_at = NULL
         WHERE player_id = :player_id
           AND building_key = :building_key'
    );

    foreach ($config as $buildingKey => $rules) {
        $repairStatus =
            $rules['initial_repair_status'] ?? 'not_started';

        $stmt->execute([
            'repair_status' => $repairStatus,
            'player_id' => $playerId,
            'building_key' => $buildingKey
        ]);
    }

    $db->commit();

    echo "Demo player reset successfully.\n";

} catch (Throwable $e) {
    if ($db->inTransaction()) {
        $db->rollBack();
    }

    throw $e;
}
