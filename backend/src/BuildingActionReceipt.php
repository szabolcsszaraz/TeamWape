<?php

declare(strict_types=1);

require_once __DIR__ . '/PlayerTransaction.php';

final class BuildingActionReceipt
{
    public static function execute(
        PDO $db,
        int $playerId,
        string $requestId,
        string $path,
        string $buildingKey,
        callable $operation
    ): array {
        return PlayerTransaction::run($db, static function () use (
            $db, $playerId, $requestId, $path, $buildingKey, $operation
        ) {
            // Serialize receipt lookup and the building mutation for this player.
            $stmt = $db->prepare('SELECT id FROM players WHERE id = :id FOR UPDATE');
            $stmt->execute(['id' => $playerId]);
            if ($stmt->fetchColumn() === false) {
                throw new DomainException('Player not found');
            }

            $stmt = $db->prepare(
                'SELECT action_path, building_key, response_json FROM building_action_receipts
                 WHERE player_id = :id AND request_id = :request_id'
            );
            $params = ['id' => $playerId, 'request_id' => $requestId];
            $stmt->execute($params);
            $receipt = $stmt->fetch();
            if ($receipt) {
                if ($receipt['action_path'] !== $path || $receipt['building_key'] !== $buildingKey) {
                    throw new DomainException('Request ID already used for a different action');
                }

                return json_decode($receipt['response_json'], true, 512, JSON_THROW_ON_ERROR);
            }

            $result = $operation();
            $stmt = $db->prepare(
                'INSERT INTO building_action_receipts (player_id, request_id, action_path, building_key, response_json)
                 VALUES (:id, :request_id, :path, :building_key, :response)'
            );
            $stmt->execute($params + [
                'path' => $path,
                'building_key' => $buildingKey,
                'response' => json_encode($result, JSON_THROW_ON_ERROR),
            ]);

            return $result;
        });
    }
}
