CREATE TABLE IF NOT EXISTS player_wave_results (
    player_id BIGINT UNSIGNED NOT NULL,
    wave_number INT UNSIGNED NOT NULL,
    day_number INT UNSIGNED NOT NULL,
    completed_at DATETIME(6) NOT NULL DEFAULT CURRENT_TIMESTAMP(6),

    PRIMARY KEY (player_id, wave_number),

    CONSTRAINT fk_wave_result_player
        FOREIGN KEY (player_id)
        REFERENCES players(id)
        ON DELETE CASCADE
) ENGINE=InnoDB
  DEFAULT CHARSET=utf8mb4
  COLLATE=utf8mb4_unicode_ci;
