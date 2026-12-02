CREATE TABLE IF NOT EXISTS player_inventory (
    player_id BIGINT UNSIGNED NOT NULL,
    ingredient_type INT UNSIGNED NOT NULL,
    amount INT UNSIGNED NOT NULL DEFAULT 0,

    updated_at DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP
        ON UPDATE CURRENT_TIMESTAMP,

    PRIMARY KEY (player_id, ingredient_type),

    CONSTRAINT fk_inventory_player
        FOREIGN KEY (player_id)
        REFERENCES players(id)
        ON DELETE CASCADE
) ENGINE=InnoDB
  DEFAULT CHARSET=utf8mb4
  COLLATE=utf8mb4_unicode_ci;
