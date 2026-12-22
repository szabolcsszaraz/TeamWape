<?php

declare(strict_types=1);

require_once __DIR__ . '/ResortProgression.php';

final class WaveProgression
{
    public static function complete(PDO $db, int $playerId, array $result): array
    {
        $wave = $result['wave_number'] ?? null;
        $day = $result['day_number'] ?? null;
        $requests = $result['total_requests'] ?? null;
        $successful = $result['successful_requests'] ?? null;
        $performance = $result['performance'] ?? null;

        // Previously journaled results do not contain this display-only value.
        $satisfaction = $result['guest_satisfaction'] ?? null;
        if (array_key_exists('guest_satisfaction', $result) &&
            ((!is_float($satisfaction) && !is_int($satisfaction)) ||
             !is_finite($satisfaction) || $satisfaction < 0 || $satisfaction > 100)) {
            throw new InvalidArgumentException('Invalid guest satisfaction');
        }
        if (!is_int($wave) || $wave < 1 || $wave > 2147483647 ||
            !is_int($day) || $day < 1 || $day >= 2147483647 ||
            !is_int($requests) || $requests < 0 || $requests > 10000 ||
            !is_int($successful) || $successful < 0 || $successful > $requests ||
            (!is_int($performance) && !is_float($performance)) ||
            !is_finite($performance) || $performance < 0 || $performance > 100 ||
            $performance > ($requests > 0 ? 100 * $successful / $requests : 0) + 0.0001) {
            throw new InvalidArgumentException('Invalid wave result');
        }

        $db->beginTransaction();
        try {
            $recorded = self::recordCompletion($db, $playerId, $wave, $day);
            $stmt = $db->prepare(
                'SELECT p.coins, pr.resort_level, pr.current_xp, pr.total_xp,
                        pr.resort_rating, pr.current_day
                 FROM players p
                 JOIN player_progress pr ON pr.player_id = p.id
                 WHERE p.id = :id'
            );
            $stmt->execute(['id' => $playerId]);
            $progress = $stmt->fetch();
            $rating = (float) $progress['resort_rating'];
            $balance = (int) $progress['coins'];
            $level = (int) $progress['resort_level'];
            $currentXP = (int) $progress['current_xp'];
            $totalXP = (int) $progress['total_xp'];

            if ($recorded) {
                if ($day < (int) $progress['current_day']) {
                    throw new DomainException('Wave day is out of order');
                }

                // Match the prototype's rating, Coins and XP balancing.
                if ($requests > 0) {
                    $rating = round(max(10, $rating * 0.7 + $performance * 0.3), 5);
                }
                $coins = $requests === 0 ? 0 : max(10, (int) round(
                    $successful * 10 * ($performance / 100) * (0.5 + $rating / 100),
                    0,
                    PHP_ROUND_HALF_EVEN
                ));
                $xp = 50 + $successful * 5;
                $balance = min(2147483647, $balance + $coins);
                $updated = ResortProgression::calculateAfterReward($level, $currentXP, $totalXP, $xp);
                $level = $updated['resort_level'];
                $currentXP = $updated['current_xp'];
                $totalXP = $updated['total_xp'];

                $stmt = $db->prepare('UPDATE players SET coins = :coins WHERE id = :id');
                $stmt->execute(['coins' => $balance, 'id' => $playerId]);
                $stmt = $db->prepare(
                    'UPDATE player_progress
                     SET resort_level = :level, current_xp = :current_xp, total_xp = :total_xp,
                         guest_satisfaction = COALESCE(:satisfaction, guest_satisfaction),
                         resort_rating = :rating, last_rewarded_wave = :wave, current_day = :next_day
                     WHERE player_id = :id'
                );
                $stmt->execute([
                    'level' => $level, 'current_xp' => $currentXP, 'total_xp' => $totalXP,
                    'satisfaction' => $satisfaction, 'rating' => $rating, 'wave' => $wave, 'next_day' => $day + 1, 'id' => $playerId,
                ]);
                $stmt = $db->prepare(
                    'UPDATE player_wave_results
                     SET coins_awarded = :coins, xp_awarded = :xp
                     WHERE player_id = :id AND wave_number = :wave'
                );
                $stmt->execute(['coins' => $coins, 'xp' => $xp, 'id' => $playerId, 'wave' => $wave]);
            } else {
                $stmt = $db->prepare(
                    'SELECT day_number, coins_awarded, xp_awarded FROM player_wave_results
                     WHERE player_id = :id AND wave_number = :wave'
                );
                $stmt->execute(['id' => $playerId, 'wave' => $wave]);
                $saved = $stmt->fetch();
                if (!$saved || (int) $saved['day_number'] !== $day) {
                    throw new DomainException('Wave already completed on another day');
                }
                $coins = (int) $saved['coins_awarded'];
                $xp = (int) $saved['xp_awarded'];
            }

            $db->commit();
            return [
                'status' => 'ok', 'wave_number' => $wave, 'coins_awarded' => $coins,
                'xp_awarded' => $xp, 'coins' => $balance, 'resort_level' => $level,
                'current_xp' => $currentXP, 'total_xp' => $totalXP, 'resort_rating' => $rating,
            ];
        } catch (Throwable $error) {
            if ($db->inTransaction()) {
                $db->rollBack();
            }
            throw $error;
        }
    }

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
