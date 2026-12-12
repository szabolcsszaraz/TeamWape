<?php

declare(strict_types=1);

require_once __DIR__ . '/BuildingCatalog.php';
require_once __DIR__ . '/ResortProgression.php';

final class BuildingProgression
{
    public static function completeFinishedUpgrades(PDO $db, int $playerId): int
    {
        $db->beginTransaction();

        try {
            self::lockPlayer($db, $playerId);
            self::lockProgress($db, $playerId);

            $stmt = $db->prepare(
                'UPDATE player_buildings
                 SET current_level = current_level + 1,
                     upgrade_ends_at = NULL
                 WHERE player_id = :id
                   AND upgrade_ends_at <= UTC_TIMESTAMP(6)'
            );
            $stmt->execute(['id' => $playerId]);

            $completed = $stmt->rowCount();
            $db->commit();

            return $completed;
        } catch (Throwable $e) {
            if ($db->inTransaction()) {
                $db->rollBack();
            }
            throw $e;
        }
    }

    private static function rules(PDO $db, string $buildingKey): array
    {
        $config = BuildingCatalog::all($db);

        if (!isset($config[$buildingKey])) {
            throw new InvalidArgumentException('Unknown building');
        }

        if (!isset($config[$buildingKey]['repair'])) {
            throw new DomainException(
                'Building repair is not configured'
            );
        }

        $rules = $config[$buildingKey]['repair'];

        $required = [
            'cost',
            'duration_seconds',
            'xp_reward',
            'required_resort_level',
            'required_completed_waves',
            'seconds_per_gem',
        ];

        foreach ($required as $field) {
            if (
                !isset($rules[$field]) ||
                !is_int($rules[$field]) ||
                $rules[$field] < 0
            ) {
                throw new RuntimeException(
                    'Invalid repair configuration: ' . $field
                );
            }
        }

        if (
            $rules['required_resort_level'] < 1 ||
            $rules['seconds_per_gem'] < 1
        ) {
            throw new RuntimeException(
                'Invalid repair requirements'
            );
        }

        return $rules;
    }

    private static function lockPlayer(
        PDO $db,
        int $playerId
    ): array {
        $stmt = $db->prepare(
            'SELECT coins, gems
             FROM players
             WHERE id = :id
             FOR UPDATE'
        );

        $stmt->execute(['id' => $playerId]);

        $player = $stmt->fetch(PDO::FETCH_ASSOC);

        if (!$player) {
            throw new DomainException('Player not found');
        }

        return $player;
    }

    private static function lockProgress(
        PDO $db,
        int $playerId
    ): array {
        $stmt = $db->prepare(
            'SELECT resort_level, current_xp, total_xp
             FROM player_progress
             WHERE player_id = :id
             FOR UPDATE'
        );

        $stmt->execute(['id' => $playerId]);

        $progress = $stmt->fetch(PDO::FETCH_ASSOC);

        if (!$progress) {
            throw new DomainException(
                'Player progression not found'
            );
        }

        return $progress;
    }

    private static function lockBuilding(
        PDO $db,
        int $playerId,
        string $buildingKey
    ): array {
        $stmt = $db->prepare(
            'SELECT
                id,
                current_level,
                repair_status,
                repair_ends_at,
                upgrade_ends_at,
                TIMESTAMPDIFF(
                    MICROSECOND,
                    UTC_TIMESTAMP(6),
                    repair_ends_at
                ) AS remaining_microseconds
             FROM player_buildings
             WHERE player_id = :id
               AND building_key = :building_key
             FOR UPDATE'
        );

        $stmt->execute([
            'id' => $playerId,
            'building_key' => $buildingKey,
        ]);

        $building = $stmt->fetch(PDO::FETCH_ASSOC);

        if (!$building) {
            throw new DomainException('Building not found');
        }

        return $building;
    }

    private static function awardXP(
        PDO $db,
        int $playerId,
        array $progress,
        int $xp
    ): array {
        $result = ResortProgression::calculateAfterReward(
            (int) $progress['resort_level'],
            (int) $progress['current_xp'],
            (int) $progress['total_xp'],
            $xp
        );

        $stmt = $db->prepare(
            'UPDATE player_progress
             SET resort_level = :level,
                 current_xp = :xp,
                 total_xp = :total
             WHERE player_id = :id'
        );

        $stmt->execute([
            'level' => $result['resort_level'],
            'xp' => $result['current_xp'],
            'total' => $result['total_xp'],
            'id' => $playerId,
        ]);

        return $result;
    }

