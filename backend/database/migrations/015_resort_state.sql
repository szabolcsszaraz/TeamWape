CREATE TABLE IF NOT EXISTS player_workers (
    player_id BIGINT UNSIGNED NOT NULL,
    worker_key VARCHAR(32) NOT NULL,
    building_key VARCHAR(32) NOT NULL,
    performance_level TINYINT UNSIGNED NOT NULL DEFAULT 1 CHECK (performance_level BETWEEN 1 AND 5),
    PRIMARY KEY (player_id, worker_key),
    FOREIGN KEY (player_id) REFERENCES players(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS player_areas (
    player_id BIGINT UNSIGNED NOT NULL,
    area_key VARCHAR(32) NOT NULL,
    PRIMARY KEY (player_id, area_key),
    FOREIGN KEY (player_id) REFERENCES players(id) ON DELETE CASCADE
) ENGINE=InnoDB;

CREATE TABLE IF NOT EXISTS player_service_boosts (
    player_id BIGINT UNSIGNED NOT NULL,
    building_key VARCHAR(32) NOT NULL,
    used_day INT UNSIGNED NOT NULL,
    ends_at DATETIME(6) NOT NULL,
    PRIMARY KEY (player_id, building_key),
    FOREIGN KEY (player_id) REFERENCES players(id) ON DELETE CASCADE
) ENGINE=InnoDB;

INSERT IGNORE INTO player_workers (player_id, worker_key, building_key)
SELECT id, 'worker_01', 'hotel_01' FROM players
UNION ALL SELECT id, 'worker_02', 'beach_bar_01' FROM players
UNION ALL SELECT id, 'worker_03', 'restaurant_01' FROM players;

INSERT IGNORE INTO player_areas (player_id, area_key)
SELECT id, 'main_island' FROM players;
