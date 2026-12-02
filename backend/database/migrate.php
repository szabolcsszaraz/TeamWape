<?php

declare(strict_types=1);

require_once __DIR__ . '/../src/Database.php';

try {
    $db = Database::connect();

    $files = glob(__DIR__ . '/migrations/*.sql');

    if ($files === false) {
        throw new RuntimeException('Cannot read migrations');
    }

    sort($files, SORT_STRING);

    // Create migration tracking table if missing
    $schema = file_get_contents(
        __DIR__ . '/create_migrations_table.sql'
    );

    if ($schema === false) {
        throw new RuntimeException('Cannot read migration schema');
    }

    $db->exec($schema);

    // Prevent concurrent migration executions
    $locked = (int) $db->query(
        "SELECT GET_LOCK('resort_empire_migrations', 30)"
    )->fetchColumn();

    if ($locked !== 1) {
        throw new RuntimeException('Cannot acquire migration lock');
    }

    try {
        $hasChecksum = static function (PDO $db): bool {
            $stmt = $db->query(
                "SHOW COLUMNS FROM schema_migrations LIKE 'checksum'"
            );

            return $stmt->fetch() !== false;
        };

        $checksumAvailable = $hasChecksum($db);

        $stmt = $db->query(
            'SELECT * FROM schema_migrations'
        );

        $executed = [];

        foreach ($stmt->fetchAll() as $row) {
            $executed[$row['migration_name']] = $row;
        }

        // Hashes of migrations executed during this run
        $newlyExecuted = [];

        foreach ($files as $file) {
            $name = basename($file);
            $sql = file_get_contents($file);

            if ($sql === false || trim($sql) === '') {
                throw new RuntimeException(
                    "Cannot read migration: $name"
                );
            }

            $checksum = hash('sha256', $sql);

            if (isset($executed[$name])) {
                $storedChecksum = $checksumAvailable
                    ? $executed[$name]['checksum']
                    : null;

                if (
                    $storedChecksum !== null &&
                    !hash_equals($storedChecksum, $checksum)
                ) {
                    throw new RuntimeException(
                        "Migration checksum mismatch: $name"
                    );
                }

                if ($storedChecksum === null) {
                    echo "[LEGACY] $name (checksum missing)"
                        . PHP_EOL;
                } else {
                    echo "[SKIP] $name" . PHP_EOL;
                }

                continue;
            }

            echo "[RUN] $name" . PHP_EOL;

            $db->exec($sql);

            // Migration 007 introduces the checksum column
            $checksumAvailable = $hasChecksum($db);

            if ($checksumAvailable) {
                $insert = $db->prepare(
                    'INSERT INTO schema_migrations
                        (migration_name, checksum)
                     VALUES (:name, :checksum)'
                );

                $insert->execute([
                    'name' => $name,
                    'checksum' => $checksum
                ]);
            } else {
                $insert = $db->prepare(
                    'INSERT INTO schema_migrations (migration_name)
                     VALUES (:name)'
                );

                $insert->execute([
                    'name' => $name
                ]);
            }

            $newlyExecuted[$name] = $checksum;

            // Backfill only migrations run by this execution
            if ($checksumAvailable) {
                $update = $db->prepare(
                    'UPDATE schema_migrations
                     SET checksum = :checksum
                     WHERE migration_name = :name
                       AND checksum IS NULL'
                );

                foreach ($newlyExecuted as $migration => $hash) {
                    $update->execute([
                        'name' => $migration,
                        'checksum' => $hash
                    ]);
                }
            }

            echo "[OK] $name" . PHP_EOL;
        }

        echo "Migrations completed successfully!" . PHP_EOL;

    } finally {
        $db->query(
            "SELECT RELEASE_LOCK('resort_empire_migrations')"
        );
    }

} catch (Throwable $e) {
    fwrite(
        STDERR,
        "Migration failed: " . $e->getMessage() . PHP_EOL
    );

    exit(1);
}
