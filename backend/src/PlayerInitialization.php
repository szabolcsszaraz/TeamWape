<?php

declare(strict_types=1);

final class PlayerInitialization
{
    public static function create(PDO $db): int
    {
        $db->beginTransaction();

        try {
            // New player with default currencies
            $db->exec(
                'INSERT INTO players (coins, gems, resources)
                 VALUES (2500, 0, 150)'
            );

            $playerId = (int) $db->lastInsertId();

            // Default player progression
            $progress = $db->prepare(
                'INSERT INTO player_progress (player_id)
                 VALUES (:player_id)'
            );

            $progress->execute([
                'player_id' => $playerId
            ]);

            // Initialize all five ingredients with zero amount
            $inventory = $db->prepare(
                'INSERT INTO player_inventory
                    (player_id, ingredient_type, amount)
                 VALUES (:player_id, :ingredient_type, 0)'
            );

            for ($ingredientType = 0; $ingredientType < 5; $ingredientType++) {
                $inventory->execute([
                    'player_id' => $playerId,
                    'ingredient_type' => $ingredientType
                ]);
            }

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
