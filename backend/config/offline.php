<?php

// Maximum automatic production per absence. Ingredient IDs follow IngredientType.
return [
    'max_seconds' => 8 * 3600,
    'ingredient_limits' => [0 => 90, 1 => 60, 2 => 60, 3 => 40, 4 => 40],
];
