<?php

declare(strict_types=1);

require_once __DIR__ . '/GardenCollection.php';

final class GardenProgression
{
    // Ingredient IDs follow Unity's IngredientType. Each recipe contains ID, seconds, yield and required level.
    private const RECIPES = [
        'garden_01' => [[0, 10, 3, 1], [1, 15, 2, 1], [3, 18, 2, 2]],
        'animal_01' => [[2, 20, 2, 1], [4, 24, 2, 2]],
    ];
    private const SPEEDS = [1 => 1.0, 2 => 1.25, 3 => 1.5];
    private const UPGRADE_COSTS = [1 => 150, 2 => 300];

    public static function snapshot(PDO $db, int $playerId): array
    {
        self::completeFinishedProductions($db, $playerId);

        $states = [];
        foreach (array_keys(self::RECIPES) as $key) {
            $row = self::loadOrStart($db, $playerId, $key);
            $level = (int) $row['current_level'];
            $ingredient = (int) $row['ingredient_type'];
            $recipes = array_column(self::recipes($key, $level), null, 0);
            $states[] = [
                'building_key' => $key,
                'current_level' => $level,
                'ingredient_type' => $ingredient,
                'production_amount' => (int) $row['production_amount'],
                'production_status' => $row['production_status'],
                'remaining_seconds' => max(0, (int) $row['remaining_microseconds']) / 1000000,
                'duration_seconds' => $recipes[$ingredient][1] / self::SPEEDS[$level],
                'speed_multiplier' => self::SPEEDS[$level],
                'can_upgrade' => isset(self::UPGRADE_COSTS[$level]),
                'next_upgrade_cost' => self::UPGRADE_COSTS[$level] ?? 0,
            ];
        }

        return $states;
    }

    public static function collect(PDO $db, int $playerId, string $key): array
    {
        $row = self::loadOrStart($db, $playerId, $key);
        self::completeFinishedProductions($db, $playerId);
        if (!GardenCollection::collect($db, $playerId, $key)) {
            throw new DomainException('Production is not ready to collect');
        }

        $level = (int) $row['current_level'];
        $recipes = self::recipes($key, $level);
        $index = array_search((int) $row['ingredient_type'], array_column($recipes, 0), true);
        $nextIndex = $index === false ? 0 : ($index + 1) % count($recipes);
        self::startBatch($db, $playerId, $key, $level, $recipes[$nextIndex]);

        return ['status' => 'ok'];
    }

    public static function upgrade(PDO $db, int $playerId, string $key): array
    {
        self::completeFinishedProductions($db, $playerId);
        $row = self::loadOrStart($db, $playerId, $key);
        $level = (int) $row['current_level'];
        $cost = self::UPGRADE_COSTS[$level] ?? null;
        if ($cost === null) {
            throw new DomainException('Production building is at maximum level');
        }

        $stmt = $db->prepare('UPDATE players SET coins = coins - :cost WHERE id = :id AND coins >= :minimum');
        $stmt->execute(['cost' => $cost, 'id' => $playerId, 'minimum' => $cost]);
        if ($stmt->rowCount() !== 1) {
            throw new DomainException('Not enough coins');
        }

        $remaining = max(0, (int) $row['remaining_microseconds']);
        $duration = (int) ceil($remaining * self::SPEEDS[$level] / self::SPEEDS[$level + 1]);
        $stmt = $db->prepare(
            "UPDATE garden_productions
             SET current_level = :level,
                 production_ends_at = CASE WHEN production_status = 'producing'
                     THEN DATE_ADD(UTC_TIMESTAMP(6), INTERVAL :duration MICROSECOND)
                     ELSE production_ends_at END
             WHERE player_id = :id AND garden_key = :key"
        );
        $stmt->bindValue(':level', $level + 1, PDO::PARAM_INT);
        $stmt->bindValue(':duration', $duration, PDO::PARAM_INT);
        $stmt->bindValue(':id', $playerId, PDO::PARAM_INT);
        $stmt->bindValue(':key', $key);
        $stmt->execute();

        return ['status' => 'ok'];
    }

