<?php

declare(strict_types=1);

final class BuildingCatalog
{
    public static function all(PDO $db): array
    {
        $stmt = $db->query(
            'SELECT
                building_key,
                initial_repair_status,
                repair_cost,
                repair_duration_seconds,
                repair_xp_reward,
                repair_required_resort_level,
                repair_required_completed_waves,
                repair_seconds_per_gem
             FROM building_definitions
             WHERE enabled = 1
             ORDER BY building_key'
        );

        $definitions = $stmt->fetchAll(PDO::FETCH_ASSOC);
        $catalog = [];

        foreach ($definitions as $row) {
            $key = (string) $row['building_key'];

            $entry = [
                'initial_repair_status' =>
                    (string) $row['initial_repair_status'],
            ];

            if ($row['repair_cost'] !== null) {
                $requiredFields = [
                    'repair_duration_seconds',
                    'repair_xp_reward',
                    'repair_required_resort_level',
                    'repair_required_completed_waves',
                    'repair_seconds_per_gem',
                ];

                foreach ($requiredFields as $field) {
                    if ($row[$field] === null) {
                        throw new RuntimeException(
                            "Incomplete repair configuration: {$key}"
                        );
                    }
                }

                $entry['repair'] = [
                    'cost' =>
                        (int) $row['repair_cost'],

                    'duration_seconds' =>
                        (int) $row['repair_duration_seconds'],

                    'xp_reward' =>
                        (int) $row['repair_xp_reward'],

                    'required_resort_level' =>
                        (int) $row['repair_required_resort_level'],

                    'required_completed_waves' =>
                        (int) $row['repair_required_completed_waves'],

                    'seconds_per_gem' =>
                        (int) $row['repair_seconds_per_gem'],
                ];
            }

            $catalog[$key] = $entry;
        }

        $stmt = $db->query(
            'SELECT
                building_key,
                target_level,
                cost,
                duration_seconds,
                xp_reward,
                required_resort_level,
                seconds_per_gem
             FROM building_levels
             ORDER BY building_key, target_level'
        );

        $levels = $stmt->fetchAll(PDO::FETCH_ASSOC);

        foreach ($levels as $row) {
            $key = (string) $row['building_key'];

            if (!isset($catalog[$key])) {
                continue;
            }

            $level = (int) $row['target_level'];

            $catalog[$key][$level] = [
                'cost' =>
                    (int) $row['cost'],

                'duration_seconds' =>
                    (int) $row['duration_seconds'],

                'xp_reward' =>
                    (int) $row['xp_reward'],

                'required_resort_level' =>
                    (int) $row['required_resort_level'],

                'seconds_per_gem' =>
                    (int) $row['seconds_per_gem'],
            ];
        }

        return $catalog;
    }

    public static function one(
        PDO $db,
        string $buildingKey
    ): array {
        $catalog = self::all($db);

        if (!isset($catalog[$buildingKey])) {
            throw new InvalidArgumentException(
                'Unknown building'
            );
        }

        return $catalog[$buildingKey];
    }
}
