<?php

declare(strict_types=1);

require_once __DIR__ . '/../src/ApiErrorHandler.php';
ApiErrorHandler::register();
require_once __DIR__ . '/../src/Database.php';
require_once __DIR__ . '/../src/PlayerRepository.php';
require_once __DIR__ . '/../src/ApiAuthentication.php';
require_once __DIR__ . '/../src/BuildingProgression.php';
require_once __DIR__ . '/../src/BuildingRepairProgression.php';
require_once __DIR__ . '/../src/WaveProgression.php';
require_once __DIR__ . '/../src/BuildingActionReceipt.php';
require_once __DIR__ . '/../src/ResortActions.php';
require_once __DIR__ . '/../src/GardenProgression.php';
require_once __DIR__ . '/../src/InventoryProgression.php';

header('Content-Type: application/json; charset=utf-8');
header('Cache-Control: no-store');

$method = $_SERVER['REQUEST_METHOD'];
$path = parse_url($_SERVER['REQUEST_URI'], PHP_URL_PATH);

$reply = static function (int $code, array $data): never {
    http_response_code($code);
    echo json_encode($data, JSON_UNESCAPED_SLASHES);
    exit;
};

if ($method === 'GET' && $path === '/api/health') {
    $reply(200, ['status'=>'ok','service'=>'resort-empire-api','version'=>'1.0.0']);
}
if ($method === 'GET' && $path === '/api/health/db') {
    try {
        Database::connect()->query('SELECT 1');
        $reply(200, ['status'=>'ok','database'=>'connected']);
    } catch (PDOException | RuntimeException $e) {
        error_log('DB health: ' . $e->getMessage());
        $reply(503, ['status'=>'error','database'=>'unavailable']);
    }
}

$allowed = array_fill_keys(array_keys(ResortActions::FIELDS), 'POST') + [
    '/api/health' => 'GET',
    '/api/health/db' => 'GET',
    '/api/player' => 'GET',
    '/api/player/resume' => 'POST',
    '/api/player/activity' => 'POST',
    '/api/player/next-day' => 'POST',
    '/api/waves/complete' => 'POST',
    '/api/buildings/upgrade' => 'POST',
    '/api/buildings/skip-upgrade' => 'POST',
    '/api/buildings/repair' => 'POST',
    '/api/buildings/skip-repair' => 'POST',
    '/api/production/collect' => 'POST',
    '/api/production/upgrade' => 'POST',
    '/api/inventory/convert' => 'POST',
];

if (!isset($allowed[$path])) {
    $reply(404, ['status'=>'error','message'=>'Endpoint not found']);
}
if ($method !== $allowed[$path]) {
    header('Allow: ' . $allowed[$path]);
    $reply(405, ['status'=>'error','message'=>'Method not allowed']);
}

try {
    $db = Database::connect();
    $playerId = ApiAuthentication::playerId($db, $_SERVER['HTTP_AUTHORIZATION'] ?? null);
} catch (RuntimeException $e) {
    $reply(503, ['status'=>'error','message'=>'Authentication unavailable']);
}
if ($playerId === null) {
    header('WWW-Authenticate: Bearer');
    $reply(401, ['status'=>'error','message'=>'Unauthorized']);
}

if (($_SERVER['QUERY_STRING'] ?? '') !== '') {
    $reply(400, ['status'=>'error','message'=>'Unexpected query parameters']);
}

if ($path === '/api/player') {
    try {
        $player = PlayerRepository::findById($db, $playerId);
        if (!$player) $reply(404, ['status'=>'error','message'=>'Player not found']);
        $reply(200, ['status'=>'ok','player'=>$player]);
    } catch (PDOException | RuntimeException $e) {
        error_log('Player lookup: ' . $e->getMessage());
        $reply(503, ['status'=>'error','message'=>'Player data unavailable']);
    }
}

