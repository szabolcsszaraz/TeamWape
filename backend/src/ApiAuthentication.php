<?php

declare(strict_types=1);

final class ApiAuthentication
{
    // One session per player. Issuing another token immediately replaces the old one.
    public static function issue(PDO $db, int $playerId): string
    {
        $token = bin2hex(random_bytes(32));
        $stmt = $db->prepare(
            'INSERT INTO player_sessions (player_id, token_hash, expires_at)
             VALUES (?, ?, UTC_TIMESTAMP() + INTERVAL 7 DAY)
             ON DUPLICATE KEY UPDATE token_hash = VALUES(token_hash), expires_at = VALUES(expires_at)'
        );
        $stmt->execute([$playerId, hash('sha256', $token, true)]);
        return $token;
    }

    public static function revoke(PDO $db, int $playerId): void
    {
        $db->prepare('DELETE FROM player_sessions WHERE player_id = ?')->execute([$playerId]);
    }

    public static function playerId(PDO $db, ?string $header): ?int
    {
        if (!preg_match('/^Bearer ([a-f0-9]{64})$/D', $header ?? '', $matches)) {
            return null;
        }
        $stmt = $db->prepare(
            'SELECT player_id FROM player_sessions WHERE token_hash = ? AND expires_at > UTC_TIMESTAMP()'
        );
        $stmt->execute([hash('sha256', $matches[1], true)]);
        $id = $stmt->fetchColumn();
        return $id === false ? null : (int) $id;
    }
}
