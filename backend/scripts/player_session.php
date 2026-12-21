<?php

declare(strict_types=1);

require_once __DIR__ . '/../src/Database.php';
require_once __DIR__ . '/../src/ApiAuthentication.php';
require_once __DIR__ . '/../src/PlayerInitialization.php';

if (PHP_SAPI !== 'cli') {
    exit(1);
}

$action = $argv[1] ?? '';
if ($action === 'create' && $argc === 2) {
    echo PlayerInitialization::create(Database::connect()), PHP_EOL;
    exit;
}
$id = filter_var($argv[2] ?? null, FILTER_VALIDATE_INT, ['options' => ['min_range' => 1]]);
if ($argc !== 3 || !$id || !in_array($action, ['issue', 'revoke'], true)) {
    fwrite(STDERR, "Usage: php scripts/player_session.php create | issue ID | revoke ID\n");
    exit(1);
}

$db = Database::connect();
if ($action === 'revoke') {
    ApiAuthentication::revoke($db, $id);
} else {
    echo ApiAuthentication::issue($db, $id), PHP_EOL;
}
