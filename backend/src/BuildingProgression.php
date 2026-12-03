<?php

declare(strict_types=1);

final class BuildingProgression
{
    public static function completeFinishedUpgrades(
        PDO $db,
        int $playerId
    ): int {
        $db->beginTransaction();

        try {
            $stmt = $db->prepare(
                'SELECT id
                 FROM player_buildings
                 WHERE player_id = :player_id
                   AND upgrade_ends_at IS NOT NULL
                   AND upgrade_ends_at <= UTC_TIMESTAMP(6)
                 FOR UPDATE'
            );

            $stmt->execute([
                'player_id' => $playerId
            ]);

            $buildings = $stmt->fetchAll();

            $update = $db->prepare(
                'UPDATE player_buildings
                 SET current_level = current_level + 1,
                     upgrade_ends_at = NULL
                 WHERE id = :id'
            );

            foreach ($buildings as $building) {
                $update->execute([
                    'id' => $building['id']
                ]);
            }

            $db->commit();

            return count($buildings);
        } catch (Throwable $e) {
            if ($db->inTransaction()) {
                $db->rollBack();
            }

            throw $e;
        }
    }
}
