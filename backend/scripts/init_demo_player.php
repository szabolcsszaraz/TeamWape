<?php

declare(strict_types=1);

require_once __DIR__ . '/../src/Database.php';
require_once __DIR__ . '/../src/PlayerInitialization.php';

const DEMO_PLAYER_ID = 1;

$db = Database::connect();
$locked = (int) $db->query("SELECT GET_LOCK('resort_empire_demo_player', 30)")->fetchColumn();
if ($locked !== 1) {
    throw new RuntimeException('Could not lock demo player initialization');
}

try {
    $stmt = $db->prepare('SELECT id FROM players WHERE id = :id');
    $stmt->execute(['id' => DEMO_PLAYER_ID]);

    if ($stmt->fetchColumn() === false) {
        PlayerInitialization::create($db, DEMO_PLAYER_ID);
        echo "Demo player created.\n";
    } else {
        echo "Demo player already exists.\n";
    }
} finally {
    $db->query("SELECT RELEASE_LOCK('resort_empire_demo_player')");
}
