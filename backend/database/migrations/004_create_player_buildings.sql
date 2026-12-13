CREATE TABLE IF NOT EXISTS player_buildings (
    id BIGINT UNSIGNED AUTO_INCREMENT PRIMARY KEY,

    player_id BIGINT UNSIGNED NOT NULL,
    building_key VARCHAR(100) NOT NULL,

    current_level INT UNSIGNED NOT NULL DEFAULT 0,

    repair_status VARCHAR(20) NOT NULL DEFAULT 'not_started',
    repair_ends_at DATETIME(6) NULL,

    upgrade_ends_at DATETIME(6) NULL,

    updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
        ON UPDATE CURRENT_TIMESTAMP,

    CONSTRAINT fk_buildings_player
        FOREIGN KEY (player_id)
        REFERENCES players(id)
        ON DELETE CASCADE,

    UNIQUE KEY uq_player_building (player_id, building_key)
) ENGINE=InnoDB
  DEFAULT CHARSET=utf8mb4
  COLLATE=utf8mb4_unicode_ci;
