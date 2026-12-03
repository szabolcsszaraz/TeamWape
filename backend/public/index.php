<?php

declare(strict_types=1);

require_once __DIR__ . '/../src/ApiErrorHandler.php';

ApiErrorHandler::register();

require_once __DIR__ . '/../src/Database.php';
require_once __DIR__ . '/../src/PlayerRepository.php';
require_once __DIR__ . '/../src/ApiAuthentication.php';

header('Content-Type: application/json; charset=utf-8');
header('Cache-Control: no-store');

$method = $_SERVER['REQUEST_METHOD'];
$path = parse_url($_SERVER['REQUEST_URI'], PHP_URL_PATH);

// GET /api/health
if ($method === 'GET' && $path === '/api/health') {
    http_response_code(200);

    echo json_encode([
        'status' => 'ok',
        'service' => 'resort-empire-api',
        'version' => '1.0.0'
    ]);

    exit;
}

// GET /api/health/db
if ($method === 'GET' && $path === '/api/health/db') {
    try {
        $db = Database::connect();

        $db->query('SELECT 1');

        http_response_code(200);

        echo json_encode([
            'status' => 'ok',
            'database' => 'connected'
        ]);
    } catch (PDOException | RuntimeException $e) {
        error_log(
            'Database health check failed: ' . $e->getMessage()
        );

        http_response_code(503);

        echo json_encode([
            'status' => 'error',
            'database' => 'unavailable'
        ]);
    }

    exit;
}

// GET /api/player
// Development-only endpoint with demo token authentication.
// The shared demo token must not be used in production.
if ($method === 'GET' && $path === '/api/player') {
    $authorizationHeader = $_SERVER['HTTP_AUTHORIZATION'] ?? null;

    if (!ApiAuthentication::isAuthorized($authorizationHeader)) {
        header('WWW-Authenticate: Bearer');
        http_response_code(401);

        echo json_encode([
            'status' => 'error',
            'message' => 'Unauthorized'
        ]);

        exit;
    }

    try {
        $db = Database::connect();

        // Fixed demo player ID.
        // TODO: Replace with authenticated player identity.
        $player = PlayerRepository::findById($db, 1);

        if ($player === null) {
            http_response_code(404);

            echo json_encode([
                'status' => 'error',
                'message' => 'Player not found'
            ]);

            exit;
        }

        http_response_code(200);

        echo json_encode([
            'status' => 'ok',
            'player' => $player
        ]);
    } catch (PDOException | RuntimeException $e) {
        error_log(
            'Player lookup failed: ' . $e->getMessage()
        );

        http_response_code(503);

        echo json_encode([
            'status' => 'error',
            'message' => 'Player data unavailable'
        ]);
    }

    exit;
}

// Known endpoint, but unsupported HTTP method.
if (in_array($path, [
    '/api/health',
    '/api/health/db',
    '/api/player'
], true)) {
    header('Allow: GET');
    http_response_code(405);

    echo json_encode([
        'status' => 'error',
        'message' => 'Method not allowed'
    ]);

    exit;
}

// Unknown endpoint.
http_response_code(404);

echo json_encode([
    'status' => 'error',
    'message' => 'Endpoint not found'
]);
