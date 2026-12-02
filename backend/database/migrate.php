<?php

declare(strict_types=1);

require_once __DIR__ . '/../src/Database.php';

try {
    $db = Database::connect();

    $db->exec(
        file_get_contents(
            __DIR__ . '/create_migrations_table.sql'
        )
    );

    $files = glob(__DIR__ . '/migrations/*.sql');

    if ($files === false) {
        throw new RuntimeException('Cannot read migrations');
    }

    sort($files, SORT_STRING);

    if (!$db->query("SELECT GET_LOCK('resort_empire_migrations', 30)")
            ->fetchColumn()) {
        throw new RuntimeException('Cannot acquire migration lock');
    }

    try {
        $stmt = $db->query(
            'SELECT migration_name FROM schema_migrations'
        );

        $executed = $stmt->fetchAll(PDO::FETCH_COLUMN);

        $existing = array_fill_keys($executed, true);

        foreach ($files as $file) {
            $name = basename($file);

            if (isset($existing[$name])) {
                echo "[SKIP] $name" . PHP_EOL;
                continue;
            }

            echo "[RUN] $name" . PHP_EOL;

            $sql = file_get_contents($file);

            if ($sql === false || trim($sql) === '') {
                throw new RuntimeException(
                    "Cannot read migration: $name"
                );
            }

            $db->exec($sql);

            $insert = $db->prepare(
                'INSERT INTO schema_migrations (migration_name)
                 VALUES (:name)'
            );

            $insert->execute([
                'name' => $name
            ]);

            echo "[OK] $name" . PHP_EOL;
        }
    } finally {
        $db->query(
            "SELECT RELEASE_LOCK('resort_empire_migrations')"
        );
    }

    echo "Migrations completed successfully!" . PHP_EOL;

} catch (Throwable $e) {
    fwrite(
        STDERR,
        "Migration failed: " . $e->getMessage() . PHP_EOL
    );

    exit(1);
}
