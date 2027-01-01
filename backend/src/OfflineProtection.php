<?php

declare(strict_types=1);

final class OfflineProtection
{
    // Read without starting batches or completing timers. The player lock is held.
    public static function conditions(PDO $db, int $playerId): array
    {
        $buildings = $db->prepare('SELECT building_key, current_level, repair_status, repair_ends_at, upgrade_ends_at
            FROM player_buildings WHERE player_id = ? ORDER BY building_key');
        $buildings->execute([$playerId]);
        $production = $db->prepare('SELECT garden_key, current_level FROM garden_productions WHERE player_id = ?');
        $production->execute([$playerId]);

        return ResortState::snapshot($db, $playerId) + [
            'buildings' => $buildings->fetchAll(),
            'production_levels' => $production->fetchAll(PDO::FETCH_KEY_PAIR),
        ];
    }

    private static function verifyConditions(array $before, array $after, int $repairs, int $upgrades): void
    {
        // Remaining time changes naturally. The original expiry and daily usage must not.
        foreach (['building_key', 'used_day', 'ends_at'] as $field) {
            if (array_column($before['service_boosts'], $field) !== array_column($after['service_boosts'], $field)) {
                throw new RuntimeException('Unexpected offline service boost change');
            }
        }

        $current = array_column($after['buildings'], null, 'building_key');
        if (count($current) !== count($before['buildings'])) {
            throw new RuntimeException('Building count changed offline');
        }

        $completedUpgradeKeys = [];
        foreach ($before['buildings'] as $original) {
            $key = $original['building_key'];
            $building = $current[$key] ?? null;
            if (!$building) throw new RuntimeException('Missing building on return');

            // Only already scheduled work can change a building during resume.
            if ($original['repair_status'] === 'in_progress' &&
                $original['repair_ends_at'] !== null &&
                $building['repair_status'] === 'completed') {
                $original['repair_status'] = 'completed';
                $original['repair_ends_at'] = null;
                --$repairs;
            }

            if ($original['upgrade_ends_at'] !== null && $building['upgrade_ends_at'] === null) {
                ++$original['current_level'];
                $original['upgrade_ends_at'] = null;
                $completedUpgradeKeys[$key] = true;
                --$upgrades;
            }

            foreach ($original as $field => $value) {
                if ($building[$field] !== $value) {
                    throw new RuntimeException("Unexpected offline building change to $field");
                }
            }
        }

        if ($repairs !== 0 || $upgrades !== 0) {
            throw new RuntimeException('Offline completion count mismatch');
        }

        $levels = array_column($after['productions'], 'current_level', 'building_key');
        foreach ($before['production_levels'] as $key => $level) {
            $expected = (int) $level + (isset($completedUpgradeKeys[$key]) ? 1 : 0);

            if (!isset($levels[$key]) || (int) $levels[$key] !== $expected) {
                throw new RuntimeException('Unexpected offline production level change');
            }
        }
    }

    // Called before committing a resume. Reject changes outside the reward budget.
    public static function verify(array $before, array $after, array $limits, int $repairs, int $upgrades): void
    {
        self::verifyConditions($before, $after, $repairs, $upgrades);

        foreach (['workers', 'unlocked_areas', 'save_id', 'gems', 'resources', 'current_day',
            'last_completed_wave', 'resort_rating', 'guest_satisfaction'] as $field) {
            if ($before[$field] !== $after[$field]) {
                throw new RuntimeException("Unexpected offline change to $field");
            }
        }

        if (!$repairs && !$upgrades) {
            foreach (['resort_level', 'current_xp', 'total_xp'] as $field) {
                if ($before[$field] !== $after[$field]) {
                    throw new RuntimeException("Offline XP change without a completed building");
                }
            }
        }

        $leveled = $after['resort_level'] > $before['resort_level'];
        if ($after['resort_level'] < $before['resort_level'] ||
            $after['total_xp'] < $before['total_xp'] ||
            (!$leveled && $after['current_xp'] < $before['current_xp'])) {
            throw new RuntimeException('Unexpected offline progression loss');
        }

        $reward = $after['offline'] ?? [];
        $coins = $reward['coins'] ?? 0;
        if ($coins < 0 || $coins > $limits['coin_limit'] || $after['coins'] !== $before['coins'] + $coins) {
            throw new RuntimeException('Offline wallet credit mismatch');
        }

        $expected = array_column($before['inventory'], 'amount', 'ingredient_type');
        $credits = [];
        foreach ($reward['ingredients'] ?? [] as $gain) {
            $type = $gain['ingredient_type'];
            $amount = $gain['amount'];
            $credits[$type] = ($credits[$type] ?? 0) + $amount;
            if (!isset($expected[$type]) || $amount <= 0 || $credits[$type] > ($limits['ingredient_limits'][$type] ?? 0)) {
                throw new RuntimeException('Invalid offline ingredient credit');
            }
            $expected[$type] += $amount;
        }

        if ($expected !== array_column($after['inventory'], 'amount', 'ingredient_type')) {
            throw new RuntimeException('Offline inventory credit mismatch');
        }
    }
}