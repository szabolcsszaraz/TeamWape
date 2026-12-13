<?php

declare(strict_types=1);

final class ApiAuthentication
{
    public static function isAuthorized(?string $authorizationHeader): bool
    {
        $expectedToken = getenv('DEMO_API_TOKEN');

        if (
            $expectedToken === false ||
            $expectedToken === '' ||
            $authorizationHeader === null
        ) {
            return false;
        }

        if (!preg_match('/^Bearer ([^\s]+)$/', $authorizationHeader, $matches)) {
            return false;
        }

        return hash_equals($expectedToken, $matches[1]);
    }
}
