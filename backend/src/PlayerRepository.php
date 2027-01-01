<?php

declare(strict_types=1);

require_once __DIR__ . '/ResortState.php';
require_once __DIR__ . '/BuildingProgression.php';
require_once __DIR__ . '/BuildingRepairProgression.php';
require_once __DIR__ . '/BuildingCatalog.php';
require_once __DIR__ . '/PlayerTransaction.php';
require_once __DIR__ . '/GardenProgression.php';
require_once __DIR__ . '/InventoryProgression.php';
require_once __DIR__ . '/OfflineProtection.php';

final class PlayerRepository
{
    public static function touch(PDO $db, int $playerId): void
    {
        $db->prepare('UPDATE player_progress SET last_active_at = UTC_TIMESTAMP(6) WHERE player_id = ?')
            ->execute([$playerId]);
    }

    // Called under the same player lock as purchases and wave completion.
    public static function advanceDay(PDO $db, int $playerId, int $day): array
    {
        $stmt = $db->prepare('UPDATE player_progress SET current_day = current_day + 1
                              WHERE player_id = ? AND current_day = ?');
        $stmt->execute([$playerId, $day]);
        if (!$stmt->rowCount()) throw new DomainException('Day is out of date');
        return ['status' => 'ok'];
    }

    public static function findById(PDO $db, int $playerId, ?int $awaySeconds = null): ?array
    {
        return PlayerTransaction::run($db, static fn() => self::readSnapshot($db, $playerId, $awaySeconds));
    }

    private static function balances(PDO $db, int $playerId): array
    {
        $stmt = $db->prepare(
            'SELECT p.id, p.coins, p.gems, p.resources,
                    pr.save_id, pr.resort_level, pr.current_xp, pr.total_xp, pr.current_day,
                    pr.last_completed_wave, pr.resort_rating, pr.guest_satisfaction
             FROM players p
             JOIN player_progress pr ON pr.player_id = p.id
             WHERE p.id = :id'
        );
        $stmt->execute(['id' => $playerId]);
        $player = $stmt->fetch();
        if (!$player) throw new RuntimeException('Player not found');

        $player['resort_rating'] = (float) $player['resort_rating'];
        $player['guest_satisfaction'] = (float) $player['guest_satisfaction'];

        return $player;
    }

    private static function inventory(PDO $db, int $playerId): array
    {
        $stmt = $db->prepare('SELECT ingredient_type, amount FROM player_inventory WHERE player_id=:id ORDER BY ingredient_type');
        $stmt->execute(['id' => $playerId]);

        return $stmt->fetchAll();
    }

    private static function readSnapshot(PDO $db, int $playerId, ?int $awaySeconds): ?array
    {
        $stmt = $db->prepare('SELECT id FROM players WHERE id=:id FOR UPDATE');
        $stmt->execute(['id' => $playerId]);
        if (!$stmt->fetch()) return null;

        $config = require __DIR__ . '/../config/offline.php';
        $elapsed = 0;
        if ($awaySeconds !== null) {
            $last = $db->prepare('SELECT TIMESTAMPDIFF(MICROSECOND, last_active_at, UTC_TIMESTAMP(6))
                                  FROM player_progress WHERE player_id = ? FOR UPDATE');
            $last->execute([$playerId]);
            $elapsed = max(0, min((int) $last->fetchColumn(), $awaySeconds * 1000000));
            $before = self::balances($db, $playerId);
            $before['inventory'] = self::inventory($db, $playerId);
            $before += OfflineProtection::conditions($db, $playerId);
        }

        self::touch($db, $playerId);
        $repairs = BuildingRepairProgression::completeFinishedRepairs($db, $playerId);

        $summary = null;
        if ($elapsed > 0 && $elapsed >= $config['min_seconds'] * 1000000) {
            $window = min($elapsed, $config['max_seconds'] * 1000000);
            $earned = intdiv($window, $config['seconds_per_coin'] * 1000000);
            $coins = max(0, min($earned, $config['coin_limit'], 2147483647 - (int) $before['coins']));
            if ($coins > 0) {
                $db->prepare('UPDATE players SET coins = coins + ? WHERE id = ?')->execute([$coins, $playerId]);
            }

            // Credit the saved production speed before applying due upgrades.
            $production = GardenProgression::advanceOffline(
                $db, $playerId, $elapsed, $window, $config['ingredient_limits']
            );

            $summary = [
                'seconds' => intdiv($elapsed, 1000000),
                'repairs' => $repairs,
                'coins' => $coins,
                'credited_seconds' => intdiv($window, 1000000),
                'limited' => $window < $elapsed || $coins < $earned || $production['limited'],
                'ingredients' => $production['ingredients'],
            ];
        }

        $upgrades = BuildingProgression::completeFinishedUpgrades($db, $playerId);
        if ($summary !== null) {
            $summary['upgrades'] = $upgrades;
        }

        $stmt = $db->prepare("SELECT building_key, current_level, repair_status, repair_ends_at, upgrade_ends_at, CASE WHEN repair_ends_at IS NULL THEN 0 ELSE GREATEST(0, CEILING(TIMESTAMPDIFF(MICROSECOND, UTC_TIMESTAMP(6), repair_ends_at)/1000000)) END AS repair_remaining_seconds, CASE WHEN upgrade_ends_at IS NULL THEN 0 ELSE GREATEST(0, CEILING(TIMESTAMPDIFF(MICROSECOND, UTC_TIMESTAMP(6), upgrade_ends_at)/1000000)) END AS upgrade_remaining_seconds FROM player_buildings WHERE player_id=:id ORDER BY building_key");
        $stmt->execute(['id' => $playerId]);
        $buildings = $stmt->fetchAll();
        $catalog = BuildingCatalog::all($db);

        foreach ($buildings as &$b) {
            $b['current_level'] = (int) $b['current_level'];
            $b['repair_remaining_seconds'] = (int) $b['repair_remaining_seconds'];
            $b['upgrade_remaining_seconds'] = (int) $b['upgrade_remaining_seconds'];
            $b['is_repairing'] = $b['repair_status'] === 'in_progress' && $b['repair_ends_at'] !== null;
            $b['is_upgrading'] = $b['upgrade_ends_at'] !== null;
            $definition = $catalog[$b['building_key']] ?? [];
            $b['repair_rules'] = $definition['repair'] ?? null;
            $b['next_upgrade_rules'] = $definition[$b['current_level'] + 1] ?? null;
        }
        unset($b);

        $player = ['buildings' => $buildings];
        $player['productions'] = GardenProgression::snapshot($db, $playerId);
        $player['conversion_rates'] = InventoryProgression::conversionRates();
        $player += self::balances($db, $playerId);
        if ($summary !== null) $player['offline'] = $summary;
        $player['inventory'] = self::inventory($db, $playerId);
        $player += ResortState::snapshot($db, $playerId);

        if ($awaySeconds !== null) {
            OfflineProtection::verify($before, $player, $config, $repairs, $upgrades);
        }

        foreach ($player['service_boosts'] as &$boost) unset($boost['ends_at']);
        unset($boost);

        return $player;
    }
}