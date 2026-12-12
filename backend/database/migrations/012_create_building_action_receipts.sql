CREATE TABLE IF NOT EXISTS building_action_receipts (
    player_id BIGINT UNSIGNED NOT NULL,
    request_id CHAR(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
    action_path VARCHAR(64) NOT NULL,
    building_key VARCHAR(100) NOT NULL,
    response_json JSON NOT NULL,

    PRIMARY KEY (player_id, request_id),

    CONSTRAINT fk_building_receipt_player
        FOREIGN KEY (player_id)
        REFERENCES players(id)
        ON DELETE CASCADE
) ENGINE=InnoDB
  DEFAULT CHARSET=utf8mb4
  COLLATE=utf8mb4_unicode_ci;
