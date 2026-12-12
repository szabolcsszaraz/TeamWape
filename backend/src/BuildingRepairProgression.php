<?php

declare(strict_types=1);

require_once __DIR__ . '/ResortProgression.php';
require_once __DIR__ . '/BuildingCatalog.php';

final class BuildingRepairProgression
{
    private static function rules(PDO $db, string $buildingKey): array
    {
        $config = BuildingCatalog::all($db);
        if (!isset($config[$buildingKey])) {
            throw new InvalidArgumentException('Unknown building');
        }
        if (!isset($config[$buildingKey]['repair'])) {
            throw new DomainException('Building repair is not configured');
        }
        $rules = $config[$buildingKey]['repair'];
        foreach (['cost', 'duration_seconds', 'xp_reward', 'required_resort_level', 'required_completed_waves', 'seconds_per_gem'] as $name) {
            if (!isset($rules[$name]) || !is_int($rules[$name]) || $rules[$name] < 0) {
                throw new RuntimeException('Invalid repair configuration: ' . $name);
            }
        }
        if ($rules['required_resort_level'] < 1 || $rules['seconds_per_gem'] < 1) {
            throw new RuntimeException('Invalid repair requirements');
        }
        return $rules;
    }

    private static function lockPlayer(PDO $db, int $playerId): array
    {
        $stmt = $db->prepare('SELECT coins, gems FROM players WHERE id = :id FOR UPDATE');
        $stmt->execute(['id' => $playerId]);
        $player = $stmt->fetch();
        if (!$player) throw new DomainException('Player not found');
        return $player;
    }

    private static function lockProgress(PDO $db, int $playerId): array
    {
        $stmt = $db->prepare('SELECT resort_level, current_xp, total_xp FROM player_progress WHERE player_id = :id FOR UPDATE');
        $stmt->execute(['id' => $playerId]);
        $progress = $stmt->fetch();
        if (!$progress) throw new DomainException('Player progression not found');
        return $progress;
    }

    private static function lockBuilding(PDO $db, int $playerId, string $key): array
    {
        $stmt = $db->prepare('SELECT id, current_level, repair_status, repair_ends_at, upgrade_ends_at, TIMESTAMPDIFF(MICROSECOND, UTC_TIMESTAMP(6), repair_ends_at) AS remaining_microseconds FROM player_buildings WHERE player_id = :id AND building_key = :building_key FOR UPDATE');
        $stmt->execute(['id' => $playerId, 'building_key' => $key]);
        $building = $stmt->fetch();
        if (!$building) throw new DomainException('Building not found');
        return $building;
    }

    private static function awardXP(PDO $db, int $playerId, array $progress, int $xp): array
    {
        $new = ResortProgression::calculateAfterReward(
            (int) $progress['resort_level'], (int) $progress['current_xp'],
            (int) $progress['total_xp'], $xp
        );
        $stmt = $db->prepare('UPDATE player_progress SET resort_level=:level, current_xp=:xp, total_xp=:total WHERE player_id=:id');
        $stmt->execute(['level' => $new['resort_level'], 'xp' => $new['current_xp'], 'total' => $new['total_xp'], 'id' => $playerId]);
        return $new;
    }

    public static function startRepair(PDO $db, int $playerId, string $buildingKey): array
    {
        $rules = self::rules($db, $buildingKey);
        $db->beginTransaction();
        try {
            $player = self::lockPlayer($db, $playerId);
            $progress = self::lockProgress($db, $playerId);
            $building = self::lockBuilding($db, $playerId, $buildingKey);

            if ($building['repair_status'] !== 'not_started' || $building['repair_ends_at'] !== null) {
                throw new DomainException('Building repair unavailable');
            }
            if ($building['upgrade_ends_at'] !== null) {
                throw new DomainException('Building upgrade already in progress');
            }
            if ((int) $progress['resort_level'] < $rules['required_resort_level']) {
                throw new DomainException('Resort level requirement not met');
            }
            // Fail closed. The existing Unity wave result is NOT server-verified.
            if ($rules['required_completed_waves'] > 0) {
                throw new DomainException('Wave requirement is not yet server-verifiable');
            }
            if ((int) $player['coins'] < $rules['cost']) {
                throw new DomainException('Not enough coins');
            }
            $stmt = $db->prepare('UPDATE players SET coins=coins-:cost WHERE id=:id');
            $stmt->execute(['cost' => $rules['cost'], 'id' => $playerId]);
            $stmt = $db->prepare("UPDATE player_buildings SET repair_status='in_progress', repair_ends_at=DATE_ADD(UTC_TIMESTAMP(6), INTERVAL :duration SECOND) WHERE id=:id");
            $stmt->bindValue(':duration', $rules['duration_seconds'], PDO::PARAM_INT);
            $stmt->bindValue(':id', (int) $building['id'], PDO::PARAM_INT);
            $stmt->execute();
            $db->commit();
            return [
                'status' => 'ok', 'building_key' => $buildingKey,
                'coins_remaining' => (int) $player['coins'] - $rules['cost'],
                'duration_seconds' => $rules['duration_seconds']
            ];
        } catch (Throwable $e) {
            if ($db->inTransaction()) $db->rollBack();
            throw $e;
        }
    }

