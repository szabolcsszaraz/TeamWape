-- 008_create_building_catalog.sql
-- Shared building catalog for all developers.

CREATE TABLE IF NOT EXISTS building_definitions (
    building_key VARCHAR(100) NOT NULL,
    initial_repair_status VARCHAR(20)
        NOT NULL DEFAULT 'not_started',
    enabled TINYINT(1) NOT NULL DEFAULT 1,

    repair_cost INT UNSIGNED NULL,
    repair_duration_seconds INT UNSIGNED NULL,
    repair_xp_reward INT UNSIGNED NULL,
    repair_required_resort_level INT UNSIGNED NULL,
    repair_required_completed_waves INT UNSIGNED NULL,
    repair_seconds_per_gem INT UNSIGNED NULL,

    PRIMARY KEY (building_key)
) ENGINE=InnoDB
  DEFAULT CHARSET=utf8mb4
  COLLATE=utf8mb4_unicode_ci;

CREATE TABLE IF NOT EXISTS building_levels (
    building_key VARCHAR(100) NOT NULL,
    target_level INT UNSIGNED NOT NULL,

    cost INT UNSIGNED NOT NULL,
    duration_seconds INT UNSIGNED NOT NULL,
    xp_reward INT UNSIGNED NOT NULL,
    required_resort_level INT UNSIGNED NOT NULL,
    seconds_per_gem INT UNSIGNED NOT NULL,

    PRIMARY KEY (building_key, target_level),

    CONSTRAINT fk_building_levels_definition
        FOREIGN KEY (building_key)
        REFERENCES building_definitions(building_key)
        ON UPDATE CASCADE
        ON DELETE CASCADE
) ENGINE=InnoDB
  DEFAULT CHARSET=utf8mb4
  COLLATE=utf8mb4_unicode_ci;

-- Starting building definitions.
-- Existing entries are preserved.

INSERT INTO building_definitions (
    building_key,
    initial_repair_status,
    enabled
)
VALUES
    ('hotel_01', 'completed', 1),
    ('pool_01', 'not_started', 1),
    ('bungalow_01', 'not_started', 1)
ON DUPLICATE KEY UPDATE
    building_key = VALUES(building_key);

-- Existing Hotel Level 2 configuration.

INSERT INTO building_levels (
    building_key,
    target_level,
    cost,
    duration_seconds,
    xp_reward,
    required_resort_level,
    seconds_per_gem
)
VALUES (
    'hotel_01',
    2,
    1000,
    50,
    500,
    3,
    10
)
ON DUPLICATE KEY UPDATE
    building_key = VALUES(building_key);
