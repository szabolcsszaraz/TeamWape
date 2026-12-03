<?php

declare(strict_types=1);

final class PlayerRepository
{
    public static function findById(PDO $db, int $playerId): ?array
    {
        $stmt = $db->prepare(
            'SELECT
                p.id,
                p.coins,
                p.gems,
                p.resources,
                pr.resort_level,
                pr.current_xp,
                pr.total_xp,
                pr.current_day
             FROM players p
             LEFT JOIN player_progress pr
                ON pr.player_id = p.id
             WHERE p.id = :player_id'
        );

        $stmt->execute([
            'player_id' => $playerId
        ]);

        $player = $stmt->fetch();

        if ($player === false) {
            return null;
        }

        $inventoryStmt = $db->prepare(
            'SELECT ingredient_type, amount
             FROM player_inventory
             WHERE player_id = :player_id
             ORDER BY ingredient_type'
        );

        $inventoryStmt->execute([
            'player_id' => $playerId
        ]);

        $player['inventory'] = $inventoryStmt->fetchAll();

        return $player;
    }
}
