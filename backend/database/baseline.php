<?php

declare(strict_types=1);

require_once __DIR__ . '/../src/Database.php';

if (PHP_SAPI !== 'cli') {
    exit(1);
}

if (!in_array('--confirm-baseline', $argv, true)) {
    fwrite(
        STDERR,
        "Usage: php baseline.php --confirm-baseline" . PHP_EOL
    );
    exit(1);
}

try {
    $db = Database::connect();

    $locked = (int) $db->query(
        "SELECT GET_LOCK('resort_empire_migrations', 30)"
    )->fetchColumn();

    if ($locked !== 1) {
        throw new RuntimeException('Cannot acquire migration lock');
    }

    try {
        $stmt = $db->query(
            'SELECT migration_name, checksum
             FROM schema_migrations'
        );

        $update = $db->prepare(
            'UPDATE schema_migrations
             SET checksum = :checksum
             WHERE migration_name = :name
               AND checksum IS NULL'
        );

        foreach ($stmt->fetchAll() as $row) {
            $name = $row['migration_name'];

            if ($row['checksum'] !== null) {
                echo "[SKIP] $name" . PHP_EOL;
                continue;
            }

            $file = __DIR__ . '/migrations/' . $name;

            if (!is_file($file)) {
                throw new RuntimeException(
                    "Migration file missing: $name"
                );
            }

            $checksum = hash_file('sha256', $file);

            if ($checksum === false) {
                throw new RuntimeException(
                    "Cannot calculate checksum: $name"
                );
            }

            $update->execute([
                'name' => $name,
                'checksum' => $checksum
            ]);

            echo "[BASELINE] $name" . PHP_EOL;
        }

        echo "Baseline completed successfully!" . PHP_EOL;

    } finally {
        $db->query(
            "SELECT RELEASE_LOCK('resort_empire_migrations')"
        );
    }

} catch (Throwable $e) {
    fwrite(
        STDERR,
        "Baseline failed: " . $e->getMessage() . PHP_EOL
    );
    exit(1);
}
