<?php

declare(strict_types=1);

final class PlayerTransaction
{
    public static function run(PDO $db, callable $operation): mixed
    {
        if ($db->inTransaction()) {
            return $operation();
        }

        $db->beginTransaction();
        try {
            $result = $operation();
            $db->commit();
            return $result;
        } catch (Throwable $error) {
            if ($db->inTransaction()) {
                $db->rollBack();
            }
            throw $error;
        }
    }
}
