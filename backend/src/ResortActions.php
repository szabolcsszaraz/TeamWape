<?php

declare(strict_types=1);

final class ResortActions
{
    // Only identifiers come from Unity. Prices and unlock rules are server-owned.
    public const FIELDS = [
        '/api/workers/upgrade' => ['worker_key'],
        '/api/workers/transfer' => ['worker_key', 'building_key'],
        '/api/areas/unlock' => ['area_key'],
        '/api/services/boost' => ['building_key'],
    ];

    public static function save(PDO $db, int $id, string $path, array $body): array
    {
        $keys = [];
        foreach (self::FIELDS[$path] as $field) {
            $value = $body[$field] ?? null;
            if (!is_string($value) || !preg_match('/^[a-z0-9_]{1,32}$/D', $value)) {
                throw new InvalidArgumentException('Invalid resort key');
            }
            $keys[] = $value;
        }

        return BuildingActionReceipt::execute($db, $id, $body['request_id'], $path, implode(':', $keys),
            static function () use ($db, $id, $path, $body) {
                match ($path) {
                    '/api/workers/upgrade' => self::upgrade($db, $id, $body['worker_key']),
                    '/api/workers/transfer' => self::transfer($db, $id, $body['worker_key'], $body['building_key']),
                    '/api/areas/unlock' => self::unlock($db, $id, $body['area_key']),
                    '/api/services/boost' => self::boost($db, $id, $body['building_key']),
                };

                return ['status' => 'ok'];
            });
    }

    private static function spendCoins(PDO $db, int $id, int $cost): void
    {
        $stmt = $db->prepare('UPDATE players SET coins = coins - ? WHERE id = ? AND coins >= ?');
        $stmt->execute([$cost, $id, $cost]);
        if (!$stmt->rowCount()) throw new DomainException('Insufficient coins');
    }

    private static function upgrade(PDO $db, int $id, string $worker): void
    {
        $stmt = $db->prepare(
            'SELECT performance_level FROM player_workers
             WHERE player_id = ? AND worker_key = ? FOR UPDATE'
        );
        $stmt->execute([$id, $worker]);
        $currentLevel = $stmt->fetchColumn();

        if ($currentLevel === false || (int) $currentLevel >= 5) {
            throw new DomainException('Worker unavailable or at maximum level');
        }

        $targetLevel = (int) $currentLevel + 1;

        $stmt = $db->prepare(
            'SELECT coin_cost, resource_cost FROM worker_upgrade_level_costs WHERE target_level = ?'
        );
        $stmt->execute([$targetLevel]);
        $cost = $stmt->fetch();

        if ($cost === false) {
            throw new RuntimeException('Worker upgrade price is missing');
        }

        $coinCost = (int) $cost['coin_cost'];
        $resourceCost = (int) $cost['resource_cost'];

        if ($coinCost > 0 || $resourceCost > 0) {
            $stmt = $db->prepare(
                'UPDATE players
                 SET coins = coins - ?, resources = resources - ?
                 WHERE id = ? AND coins >= ? AND resources >= ?'
            );
            $stmt->execute([$coinCost, $resourceCost, $id, $coinCost, $resourceCost]);

            if (!$stmt->rowCount()) {
                throw new DomainException('Insufficient coins or resources');
            }
        }

        $stmt = $db->prepare(
            'UPDATE player_workers SET performance_level = ?
             WHERE player_id = ? AND worker_key = ?'
        );
        $stmt->execute([$targetLevel, $id, $worker]);
    }

    private static function unlock(PDO $db, int $id, string $area): void
    {
        if ($area !== 'second_island') throw new InvalidArgumentException();
        $stmt = $db->prepare('INSERT INTO player_areas (player_id, area_key)
            SELECT player_id, ? FROM player_progress WHERE player_id = ?
            AND last_completed_wave >= 3 AND resort_level >= 2
            AND NOT EXISTS (SELECT 1 FROM player_areas WHERE player_id = ? AND area_key = ?)');
        $stmt->execute([$area, $id, $id, $area]);
        if (!$stmt->rowCount()) throw new DomainException('Area locked or already purchased');
        self::spendCoins($db, $id, 1500);
    }

    private static function staffing(PDO $db, int $id, string $building): int
    {
        if (in_array($building, ['hotel_01', 'pool_01', 'bungalow_01', 'beach_bar_01', 'restaurant_01'], true)) {
            $stmt = $db->prepare('SELECT repair_status FROM player_buildings WHERE player_id = ? AND building_key = ?');
            $stmt->execute([$id, $building]);
            if ($stmt->fetchColumn() !== 'completed') throw new DomainException('Building requires repair');
        } else {
            throw new InvalidArgumentException();
        }
        $stmt = $db->prepare('SELECT COUNT(*) FROM player_workers WHERE player_id = ? AND building_key = ?');
        $stmt->execute([$id, $building]);
        return (int) $stmt->fetchColumn();
    }

    private static function transfer(PDO $db, int $id, string $worker, string $building): void
    {
        if (self::staffing($db, $id, $building) >= 3) throw new DomainException('Building full');
        $stmt = $db->prepare('UPDATE player_workers SET building_key = ? WHERE player_id = ? AND worker_key = ?');
        $stmt->execute([$building, $id, $worker]);
        if (!$stmt->rowCount()) throw new DomainException('Worker unavailable or already assigned');
    }

    private static function boost(PDO $db, int $id, string $building): void
    {
        if (!self::staffing($db, $id, $building)) throw new DomainException('No workers assigned');
        $stmt = $db->prepare('SELECT current_day FROM player_progress WHERE player_id = ? FOR UPDATE');
        $stmt->execute([$id]);
        $day = (int) $stmt->fetchColumn();
        $stmt = $db->prepare('SELECT 1 FROM player_service_boosts WHERE player_id = ? AND building_key = ?
            AND (used_day >= ? OR ends_at > UTC_TIMESTAMP(6))');
        $stmt->execute([$id, $building, $day]);
        if ($day < 1 || $stmt->fetchColumn()) throw new DomainException('Boost unavailable');
        $seconds = $building === 'hotel_01' ? 10 : 30;
        $cost = intdiv($seconds, 10);
        $stmt = $db->prepare('UPDATE players SET gems = gems - ? WHERE id = ? AND gems >= ?');
        $stmt->execute([$cost, $id, $cost]);
        if (!$stmt->rowCount()) throw new DomainException('Insufficient gems');
        $db->prepare('INSERT INTO player_service_boosts (player_id, building_key, used_day, ends_at)
            VALUES (?, ?, ?, TIMESTAMPADD(SECOND, ?, UTC_TIMESTAMP(6)))
            ON DUPLICATE KEY UPDATE used_day = VALUES(used_day), ends_at = VALUES(ends_at)')
            ->execute([$id, $building, $day, $seconds]);
    }
}