    // The caller holds the player lock. Advance from the saved deadline, not
    // from login time, so partial cycles and the normal recipe order survive.
    public static function advanceOffline(
        PDO $db, int $playerId, int $elapsedUs, int $window, array $limits
    ): array {
        $limited = false;
        $stmt = $db->prepare(
            "SELECT garden_key, current_level, ingredient_type, production_amount,
                    TIMESTAMPDIFF(MICROSECOND, production_ends_at, UTC_TIMESTAMP(6)) AS overdue
             FROM garden_productions WHERE player_id = ? AND production_status IN ('ready', 'producing')
             AND production_ends_at <= UTC_TIMESTAMP(6) FOR UPDATE"
        );
        $stmt->execute([$playerId]);
        $gains = [];
        foreach ($stmt->fetchAll() as $row) {
            $key = $row['garden_key'];
            if (!isset(self::RECIPES[$key])) continue;
            $level = (int) $row['current_level'];
            $recipes = self::recipes($key, $level);
            $index = array_search((int) $row['ingredient_type'], array_column($recipes, 0), true);
            if ($index === false || $row['production_amount'] <= 0) continue;

            // A batch already ready at logout is counted once, never backdated.
            $remaining = $window - max(0, $elapsedUs - (int) $row['overdue']);
            if ($remaining < 0) continue;
            $amount = (int) $row['production_amount'];
            do {
                $type = $recipes[$index][0];
                $credit = min($amount, ($limits[$type] ?? 0) - ($gains[$type] ?? 0));
                if ($credit < $amount) $limited = true;
                if ($credit > 0) $gains[$type] = ($gains[$type] ?? 0) + $credit;
                $index = ($index + 1) % count($recipes);
                [, $seconds, $amount] = $recipes[$index];
                $remaining -= (int) ceil($seconds * 1000000 / self::SPEEDS[$level]);
            } while ($remaining >= 0);
            self::startBatch($db, $playerId, $key, $level, $recipes[$index], -$remaining);
        }

        $awards = [];
        $stock = $db->prepare('SELECT amount FROM player_inventory WHERE player_id = ? AND ingredient_type = ? FOR UPDATE');
        $add = $db->prepare('UPDATE player_inventory SET amount = amount + ? WHERE player_id = ? AND ingredient_type = ?');
        foreach ($gains as $type => $amount) {
            $stock->execute([$playerId, $type]);
            $current = $stock->fetchColumn();
            if ($current === false) throw new RuntimeException('Missing inventory slot');
            $credit = min($amount, 2147483647 - (int) $current);
            if ($credit < $amount) $limited = true;
            if ($credit <= 0) continue;
            $add->execute([$credit, $playerId, $type]);
            $awards[] = ['ingredient_type' => $type, 'amount' => $credit];
        }
        return ['ingredients' => $awards, 'limited' => $limited];
    }

    private static function loadOrStart(PDO $db, int $playerId, string $key): array
    {
        if (!isset(self::RECIPES[$key])) {
            throw new InvalidArgumentException('Unknown production building');
        }

        $stmt = $db->prepare(
            'SELECT current_level, ingredient_type, production_amount, production_status,
                    TIMESTAMPDIFF(MICROSECOND, UTC_TIMESTAMP(6), production_ends_at) AS remaining_microseconds
             FROM garden_productions WHERE player_id = :id AND garden_key = :key'
        );
        $params = ['id' => $playerId, 'key' => $key];
        $stmt->execute($params);
        $row = $stmt->fetch();

        $level = (int) ($row['current_level'] ?? 1);
        $recipes = self::recipes($key, $level);
        if (!$row || $row['production_status'] === 'idle' || $row['remaining_microseconds'] === null ||
            $row['ingredient_type'] === null || (int) $row['production_amount'] <= 0 ||
            !in_array((int) $row['ingredient_type'], array_column($recipes, 0), true)) {
            self::startBatch($db, $playerId, $key, $level, $recipes[0]);
            $stmt->execute($params);
            $row = $stmt->fetch();
        }

        return $row;
    }

    private static function recipes(string $key, int $level): array
    {
        return array_values(array_filter(self::RECIPES[$key], static fn(array $recipe) => $recipe[3] <= $level));
    }

    private static function startBatch(PDO $db, int $playerId, string $key, int $level, array $recipe, ?int $remainingUs = null): void
    {
        [$ingredient, $seconds, $amount] = $recipe;
        $stmt = $db->prepare(
            "INSERT INTO garden_productions
                (player_id, garden_key, current_level, ingredient_type, production_amount, production_status, production_ends_at)
             VALUES (:id, :key, :level, :ingredient, :amount, 'producing',
                     DATE_ADD(UTC_TIMESTAMP(6), INTERVAL :duration MICROSECOND))
             ON DUPLICATE KEY UPDATE ingredient_type = VALUES(ingredient_type),
                 production_amount = VALUES(production_amount), production_status = VALUES(production_status),
                 production_ends_at = VALUES(production_ends_at)"
        );
        $stmt->bindValue(':id', $playerId, PDO::PARAM_INT);
        $stmt->bindValue(':key', $key);
        $stmt->bindValue(':level', $level, PDO::PARAM_INT);
        $stmt->bindValue(':ingredient', $ingredient, PDO::PARAM_INT);
        $stmt->bindValue(':amount', $amount, PDO::PARAM_INT);
        $stmt->bindValue(':duration', $remainingUs ?? (int) ceil($seconds * 1000000 / self::SPEEDS[$level]), PDO::PARAM_INT);
        $stmt->execute();
    }

    private static function completeFinishedProductions(PDO $db, int $playerId): void
    {
        $stmt = $db->prepare(
            "UPDATE garden_productions
             SET production_status = 'ready'
             WHERE player_id = :id AND production_status = 'producing'
               AND production_ends_at <= UTC_TIMESTAMP(6)"
        );
        $stmt->execute(['id' => $playerId]);
    }
}
