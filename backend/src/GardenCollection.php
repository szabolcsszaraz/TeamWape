<?php

declare(strict_types=1);

final class GardenCollection
{
    public static function collect(
        PDO $db,
        int $playerId,
        string $gardenKey
    ): bool {
        $db->beginTransaction();

        try {
            $stmt = $db->prepare(
                'SELECT ingredient_type, production_amount
                 FROM garden_productions
                 WHERE player_id = :player_id
                   AND garden_key = :garden_key
                   AND production_status = :status
                 FOR UPDATE'
            );

            $stmt->execute([
                'player_id' => $playerId,
                'garden_key' => $gardenKey,
                'status' => 'ready'
            ]);

            $production = $stmt->fetch();

            if (!$production) {
                $db->rollBack();
                return false;
            }

            $ingredientType = (int) $production['ingredient_type'];
            $amount = (int) $production['production_amount'];

            if ($amount <= 0) {
                $db->rollBack();
                return false;
            }

            $inventory = $db->prepare(
                'INSERT INTO player_inventory
                    (player_id, ingredient_type, amount)
                 VALUES
                    (:player_id, :ingredient_type, :amount)
                 ON DUPLICATE KEY UPDATE
                    amount = amount + VALUES(amount)'
            );

            $inventory->execute([
                'player_id' => $playerId,
                'ingredient_type' => $ingredientType,
                'amount' => $amount
            ]);

            $update = $db->prepare(
                "UPDATE garden_productions
                 SET production_status = 'idle',
                     ingredient_type = NULL,
                     production_amount = 0,
                     production_ends_at = NULL
                 WHERE player_id = :player_id
                   AND garden_key = :garden_key"
            );

            $update->execute([
                'player_id' => $playerId,
                'garden_key' => $gardenKey
            ]);

            $db->commit();

            return true;
        } catch (Throwable $e) {
            if ($db->inTransaction()) {
                $db->rollBack();
            }

            throw $e;
        }
    }
}
