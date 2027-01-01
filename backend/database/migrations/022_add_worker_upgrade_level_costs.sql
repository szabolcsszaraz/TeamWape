CREATE TABLE IF NOT EXISTS worker_upgrade_level_costs (
    target_level TINYINT UNSIGNED NOT NULL,
    coin_cost INT UNSIGNED NOT NULL DEFAULT 100,
    resource_cost INT UNSIGNED NOT NULL DEFAULT 0,

    PRIMARY KEY (target_level),
    CONSTRAINT chk_worker_upgrade_target_level CHECK (target_level BETWEEN 2 AND 5)
) ENGINE=InnoDB;

INSERT INTO worker_upgrade_level_costs (target_level, coin_cost, resource_cost)
SELECT levels.target_level, costs.coin_cost, costs.resource_cost
FROM worker_upgrade_costs AS costs
CROSS JOIN (
    SELECT 2 AS target_level
    UNION ALL SELECT 3
    UNION ALL SELECT 4
    UNION ALL SELECT 5
) AS levels
WHERE costs.id = 1
ON DUPLICATE KEY UPDATE target_level = VALUES(target_level);