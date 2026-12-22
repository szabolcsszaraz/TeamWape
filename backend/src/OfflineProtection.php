<?php

declare(strict_types=1);

final class OfflineProtection
{
    // Called before committing a resume. Reject the entire transaction if a timer
    // or production calculation changed anything outside its reward budget.
    public static function verify(array $before, array $after, array $limits, int $repairs, int $upgrades): void
    {
        foreach (['save_id', 'gems', 'resources', 'current_day', 'last_completed_wave',
                  'resort_rating', 'guest_satisfaction'] as $field) {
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
            if (!isset($expected[$type]) || $amount <= 0 ||
                $credits[$type] > ($limits['ingredient_limits'][$type] ?? 0)) {
                throw new RuntimeException('Invalid offline ingredient credit');
            }
            $expected[$type] += $amount;
        }
        if ($expected !== array_column($after['inventory'], 'amount', 'ingredient_type')) {
            throw new RuntimeException('Offline inventory credit mismatch');
        }
    }
}
