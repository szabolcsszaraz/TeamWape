<?php

declare(strict_types=1);

final class InventoryProgression
{
    private const COST = 10;
    private const RESOURCE_YIELDS = [0 => 5, 1 => 11, 2 => 15, 3 => 14, 4 => 18];

    public static function conversionRates(): array
    {
        $rates = [];
        foreach (self::RESOURCE_YIELDS as $ingredient => $amount) {
            $rates[] = [
                'ingredient_type' => $ingredient,
                'ingredient_amount' => self::COST,
                'resource_amount' => $amount,
            ];
        }
        return $rates;
    }

    public static function convert(PDO $db, int $playerId, int $ingredient): array
    {
        $amount = self::RESOURCE_YIELDS[$ingredient] ?? null;
        if ($amount === null) {
            throw new InvalidArgumentException('Unknown ingredient');
        }

        $stmt = $db->prepare(
            'UPDATE player_inventory SET amount = amount - :cost
             WHERE player_id = :id AND ingredient_type = :ingredient AND amount >= :minimum'
        );
        $stmt->execute(['cost' => self::COST, 'minimum' => self::COST, 'id' => $playerId, 'ingredient' => $ingredient]);
        if ($stmt->rowCount() !== 1) {
            throw new DomainException('Not enough ingredients');
        }

        $stmt = $db->prepare(
            'UPDATE players SET resources = resources + :gain
             WHERE id = :id AND resources <= :maximum'
        );
        $stmt->execute(['gain' => $amount, 'id' => $playerId, 'maximum' => 2147483647 - $amount]);
        if ($stmt->rowCount() !== 1) {
            throw new DomainException('Resource limit reached');
        }

        return ['status' => 'ok'];
    }
}
