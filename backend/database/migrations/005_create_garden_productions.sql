CREATE TABLE IF NOT EXISTS garden_productions (
    id BIGINT UNSIGNED AUTO_INCREMENT PRIMARY KEY,

    player_id BIGINT UNSIGNED NOT NULL,
    garden_key VARCHAR(100) NOT NULL,

    current_level INT UNSIGNED NOT NULL DEFAULT 1,

    ingredient_type INT UNSIGNED NULL,
    production_status VARCHAR(20) NOT NULL DEFAULT 'idle',

    production_ends_at DATETIME(6) NULL,

    updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
        ON UPDATE CURRENT_TIMESTAMP,

    CONSTRAINT fk_garden_player
        FOREIGN KEY (player_id)
        REFERENCES players(id)
        ON DELETE CASCADE,

    UNIQUE KEY uq_player_garden (player_id, garden_key)
) ENGINE=InnoDB
  DEFAULT CHARSET=utf8mb4
  COLLATE=utf8mb4_unicode_ci;
