<?php

declare(strict_types=1);

final class BuildingPayment
{
    public static function spend(PDO $db, int $playerId, array $player, array $rules): array
    {
        $coins = (int) $player['coins'];
        $resources = (int) $player['resources'];
        $coinCost = $rules['cost'];
        $resourceCost = $rules['resource_cost'];

        if ($coins < $coinCost) {
            throw new DomainException('Not enough coins');
        }

        if ($resources < $resourceCost) {
            throw new DomainException('Not enough resources');
        }

        $balances = [
            'coins_remaining' => $coins - $coinCost,
            'resources_remaining' => $resources - $resourceCost,
        ];

        if ($coinCost > 0 || $resourceCost > 0) {
            $stmt = $db->prepare(
                'UPDATE players
                 SET coins = :coins_remaining, resources = :resources_remaining
                 WHERE id = :id'
            );
            $stmt->execute($balances + ['id' => $playerId]);
        }

        return $balances;
    }
}