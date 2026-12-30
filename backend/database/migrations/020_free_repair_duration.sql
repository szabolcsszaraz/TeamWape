-- Only the free starter repairs change. Keep paid upgrades and active timers intact.
UPDATE building_definitions
SET repair_duration_seconds = 5
WHERE repair_cost = 0
  AND building_key IN ('hotel_01', 'beach_bar_01', 'restaurant_01');
