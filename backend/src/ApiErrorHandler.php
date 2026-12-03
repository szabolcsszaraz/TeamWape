<?php

declare(strict_types=1);

final class ApiErrorHandler
{
    public static function register(): void
    {
        set_exception_handler(
            [self::class, 'handleException']
        );
    }

    public static function handleException(Throwable $exception): void
    {
        error_log(
            '[API] Unhandled exception: ' .
            $exception->getMessage()
        );

        if (headers_sent()) {
            return;
        }

        http_response_code(500);
        header('Content-Type: application/json; charset=utf-8');
        header('Cache-Control: no-store');

        echo json_encode([
            'status' => 'error',
            'message' => 'Internal server error'
        ]);
    }
}
