<?php

declare(strict_types=1);

final class GardenProgression
{
    public static function completeFinishedProductions(
        PDO $db,
        int $playerId
    ): int {
        $stmt = $db->prepare(
            "UPDATE garden_productions
             SET production_status = 'ready'
             WHERE player_id = :player_id
               AND production_status = 'producing'
               AND production_ends_at IS NOT NULL
               AND production_ends_at <= UTC_TIMESTAMP(6)"
        );

        $stmt->execute([
            'player_id' => $playerId
        ]);

        return $stmt->rowCount();
    }
}
