<?php

declare(strict_types=1);

final class ResortState
{
    public static function initialize(PDO $db, int $id): void
    {
        $db->prepare("INSERT INTO player_workers (player_id, worker_key, building_key) VALUES
            (?, 'worker_01', 'hotel_01'), (?, 'worker_02', 'beach_bar_01'), (?, 'worker_03', 'restaurant_01')")
            ->execute([$id, $id, $id]);
        $db->prepare("INSERT INTO player_areas VALUES (?, 'main_island')")->execute([$id]);
    }

    public static function snapshot(PDO $db, int $id): array
    {
        $workers = $db->prepare('SELECT worker_key, building_key, performance_level
            FROM player_workers WHERE player_id = ? ORDER BY worker_key');
        $workers->execute([$id]);
        $areas = $db->prepare('SELECT area_key FROM player_areas WHERE player_id = ? ORDER BY area_key');
        $areas->execute([$id]);
        $boosts = $db->prepare('SELECT building_key, used_day, ends_at,
            GREATEST(0, TIMESTAMPDIFF(MICROSECOND, UTC_TIMESTAMP(6), ends_at)) / 1000000 AS remaining_seconds
            FROM player_service_boosts WHERE player_id = ? ORDER BY building_key');
        $boosts->execute([$id]);
        $timers = $boosts->fetchAll();
        foreach ($timers as &$timer) {
            $timer['remaining_seconds'] = (float) $timer['remaining_seconds'];
        }
        return [
            'workers' => $workers->fetchAll(),
            'unlocked_areas' => $areas->fetchAll(PDO::FETCH_COLUMN),
            'service_boosts' => $timers,
        ];
    }
}
