<?php

declare(strict_types=1);

final class ResortProgression
{
    private const MAX_XP = 2147483647;
    private const BASE_XP_REQUIRED = 100;
    private const XP_INCREASE_PER_LEVEL = 50;

    public static function getRequiredXPForLevel(int $level): int
    {
        $level = max(1, $level);

        return min(
            self::MAX_XP,
            self::BASE_XP_REQUIRED
                + ($level - 1) * self::XP_INCREASE_PER_LEVEL
        );
    }

    public static function calculateAfterReward(
        int $level,
        int $currentXP,
        int $totalXP,
        int $reward
    ): array {
        if (
            $level < 1 ||
            $currentXP < 0 ||
            $totalXP < 0 ||
            $reward < 0
        ) {
            throw new InvalidArgumentException(
                'Invalid progression values'
            );
        }

        $level = min($level, self::MAX_XP);

        $currentXP = min(
            self::MAX_XP,
            min($currentXP, self::MAX_XP) + min($reward, self::MAX_XP)
        );

        $totalXP = min(
            self::MAX_XP,
            min($totalXP, self::MAX_XP) + min($reward, self::MAX_XP)
        );

        while (
            $level < self::MAX_XP &&
            $currentXP >= self::getRequiredXPForLevel($level)
        ) {
            $currentXP -= self::getRequiredXPForLevel($level);
            $level++;
        }

        return [
            'resort_level' => $level,
            'current_xp' => $currentXP,
            'total_xp' => $totalXP,
        ];
    }
}
