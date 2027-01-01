<?php

declare(strict_types=1);

require_once __DIR__ . '/../src/Database.php';
require_once __DIR__ . '/../src/BuildingCatalog.php';
require_once __DIR__ . '/../src/PlayerTransaction.php';

if (PHP_SAPI !== 'cli') {
    exit(1);
}

function readInt(array $entry, string $field, int $minimum = 0): int
{
    $value = $entry[$field] ?? null;
    if (!is_int($value) || $value < $minimum || $value > 2147483647) {
        throw new InvalidArgumentException("Invalid {$field}");
    }

    return $value;
}

function readBuildingKey(mixed $entry): string
{
    if (!is_array($entry) ||
        !is_string($entry['building_key'] ?? null) ||
        !preg_match('/^[a-z0-9_]{1,100}$/D', $entry['building_key'])) {
        throw new InvalidArgumentException('Invalid building key');
    }

    return $entry['building_key'];
}

function readPrices(PDO $db): array
{
    $repairs = [];
    $upgrades = [];

    foreach (BuildingCatalog::all($db) as $key => $definition) {
        if (isset($definition['repair'])) {
            $repair = $definition['repair'];
            $repairs[] = [
                'building_key' => $key,
                'coins' => $repair['cost'],
                'resources' => $repair['resource_cost'],
                'duration_seconds' => $repair['duration_seconds'],
                'required_completed_waves' => $repair['required_completed_waves'],
            ];
        }

        foreach ($definition as $level => $rules) {
            if (!is_int($level)) {
                continue;
            }

            $upgrades[] = [
                'building_key' => $key,
                'target_level' => $level,
                'coins' => $rules['cost'],
                'resources' => $rules['resource_cost'],
                'duration_seconds' => $rules['duration_seconds'],
                'required_resort_level' => $rules['required_resort_level'],
            ];
        }
    }

    return ['rules_version' => 1, 'repairs' => $repairs, 'upgrades' => $upgrades];
}

try {
    if ($argc === 2 && $argv[1] === '--read') {
        fwrite(STDOUT, json_encode(readPrices(Database::connect()), JSON_THROW_ON_ERROR) . PHP_EOL);
        exit;
    }

    if ($argc !== 1) {
        throw new InvalidArgumentException('Use --read to read prices and rules, or send JSON through stdin');
    }

    $payload = json_decode(stream_get_contents(STDIN), true, 512, JSON_THROW_ON_ERROR);
    $repairs = $payload['repairs'] ?? null;
    $upgrades = $payload['upgrades'] ?? null;
    $version = $payload['rules_version'] ?? 0;

    if (!is_array($repairs) || !array_is_list($repairs) ||
        !is_array($upgrades) || !array_is_list($upgrades)) {
        throw new InvalidArgumentException('Expected repairs and upgrades arrays');
    }

    if ($version !== 0 && $version !== 1) {
        throw new InvalidArgumentException('Unsupported building rules version');
    }

    $includeRules = $version === 1;
    $db = Database::connect();

    PlayerTransaction::run($db, static function () use ($db, $repairs, $upgrades, $includeRules) {
        $catalog = BuildingCatalog::all($db);
        $repairUpdate = $db->prepare(
            'UPDATE building_definitions
             SET repair_cost = ?,
                 repair_resource_cost = ?,
                 repair_duration_seconds = COALESCE(?, repair_duration_seconds),
                 repair_required_completed_waves = COALESCE(?, repair_required_completed_waves)
             WHERE building_key = ?'
        );
        $upgradeUpdate = $db->prepare(
            'UPDATE building_levels
             SET cost = ?,
                 resource_cost = ?,
                 duration_seconds = COALESCE(?, duration_seconds),
                 required_resort_level = COALESCE(?, required_resort_level)
             WHERE building_key = ? AND target_level = ?'
        );

        foreach ($repairs as $entry) {
            $key = readBuildingKey($entry);
            if (!isset($catalog[$key]['repair'])) {
                throw new InvalidArgumentException("Repair is not configured for {$key}");
            }

            $repairUpdate->execute([
                readInt($entry, 'coins'),
                readInt($entry, 'resources'),
                $includeRules ? readInt($entry, 'duration_seconds') : null,
                $includeRules ? readInt($entry, 'required_completed_waves') : null,
                $key,
            ]);
        }

        foreach ($upgrades as $entry) {
            $key = readBuildingKey($entry);
            $level = readInt($entry, 'target_level', 2);
            if (!isset($catalog[$key][$level])) {
                throw new InvalidArgumentException("Upgrade level is not configured for {$key}");
            }

            $upgradeUpdate->execute([
                readInt($entry, 'coins'),
                readInt($entry, 'resources'),
                $includeRules ? readInt($entry, 'duration_seconds') : null,
                $includeRules ? readInt($entry, 'required_resort_level', 1) : null,
                $key,
                $level,
            ]);
        }
    });

    fwrite(STDOUT, "Building prices updated.\n");
} catch (InvalidArgumentException | JsonException $error) {
    fwrite(STDERR, $error->getMessage() . PHP_EOL);
    exit(1);
} catch (Throwable $error) {
    fwrite(STDERR, "Unable to access building prices and rules. Check the database and migration 021.\n");
    exit(1);
}