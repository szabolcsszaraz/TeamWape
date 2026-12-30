-- Only new and explicitly reset saves start with these services in ruins.
-- Existing player_buildings rows, levels, workers and timers stay intact.
UPDATE building_definitions
SET initial_repair_status = 'not_started',
    repair_cost = 0,
    repair_required_resort_level = 1,
    repair_required_completed_waves = 0
WHERE building_key IN ('hotel_01', 'beach_bar_01', 'restaurant_01');
