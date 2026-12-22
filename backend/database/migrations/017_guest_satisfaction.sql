ALTER TABLE player_progress ADD COLUMN guest_satisfaction DECIMAL(8,5) NOT NULL DEFAULT 0
    CHECK (guest_satisfaction BETWEEN 0 AND 100);
