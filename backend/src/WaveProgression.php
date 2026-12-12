<?php

declare(strict_types=1);

final class WaveProgression
{
    /**
     * Record a completion in the transaction that will also apply its rewards.
     * Returns false when this wave was already completed.
     */
    public static function recordCompletion(
        PDO $db,
        int $playerId,
        int $waveNumber,
        int $dayNumber
    ): bool {
        if ($playerId < 1 || $waveNumber < 1 || $dayNumber < 1 ||
            $waveNumber > 2147483647 || $dayNumber > 2147483647) {
            throw new InvalidArgumentException('Invalid wave completion');
        }

        if (!$db->inTransaction()) {
            throw new LogicException('Wave completion requires a transaction');
        }

        // Use the same lock order as building actions.
        $stmt = $db->prepare('SELECT id FROM players WHERE id = :id FOR UPDATE');
        $stmt->execute(['id' => $playerId]);
        if ($stmt->fetchColumn() === false) {
            throw new DomainException('Player not found');
        }

        $stmt = $db->prepare(
            'SELECT last_completed_wave
             FROM player_progress
             WHERE player_id = :id
             FOR UPDATE'
        );
        $stmt->execute(['id' => $playerId]);
        $lastCompletedWave = $stmt->fetchColumn();
        if ($lastCompletedWave === false) {
            throw new DomainException('Player progression not found');
        }

        if ($waveNumber <= (int) $lastCompletedWave) {
            return false;
        }

        if ($waveNumber !== (int) $lastCompletedWave + 1) {
            throw new DomainException('Wave is out of order');
        }

        $stmt = $db->prepare(
            'INSERT INTO player_wave_results (player_id, wave_number, day_number)
             VALUES (:id, :wave, :day)'
        );
        $stmt->execute(['id' => $playerId, 'wave' => $waveNumber, 'day' => $dayNumber]);

        $stmt = $db->prepare(
            'UPDATE player_progress
             SET last_completed_wave = :wave
             WHERE player_id = :id'
        );
        $stmt->execute(['wave' => $waveNumber, 'id' => $playerId]);

        return true;
    }
}