    public static function skipRepairWithGems(PDO $db, int $playerId, string $buildingKey): array
    {
        $rules = self::rules($db, $buildingKey);
        $db->beginTransaction();
        try {
            $player = self::lockPlayer($db, $playerId);
            $progress = self::lockProgress($db, $playerId);
            $building = self::lockBuilding($db, $playerId, $buildingKey);
            if ($building['repair_status'] !== 'in_progress' || $building['repair_ends_at'] === null) {
                throw new DomainException('No building repair in progress');
            }
            $remaining = (int) $building['remaining_microseconds'];
            if ($remaining <= 0) {
                throw new DomainException('Repair already finished, refresh player data');
            }
            $perGem = $rules['seconds_per_gem'] * 1000000;
            $gemCost = intdiv($remaining, $perGem) + ($remaining % $perGem === 0 ? 0 : 1);
            if ((int) $player['gems'] < $gemCost) {
                throw new DomainException('Not enough gems');
            }
            $stmt = $db->prepare('UPDATE players SET gems=gems-:cost WHERE id=:id');
            $stmt->execute(['cost' => $gemCost, 'id' => $playerId]);
            $stmt = $db->prepare("UPDATE player_buildings SET repair_status='completed', repair_ends_at=NULL WHERE id=:id");
            $stmt->execute(['id' => $building['id']]);
            $newProgress = self::awardXP($db, $playerId, $progress, $rules['xp_reward']);
            $db->commit();
            return array_merge([
                'status' => 'ok', 'building_key' => $buildingKey,
                'gems_spent' => $gemCost,
                'gems_remaining' => (int) $player['gems'] - $gemCost,
                'xp_reward' => $rules['xp_reward']
            ], $newProgress);
        } catch (Throwable $e) {
            if ($db->inTransaction()) $db->rollBack();
            throw $e;
        }
    }

    public static function completeFinishedRepairs(PDO $db, int $playerId): int
    {
        $config = BuildingCatalog::all($db);
        $db->beginTransaction();
        try {
            self::lockPlayer($db, $playerId);
            $progress = self::lockProgress($db, $playerId);
            $stmt = $db->prepare("SELECT id, building_key FROM player_buildings WHERE player_id=:id AND repair_status='in_progress' AND repair_ends_at IS NOT NULL AND repair_ends_at<=UTC_TIMESTAMP(6) ORDER BY id FOR UPDATE");
            $stmt->execute(['id' => $playerId]);
            $buildings = $stmt->fetchAll();
            $level = (int) $progress['resort_level'];
            $xp = (int) $progress['current_xp'];
            $total = (int) $progress['total_xp'];
            $stmt = $db->prepare("UPDATE player_buildings SET repair_status='completed', repair_ends_at=NULL WHERE id=:id");
            foreach ($buildings as $building) {
                $reward = $config[$building['building_key']]['repair']['xp_reward'] ?? null;
                if (!is_int($reward) || $reward < 0) {
                    throw new RuntimeException('Missing repair XP configuration');
                }
                $new = ResortProgression::calculateAfterReward($level, $xp, $total, $reward);
                $level = $new['resort_level'];
                $xp = $new['current_xp'];
                $total = $new['total_xp'];
                $stmt->execute(['id' => $building['id']]);
            }
            if ($buildings) {
                $stmt = $db->prepare('UPDATE player_progress SET resort_level=:level, current_xp=:xp, total_xp=:total WHERE player_id=:id');
                $stmt->execute(['level'=>$level,'xp'=>$xp,'total'=>$total,'id'=>$playerId]);
            }
            $db->commit();
            return count($buildings);
        } catch (Throwable $e) {
            if ($db->inTransaction()) $db->rollBack();
            throw $e;
        }
    }
}
