ALTER TABLE building_definitions
    ADD COLUMN IF NOT EXISTS repair_resource_cost INT UNSIGNED NOT NULL DEFAULT 0
    AFTER repair_cost;

ALTER TABLE building_levels
    ADD COLUMN IF NOT EXISTS resource_cost INT UNSIGNED NOT NULL DEFAULT 0
    AFTER cost;

CREATE TABLE IF NOT EXISTS worker_upgrade_costs (
    id TINYINT UNSIGNED NOT NULL,
    coin_cost INT UNSIGNED NOT NULL DEFAULT 100,
    resource_cost INT UNSIGNED NOT NULL DEFAULT 0,

    PRIMARY KEY (id),
    CONSTRAINT chk_worker_upgrade_costs_single_row CHECK (id = 1)
) ENGINE=InnoDB;

INSERT INTO worker_upgrade_costs (id, coin_cost, resource_cost)
VALUES (1, 100, 0)
ON DUPLICATE KEY UPDATE id = VALUES(id);