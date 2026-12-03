ALTER TABLE garden_productions
ADD COLUMN production_amount INT UNSIGNED NOT NULL DEFAULT 0
AFTER ingredient_type;
