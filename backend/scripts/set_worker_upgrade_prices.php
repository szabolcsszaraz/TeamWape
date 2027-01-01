<?php

declare(strict_types=1);

require_once __DIR__ . '/../src/Database.php';

if (PHP_SAPI !== 'cli') {
    exit(1);
}

if ($argc !== 9) {
    fwrite(STDERR, "Expected four Coin/Resources pairs for target levels 2 through 5.\n");
    exit(1);
}

$range = ['options' => ['min_range' => 0, 'max_range' => 2147483647]];
$prices = [];

foreach (array_slice($argv, 1) as $argument) {
    $price = filter_var($argument, FILTER_VALIDATE_INT, $range);

    if ($price === false) {
        fwrite(STDERR, "Every price must be an integer from 0 to 2147483647.\n");
        exit(1);
    }

    $prices[] = $price;
}

try {
    $db = Database::connect();
    $stmt = $db->prepare(
        'INSERT INTO worker_upgrade_level_costs (target_level, coin_cost, resource_cost)
         VALUES (2, ?, ?), (3, ?, ?), (4, ?, ?), (5, ?, ?)
         ON DUPLICATE KEY UPDATE
             coin_cost = VALUES(coin_cost),
             resource_cost = VALUES(resource_cost)'
    );
    $stmt->execute($prices);
} catch (Throwable $error) {
    fwrite(STDERR, "Unable to update worker prices. Check the database and migration 022.\n");
    exit(1);
}