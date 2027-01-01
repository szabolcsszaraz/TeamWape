<?php

declare(strict_types=1);

require_once __DIR__ . '/BuildingCatalog.php';
require_once __DIR__ . '/BuildingPayment.php';
require_once __DIR__ . '/GardenProgression.php';
require_once __DIR__ . '/PlayerTransaction.php';
require_once __DIR__ . '/ResortProgression.php';

final class BuildingProgression
{
    public static function startUpgrade(PDO $db, int $playerId, string $buildingKey): array
    {
        $definition = BuildingCatalog::one($db, $buildingKey);

        return PlayerTransaction::run($db, static function () use ($db, $playerId, $buildingKey, $definition) {
            [$player, $progress] = self::lockPlayerAndProgress($db, $playerId);
            $building = self::lockBuilding($db, $playerId, $buildingKey);
            $currentLevel = (int) $building['current_level'];
            $targetLevel = $currentLevel + 1;
            $rules = self::upgradeRules($definition, $targetLevel);

            if ($building['repair_status'] !== 'completed' || $building['repair_ends_at'] !== null) {
                throw new DomainException('Building must be repaired first');
            }
            if ($building['upgrade_ends_at'] !== null) {
                throw new DomainException('Building upgrade already in progress');
            }
            if ((int) $progress['resort_level'] < $rules['required_resort_level']) {
                throw new DomainException('Resort level requirement not met');
            }

            $balances = BuildingPayment::spend($db, $playerId, $player, $rules);

            if (GardenProgression::supports($buildingKey) && $rules['duration_seconds'] === 0) {
                self::finishBuilding($db, $playerId, $buildingKey, $building);

                return [
                    'status' => 'ok',
                    'building_key' => $buildingKey,
                    'current_level' => $targetLevel,
                    'target_level' => $targetLevel,
                    'duration_seconds' => 0,
                ] + $balances;
            }

            $stmt = $db->prepare(
                'UPDATE player_buildings
                 SET upgrade_ends_at = DATE_ADD(UTC_TIMESTAMP(6), INTERVAL :duration SECOND)
                 WHERE id = :id'
            );
            $stmt->bindValue(':duration', $rules['duration_seconds'], PDO::PARAM_INT);
            $stmt->bindValue(':id', (int) $building['id'], PDO::PARAM_INT);
            $stmt->execute();

            return [
                'status' => 'ok',
                'building_key' => $buildingKey,
                'current_level' => $currentLevel,
                'target_level' => $targetLevel,
                'duration_seconds' => $rules['duration_seconds'],
            ] + $balances;
        });
    }

    public static function skipUpgradeWithGems(PDO $db, int $playerId, string $buildingKey): array
    {
        $definition = BuildingCatalog::one($db, $buildingKey);

        return PlayerTransaction::run($db, static function () use ($db, $playerId, $buildingKey, $definition) {
            [$player, $progress] = self::lockPlayerAndProgress($db, $playerId);
            $building = self::lockBuilding($db, $playerId, $buildingKey);
            if ($building['upgrade_ends_at'] === null) {
                throw new DomainException('No building upgrade in progress');
            }

            $remaining = (int) $building['remaining_microseconds'];
            if ($remaining <= 0) {
                throw new DomainException('Upgrade already finished, refresh player data');
            }

            $targetLevel = (int) $building['current_level'] + 1;
            $rules = self::upgradeRules($definition, $targetLevel);
            $microsecondsPerGem = $rules['seconds_per_gem'] * 1000000;
            $cost = intdiv($remaining - 1, $microsecondsPerGem) + 1;

            if ((int) $player['gems'] < $cost) {
                throw new DomainException('Not enough gems');
            }

            $balance = (int) $player['gems'] - $cost;
            $stmt = $db->prepare('UPDATE players SET gems = :balance WHERE id = :id');
            $stmt->execute(['balance' => $balance, 'id' => $playerId]);

            self::finishBuilding($db, $playerId, $buildingKey, $building);
            $xp = GardenProgression::supports($buildingKey) ? 0 : $rules['xp_reward'];
            $progress = self::saveXP($db, $playerId, $progress, $xp);

            return array_merge([
                'status' => 'ok',
                'building_key' => $buildingKey,
                'current_level' => $targetLevel,
                'gems_spent' => $cost,
                'gems_remaining' => $balance,
                'xp_reward' => $xp,
            ], $progress);
        });
    }

