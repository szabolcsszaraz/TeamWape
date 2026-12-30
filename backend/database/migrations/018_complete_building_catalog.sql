-- Keep the starting services available to existing saves and their assigned workers.
INSERT INTO building_definitions
    (building_key, initial_repair_status, enabled, repair_cost, repair_duration_seconds,
     repair_xp_reward, repair_required_resort_level, repair_required_completed_waves, repair_seconds_per_gem)
VALUES
    ('beach_bar_01',  'completed', 1, 120, 30, 100, 1, 0, 10),
    ('restaurant_01', 'completed', 1, 200, 45, 150, 1, 0, 10),
    ('dock_01',       'completed', 1, 150, 30, 100, 1, 0, 10),
    ('garden_01',     'completed', 1,  75, 15,  50, 1, 0, 10),
    ('animal_01',     'completed', 1, 100, 20,  75, 1, 0, 10)
ON DUPLICATE KEY UPDATE building_key = VALUES(building_key);

UPDATE building_definitions
SET repair_cost = 250, repair_duration_seconds = 60, repair_xp_reward = 200,
    repair_required_resort_level = 1, repair_required_completed_waves = 0, repair_seconds_per_gem = 10
WHERE building_key = 'hotel_01' AND repair_cost IS NULL;

-- Hotel level 2 and the original pool and bungalow gates are preserved.
-- Production upgrades apply immediately and rescale the running batch.
INSERT INTO building_levels
    (building_key, target_level, cost, duration_seconds, xp_reward, required_resort_level, seconds_per_gem)
VALUES
    ('hotel_01',      3, 1800,  90, 700,  5, 10),
    ('hotel_01',      4, 2800, 150, 900,  7, 10),
    ('hotel_01',      5, 4000, 240,1200, 10, 10),
    ('pool_01',       2,  450,  35, 175,  2, 10),
    ('pool_01',       3,  900,  70, 350,  4, 10),
    ('bungalow_01',   2,  600,  40, 250,  3, 10),
    ('bungalow_01',   3, 1200,  80, 450,  5, 10),
    ('beach_bar_01',  2,  350,  30, 150,  2, 10),
    ('beach_bar_01',  3,  750,  60, 300,  4, 10),
    ('restaurant_01', 2,  500,  40, 200,  2, 10),
    ('restaurant_01', 3, 1000,  80, 400,  4, 10),
    ('dock_01',       2,  400,  30, 150,  2, 10),
    ('dock_01',       3,  800,  60, 300,  4, 10),
    ('garden_01',     2,  150,   0,   0,  1, 10),
    ('garden_01',     3,  300,   0,   0,  1, 10),
    ('animal_01',     2,  150,   0,   0,  1, 10),
    ('animal_01',     3,  300,   0,   0,  1, 10)
ON DUPLICATE KEY UPDATE building_key = VALUES(building_key);

INSERT INTO player_buildings (player_id, building_key, current_level, repair_status)
SELECT p.id, d.building_key, COALESCE(g.current_level, 1), d.initial_repair_status
FROM players p
CROSS JOIN building_definitions d
LEFT JOIN garden_productions g ON g.player_id = p.id AND g.garden_key = d.building_key
LEFT JOIN player_buildings b ON b.player_id = p.id AND b.building_key = d.building_key
WHERE d.enabled = 1 AND b.id IS NULL;