$contentType = $_SERVER['CONTENT_TYPE'] ?? '';
if (!preg_match('~^application/json(?:\s*;|$)~i', $contentType)) {
    $reply(415, ['status'=>'error','message'=>'Content-Type must be application/json']);
}
if ((int) ($_SERVER['CONTENT_LENGTH'] ?? 0) > 4096) {
    $reply(413, ['status'=>'error','message'=>'Request body too large']);
}
$rawBody = file_get_contents('php://input', false, null, 0, 4097);
if ($rawBody === false || strlen($rawBody) > 4096) {
    $reply(413, ['status'=>'error','message'=>'Request body too large']);
}
try {
    $body = json_decode($rawBody, true, 512, JSON_THROW_ON_ERROR);
} catch (JsonException $e) {
    $reply(400, ['status'=>'error','message'=>'Invalid JSON body']);
}
if ($path === '/api/player/activity' || $path === '/api/player/resume') {
    $activity = $path === '/api/player/activity';
    $seconds = $body['away_seconds'] ?? null;
    if ($activity ? $body !== [] : (!is_int($seconds) || $seconds < 0 || $seconds > 2147483647 || count($body) !== 1)) {
        $reply(400, ['status'=>'error','message'=>'Invalid player activity']);
    }
    try {
        if ($activity) {
            PlayerRepository::touch($db, $playerId);
            $reply(200, ['status'=>'ok']);
        }
        $player = PlayerRepository::findById($db, $playerId, $seconds);
        if (!$player) $reply(404, ['status'=>'error','message'=>'Player not found']);
        $reply(200, ['status'=>'ok', 'player'=>$player]);
    } catch (RuntimeException $e) {
        $reply(503, ['status'=>'error','message'=>'Player sync unavailable']);
    }
}
$nextDay = $path === '/api/player/next-day';
$isWaveCompletion = $path === '/api/waves/complete';
$isConversion = $path === '/api/inventory/convert';
$resortFields = ResortActions::FIELDS[$path] ?? null;
$requiresReceipt = $nextDay || $resortFields !== null || $isConversion || str_starts_with($path, '/api/production/');
$fields = match (true) {
    $nextDay => ['day_number', 'request_id'],
    $resortFields !== null => [...$resortFields, 'request_id'],
    $isWaveCompletion => ['wave_number', 'day_number', 'total_requests', 'successful_requests', 'performance', 'guest_satisfaction'],
    $isConversion => ['ingredient_type', 'request_id'],
    default => ['building_key', 'request_id'],
};
if (!is_array($body) || array_diff(array_keys($body), $fields)) {
    $reply(400, ['status'=>'error','message'=>'Unexpected request fields']);
}
$ingredient = $body['ingredient_type'] ?? null;
if ($isConversion && (!is_int($ingredient) || $ingredient < 0 || $ingredient > 4)) {
    $reply(400, ['status'=>'error','message'=>'Invalid ingredient_type']);
}
if (!$nextDay && $resortFields === null && !$isWaveCompletion && !$isConversion && (!is_array($body) || !isset($body['building_key']) ||
    !is_string($body['building_key']) || !preg_match('/^[a-z0-9_]{1,100}$/D', $body['building_key']))) {
    $reply(400, ['status'=>'error','message'=>'Invalid building_key']);
}

$requestId = $body['request_id'] ?? null;
if (!$isWaveCompletion && ($requiresReceipt || array_key_exists('request_id', $body)) &&
    (!is_string($requestId) || !preg_match('/^[a-f0-9]{32}$/D', $requestId))) {
    $reply(400, ['status'=>'error','message'=>'Invalid request_id']);
}

try {
    if ($nextDay) {
        $day = $body['day_number'] ?? null;
        if (!is_int($day) || $day < 1 || $day >= 2147483647) {
            $reply(400, ['status'=>'error','message'=>'Invalid day']);
        }
        $reply(200, BuildingActionReceipt::execute($db, $playerId, $requestId, $path, 'day_' . $day,
            static fn() => PlayerRepository::advanceDay($db, $playerId, $day)));
    }
    if ($isWaveCompletion) {
        $reply(200, WaveProgression::complete($db, $playerId, is_array($body) ? $body : []));
    }

    if ($resortFields !== null) {
        $reply(200, ResortActions::save($db, $playerId, $path, $body));
    }
    $key = $isConversion ? 'ingredient_' . $ingredient : $body['building_key'];
    $operation = static fn() => match ($path) {
        '/api/buildings/upgrade' => BuildingProgression::startUpgrade($db, $playerId, $key),
        '/api/buildings/skip-upgrade' => BuildingProgression::skipUpgradeWithGems($db, $playerId, $key),
        '/api/buildings/repair' => BuildingRepairProgression::startRepair($db, $playerId, $key),
        '/api/buildings/skip-repair' => BuildingRepairProgression::skipRepairWithGems($db, $playerId, $key),
        '/api/production/collect' => GardenProgression::collect($db, $playerId, $key),
        '/api/production/upgrade' => GardenProgression::supports($key)
            ? ['status' => BuildingProgression::startUpgrade($db, $playerId, $key)['status']]
            : throw new InvalidArgumentException('Unknown production building'),
        '/api/inventory/convert' => InventoryProgression::convert($db, $playerId, $ingredient),
    };
    $result = $requestId === null
        ? $operation()
        : BuildingActionReceipt::execute($db, $playerId, $requestId, $path, $key, $operation);
    $reply(200, $result);
} catch (InvalidArgumentException $e) {
    if ($resortFields !== null) $reply(400, ['status'=>'error','message'=>'Invalid resort key']);
    $reply(400, ['status'=>'error','message'=>$isWaveCompletion ? 'Invalid wave result' : 'Unknown building']);
} catch (DomainException $e) {
    $message = $e->getMessage();
    $code = in_array($message, ['Player not found', 'Player progression not found', 'Building not found'], true) ? 404 : 409;
    $reply($code, ['status'=>'error','message'=>$message]);
} catch (PDOException | RuntimeException $e) {
    error_log('Game action: ' . $e->getMessage());
    $reply(503, ['status'=>'error','message'=>$isWaveCompletion ? 'Wave completion unavailable' : 'Building action unavailable']);
}