    public static function completeFinishedUpgrades(PDO $db, int $playerId): int
    {
        return PlayerTransaction::run($db, static function () use ($db, $playerId) {
            [, $progress] = self::lockPlayerAndProgress($db, $playerId);
            $stmt = $db->prepare(
                'SELECT id, building_key, current_level
                 FROM player_buildings
                 WHERE player_id = :id AND upgrade_ends_at <= UTC_TIMESTAMP(6)
                 ORDER BY id
                 FOR UPDATE'
            );
            $stmt->execute(['id' => $playerId]);
            $buildings = $stmt->fetchAll();

            if ($buildings) {
                $catalog = BuildingCatalog::all($db);
                $xp = 0;

                foreach ($buildings as $building) {
                    $key = $building['building_key'];
                    $targetLevel = (int) $building['current_level'] + 1;

                    if (!GardenProgression::supports($key)) {
                        $xp += $catalog[$key][$targetLevel]['xp_reward'] ?? 0;
                    }

                    self::finishBuilding($db, $playerId, $key, $building);
                }

                self::saveXP($db, $playerId, $progress, $xp);
            }

            return count($buildings);
        });
    }

    private static function upgradeRules(array $definition, int $targetLevel): array
    {
        $rules = $definition[$targetLevel] ?? null;
        if ($rules === null) {
            throw new DomainException('Building upgrade is not configured');
        }
        if ($rules['required_resort_level'] < 1 || $rules['seconds_per_gem'] < 1) {
            throw new RuntimeException('Invalid upgrade requirements');
        }

        return $rules;
    }

    private static function lockPlayerAndProgress(PDO $db, int $playerId): array
    {
        $stmt = $db->prepare('SELECT coins, gems, resources FROM players WHERE id = :id FOR UPDATE');
        $stmt->execute(['id' => $playerId]);
        $player = $stmt->fetch();
        if (!$player) {
            throw new DomainException('Player not found');
        }

        $stmt = $db->prepare(
            'SELECT resort_level, current_xp, total_xp
             FROM player_progress WHERE player_id = :id FOR UPDATE'
        );
        $stmt->execute(['id' => $playerId]);
        $progress = $stmt->fetch();
        if (!$progress) {
            throw new DomainException('Player progression not found');
        }

        return [$player, $progress];
    }

    private static function lockBuilding(PDO $db, int $playerId, string $key): array
    {
        $stmt = $db->prepare(
            'SELECT id, current_level, repair_status, repair_ends_at, upgrade_ends_at,
                    TIMESTAMPDIFF(MICROSECOND, UTC_TIMESTAMP(6), upgrade_ends_at) AS remaining_microseconds
             FROM player_buildings
             WHERE player_id = :id AND building_key = :building_key FOR UPDATE'
        );
        $stmt->execute(['id' => $playerId, 'building_key' => $key]);
        $building = $stmt->fetch();

        if (!$building) {
            throw new DomainException('Building not found');
        }

        return $building;
    }

    private static function finishBuilding(PDO $db, int $playerId, string $key, array $building): void
    {
        if (GardenProgression::supports($key)) {
            GardenProgression::applyUpgrade($db, $playerId, $key, (int) $building['current_level']);
        }

        $stmt = $db->prepare(
            'UPDATE player_buildings
             SET current_level = current_level + 1, upgrade_ends_at = NULL
             WHERE id = :id'
        );
        $stmt->execute(['id' => (int) $building['id']]);
    }

    private static function saveXP(PDO $db, int $playerId, array $progress, int $xp): array
    {
        $updated = ResortProgression::calculateAfterReward(
            (int) $progress['resort_level'],
            (int) $progress['current_xp'],
            (int) $progress['total_xp'],
            $xp
        );

        $stmt = $db->prepare(
            'UPDATE player_progress
             SET resort_level = :resort_level, current_xp = :current_xp, total_xp = :total_xp
             WHERE player_id = :id'
        );
        $stmt->execute($updated + ['id' => $playerId]);

        return $updated;
    }
}