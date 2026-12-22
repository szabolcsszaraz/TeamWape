<?php

declare(strict_types=1);

require_once __DIR__ . '/ResortState.php';
require_once __DIR__ . '/BuildingCatalog.php';

final class PlayerInitialization
{
    public static function create(PDO $db, ?int $explicitPlayerId = null): int
    {
        $db->beginTransaction();

        try {
            // 1. Create player
            $stmt = $db->prepare(
                'INSERT INTO players (
                    id,
                    coins,
                    gems,
                    resources
                ) VALUES (
                    :id,
                    :coins,
                    :gems,
                    :resources
                )'
            );

            $stmt->execute([
                'id' => $explicitPlayerId,
                'coins' => 2500,
                'gems' => 0,
                'resources' => 150,
            ]);

            $playerId = $explicitPlayerId ?? (int) $db->lastInsertId();

            // 2. Initialize player progression
            $stmt = $db->prepare(
                'INSERT INTO player_progress (
                    player_id
                ) VALUES (
                    :player_id
                )'
            );

            $stmt->execute([
                'player_id' => $playerId,
            ]);

            // 3. Initialize ingredient inventory
            $stmt = $db->prepare(
                'INSERT INTO player_inventory (
                    player_id,
                    ingredient_type,
                    amount
                ) VALUES (
                    :player_id,
                    :ingredient_type,
                    0
                )'
            );

            for ($type = 0; $type < 5; $type++) {
                $stmt->execute([
                    'player_id' => $playerId,
                    'ingredient_type' => $type,
                ]);
            }

            // 4. Load all enabled building definitions
            // from MariaDB instead of buildings.php
            $buildings = BuildingCatalog::all($db);

            // 5. Initialize player buildings
            $stmt = $db->prepare(
                'INSERT INTO player_buildings (
                    player_id,
                    building_key,
                    current_level,
                    repair_status,
                    repair_ends_at,
                    upgrade_ends_at
                ) VALUES (
                    :player_id,
                    :building_key,
                    1,
                    :repair_status,
                    NULL,
                    NULL
                )'
            );

            foreach ($buildings as $buildingKey => $definition) {
                $status = $definition[
                    'initial_repair_status'
                ] ?? 'not_started';

                if (
                    !in_array(
                        $status,
                        ['not_started', 'completed'],
                        true
                    )
                ) {
                    throw new RuntimeException(
                        'Invalid repair status for ' .
                        $buildingKey
                    );
                }

                $stmt->execute([
                    'player_id' => $playerId,
                    'building_key' => $buildingKey,
                    'repair_status' => $status,
                ]);
            }

            ResortState::initialize($db, $playerId);
            $db->commit();

            return $playerId;

        } catch (Throwable $e) {
            if ($db->inTransaction()) {
                $db->rollBack();
            }

            throw $e;
        }
    }
}