    public static function startRepair(
        PDO $db,
        int $playerId,
        string $buildingKey
    ): array {
        // Load catalog rules before starting the transaction.
        $rules = self::rules($db, $buildingKey);

        $db->beginTransaction();

        try {
            $player = self::lockPlayer($db, $playerId);
            $progress = self::lockProgress($db, $playerId);
            $building = self::lockBuilding(
                $db,
                $playerId,
                $buildingKey
            );

            if (
                $building['repair_status'] !== 'not_started' ||
                $building['repair_ends_at'] !== null
            ) {
                throw new DomainException(
                    'Building repair unavailable'
                );
            }

            if ($building['upgrade_ends_at'] !== null) {
                throw new DomainException(
                    'Building upgrade already in progress'
                );
            }

            if (
                (int) $progress['resort_level'] <
                $rules['required_resort_level']
            ) {
                throw new DomainException(
                    'Resort level requirement not met'
                );
            }

            // Wave progression is not server-verified yet.
            // Do not allow the client to bypass this requirement.
            if ($rules['required_completed_waves'] > 0) {
                throw new DomainException(
                    'Wave requirement is not yet server-verifiable'
                );
            }

            if ((int) $player['coins'] < $rules['cost']) {
                throw new DomainException('Not enough coins');
            }

            $stmt = $db->prepare(
                'UPDATE players
                 SET coins = coins - :cost
                 WHERE id = :id'
            );

            $stmt->execute([
                'cost' => $rules['cost'],
                'id' => $playerId,
            ]);

            $stmt = $db->prepare(
                "UPDATE player_buildings
                 SET repair_status = 'in_progress',
                     repair_ends_at = DATE_ADD(
                         UTC_TIMESTAMP(6),
                         INTERVAL :duration SECOND
                     )
                 WHERE id = :id"
            );

            $stmt->bindValue(
                ':duration',
                $rules['duration_seconds'],
                PDO::PARAM_INT
            );

            $stmt->bindValue(
                ':id',
                (int) $building['id'],
                PDO::PARAM_INT
            );

            $stmt->execute();

            $db->commit();

            return [
                'status' => 'ok',
                'building_key' => $buildingKey,
                'coins_remaining' =>
                    (int) $player['coins'] - $rules['cost'],
                'duration_seconds' =>
                    $rules['duration_seconds'],
            ];

        } catch (Throwable $e) {
            if ($db->inTransaction()) {
                $db->rollBack();
            }

            throw $e;
        }
    }

    public static function skipRepairWithGems(
        PDO $db,
        int $playerId,
        string $buildingKey
    ): array {
        $rules = self::rules($db, $buildingKey);

        $db->beginTransaction();

        try {
            $player = self::lockPlayer($db, $playerId);
            $progress = self::lockProgress($db, $playerId);
            $building = self::lockBuilding(
                $db,
                $playerId,
                $buildingKey
            );

            if (
                $building['repair_status'] !== 'in_progress' ||
                $building['repair_ends_at'] === null
            ) {
                throw new DomainException(
                    'No building repair in progress'
                );
            }

            $remaining = (int) $building[
                'remaining_microseconds'
            ];

            if ($remaining <= 0) {
                throw new DomainException(
                    'Repair already finished, refresh player data'
                );
            }

            $microsecondsPerGem =
                $rules['seconds_per_gem'] * 1000000;

            $gemCost = intdiv(
                $remaining,
                $microsecondsPerGem
            );

            if ($remaining % $microsecondsPerGem !== 0) {
                $gemCost++;
            }

            if ((int) $player['gems'] < $gemCost) {
                throw new DomainException('Not enough gems');
            }

            $stmt = $db->prepare(
                'UPDATE players
                 SET gems = gems - :cost
                 WHERE id = :id'
            );

            $stmt->execute([
                'cost' => $gemCost,
                'id' => $playerId,
            ]);

            $stmt = $db->prepare(
                "UPDATE player_buildings
                 SET repair_status = 'completed',
                     repair_ends_at = NULL
                 WHERE id = :id"
            );

            $stmt->execute([
                'id' => $building['id'],
            ]);

            $newProgress = self::awardXP(
                $db,
                $playerId,
                $progress,
                $rules['xp_reward']
            );

            $db->commit();

            return array_merge([
                'status' => 'ok',
                'building_key' => $buildingKey,
                'gems_spent' => $gemCost,
                'gems_remaining' =>
                    (int) $player['gems'] - $gemCost,
                'xp_reward' => $rules['xp_reward'],
            ], $newProgress);

        } catch (Throwable $e) {
            if ($db->inTransaction()) {
                $db->rollBack();
            }

            throw $e;
        }
    }

    public static function completeFinishedRepairs(
        PDO $db,
        int $playerId
    ): int {
        $config = BuildingCatalog::all($db);

        $db->beginTransaction();

        try {
            self::lockPlayer($db, $playerId);

            $progress = self::lockProgress($db, $playerId);

            $stmt = $db->prepare(
                "SELECT id, building_key
                 FROM player_buildings
                 WHERE player_id = :id
                   AND repair_status = 'in_progress'
                   AND repair_ends_at IS NOT NULL
                   AND repair_ends_at <= UTC_TIMESTAMP(6)
                 ORDER BY id
                 FOR UPDATE"
            );

            $stmt->execute(['id' => $playerId]);

            $buildings = $stmt->fetchAll(PDO::FETCH_ASSOC);

            $level = (int) $progress['resort_level'];
            $currentXP = (int) $progress['current_xp'];
            $totalXP = (int) $progress['total_xp'];

            $updateBuilding = $db->prepare(
                "UPDATE player_buildings
                 SET repair_status = 'completed',
                     repair_ends_at = NULL
                 WHERE id = :id"
            );

            foreach ($buildings as $building) {
                $key = $building['building_key'];

                $reward = $config[$key]['repair'][
                    'xp_reward'
                ] ?? null;

                if (!is_int($reward) || $reward < 0) {
                    throw new RuntimeException(
                        'Missing repair XP configuration'
                    );
                }

                $result = ResortProgression::calculateAfterReward(
                    $level,
                    $currentXP,
                    $totalXP,
                    $reward
                );

                $level = $result['resort_level'];
                $currentXP = $result['current_xp'];
                $totalXP = $result['total_xp'];

                $updateBuilding->execute([
                    'id' => $building['id'],
                ]);
            }

            if (count($buildings) > 0) {
                $stmt = $db->prepare(
                    'UPDATE player_progress
                     SET resort_level = :level,
                         current_xp = :xp,
                         total_xp = :total
                     WHERE player_id = :id'
                );

                $stmt->execute([
                    'level' => $level,
                    'xp' => $currentXP,
                    'total' => $totalXP,
                    'id' => $playerId,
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
