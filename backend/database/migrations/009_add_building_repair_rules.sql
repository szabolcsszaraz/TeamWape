-- 009_add_building_repair_rules.sql
-- Initial Pool and Bungalow repair balancing.

-- Pool: available after completed wave 3.

UPDATE building_definitions
SET
    repair_cost = 100,
    repair_duration_seconds = 30,
    repair_xp_reward = 100,
    repair_required_resort_level = 1,
    repair_required_completed_waves = 3,
    repair_seconds_per_gem = 10
WHERE building_key = 'pool_01'
  AND repair_cost IS NULL
  AND repair_duration_seconds IS NULL
  AND repair_xp_reward IS NULL
  AND repair_required_resort_level IS NULL
  AND repair_required_completed_waves IS NULL
  AND repair_seconds_per_gem IS NULL;

-- Bungalow: available after completed wave 6.

UPDATE building_definitions
SET
    repair_cost = 100,
    repair_duration_seconds = 30,
    repair_xp_reward = 100,
    repair_required_resort_level = 1,
    repair_required_completed_waves = 6,
    repair_seconds_per_gem = 10
WHERE building_key = 'bungalow_01'
  AND repair_cost IS NULL
  AND repair_duration_seconds IS NULL
  AND repair_xp_reward IS NULL
  AND repair_required_resort_level IS NULL
  AND repair_required_completed_waves IS NULL
  AND repair_seconds_per_gem IS NULL;

-- Initialize buildings for existing players.
-- Preserve any already existing building states.

INSERT INTO player_buildings (
    player_id,
    building_key,
    current_level,
    repair_status,
    repair_ends_at,
    upgrade_ends_at
)
SELECT
    p.id,
    d.building_key,
    1,
    d.initial_repair_status,
    NULL,
    NULL
FROM players p
CROSS JOIN building_definitions d
WHERE d.enabled = 1
  AND NOT EXISTS (
      SELECT 1
      FROM player_buildings pb
      WHERE pb.player_id = p.id
        AND pb.building_key
            COLLATE utf8mb4_unicode_ci
          = d.building_key
            COLLATE utf8mb4_unicode_ci
  );
