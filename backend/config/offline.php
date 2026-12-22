<?php

// Maximum automatic production per absence. Ingredient IDs follow IngredientType.
return [
    'min_seconds' => 10,
    'max_seconds' => 8 * 3600,
    'seconds_per_coin' => 60,
    'coin_limit' => 240,
    'ingredient_limits' => [0 => 90, 1 => 60, 2 => 60, 3 => 40, 4 => 40],
];
