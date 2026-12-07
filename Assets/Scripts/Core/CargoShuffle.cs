using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;

internal static class CargoShuffle
{
    internal sealed class Plan
    {
        public int[] From;
        public LevelSolver.Result Proof;
    }

    // Only the active layer and the dimmed preview layer behind it are rearranged; deeper layers keep the
    // authored order (level design arranges them for later Orders). Occupancy never changes.
    private const int ShuffledSlots = 6;
    // Up to this many verified candidates compete; the one with the shortest remaining solution wins.
    private const int VerifiedCandidates = 4;
    // A candidate whose verified line needs more than this much Storage leaves under two free bays.
    private const int SafePeakStorage = 4;

    internal static Plan Find(string[] original, string storage, int[][] orders, int seed, CancellationToken cancellation,
        int milliseconds = 220, int attempts = 24, int statesPerAttempt = 3000)
    {
        var clock = Stopwatch.StartNew();
        if (orders.Length == 0) return null;
        var positions = new List<(int cell, int slot)>();
        for (int cell = 0; cell < original.Length; cell++)
            for (int slot = 0; slot < original[cell].Length; slot++)
                if (original[cell][slot] != '-') positions.Add((cell, slot));
        if (positions.Count < 2 || positions.Count > 300 || original.Length > 64 ||
            original.Any(cell => cell.Length > 90)) return null;
        char[] types = positions.Select(position => original[position.cell][position.slot]).ToArray();
        int[] movable = Enumerable.Range(0, positions.Count).Where(i => positions[i].slot < ShuffledSlots).ToArray();
        if (movable.Length < 2 || movable.All(i => types[i] == types[movable[0]])) return null;

        var random = new Random(seed);
        int baseline = AccessScore(original, orders[0]);
        string originalSignature = LevelSolver.LayoutSignature(original);
        var candidates = new List<(int[] permutation, string[] cells, int score)>();
        var seen = new HashSet<string>();
        for (int attempt = 0; attempt < attempts && clock.ElapsedMilliseconds < milliseconds; attempt++)
        {
            cancellation.ThrowIfCancellationRequested();
            // Plan.From stays a full permutation (identity for deep slots) because ApplyShuffle maps every placement.
            var permutation = Enumerable.Range(0, positions.Count).ToArray();
            for (int i = movable.Length - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (permutation[movable[i]], permutation[movable[j]]) = (permutation[movable[j]], permutation[movable[i]]);
            }
            var slots = original.Select(cell => cell.ToCharArray()).ToArray();
            for (int i = 0; i < permutation.Length; i++)
            {
                var position = positions[i];
                slots[position.cell][position.slot] = types[permutation[i]];
            }
            var cells = slots.Select(cell => new string(cell)).ToArray();
            if (cells.Select((cell, index) => cell.Substring(0, 3) == original[index].Substring(0, 3)).All(same => same))
                continue;
            int score = AccessScore(cells, orders[0]);
            string signature = LevelSolver.LayoutSignature(cells);
            if (score < baseline || signature == originalSignature || !seen.Add(signature)) continue;
            candidates.Add((permutation, cells, score));
        }

        // Highest access score first (stable order keeps a seed reproducible). Each verification may use the
        // whole remaining budget, so a slow device still verifies the best candidate instead of timing out.
        // Preference: Storage peak <= SafePeakStorage, then fewest remaining moves, then lower peak. Only a
        // verified (solvable) candidate is ever returned; unsafe ones are a fallback, never a trade for moves.
        Plan best = null;
        bool bestSafe = false;
        int verified = 0;
        foreach (var candidate in candidates.OrderByDescending(candidate => candidate.score))
        {
            cancellation.ThrowIfCancellationRequested();
            int remaining = milliseconds - (int)clock.ElapsedMilliseconds;
            if (remaining < 1 || verified >= VerifiedCandidates) break;
            var proof = LevelSolver.SearchRemaining(candidate.cells, storage, orders, statesPerAttempt, remaining, cancellation);
            if (proof.Outcome != LevelSolver.Status.SOLVABLE || proof.Moves.Count == 0) continue;
            verified++;
            bool safe = proof.PeakStorage <= SafePeakStorage;
            if (best == null || (safe && !bestSafe) || (safe == bestSafe && (proof.Moves.Count < best.Proof.Moves.Count ||
                (proof.Moves.Count == best.Proof.Moves.Count && proof.PeakStorage < best.Proof.PeakStorage))))
            {
                best = new Plan { From = candidate.permutation, Proof = proof };
                bestSafe = safe;
            }
        }
        return best;
    }

    private static int AccessScore(string[] cells, int[] demand)
    {
        int score = 0;
        foreach (var cell in cells)
        {
            for (int lane = 0; lane < 3; lane++)
            {
                if (cell[lane] == '-') continue;
                // Cells use the LevelSolver codec (ItemTypeCatalog.Encode): IDs 10+ are letters, not '0' + id.
                int type = ItemTypeCatalog.Decode(cell[lane]);
                if (demand[type] > 0) score += 4;
                for (int other = lane + 1; other < 3; other++)
                    if (cell[lane] == cell[other]) score += demand[type] > 0 ? 3 : 1;
            }
        }
        return score;
    }
}
