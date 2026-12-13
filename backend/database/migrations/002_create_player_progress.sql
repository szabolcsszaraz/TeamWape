CREATE TABLE IF NOT EXISTS player_progress (
    player_id BIGINT UNSIGNED PRIMARY KEY,

    resort_level INT UNSIGNED NOT NULL DEFAULT 1,
    current_xp INT UNSIGNED NOT NULL DEFAULT 0,
    total_xp BIGINT UNSIGNED NOT NULL DEFAULT 0,

    current_day INT UNSIGNED NOT NULL DEFAULT 1,
    day_phase VARCHAR(32) NOT NULL DEFAULT 'day',

    last_completed_wave INT UNSIGNED NOT NULL DEFAULT 0,
    last_rewarded_wave INT UNSIGNED NOT NULL DEFAULT 0,

    updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
        ON UPDATE CURRENT_TIMESTAMP,

    CONSTRAINT fk_progress_player
        FOREIGN KEY (player_id)
        REFERENCES players(id)
        ON DELETE CASCADE
) ENGINE=InnoDB
  DEFAULT CHARSET=utf8mb4
  COLLATE=utf8mb4_unicode_ci;
