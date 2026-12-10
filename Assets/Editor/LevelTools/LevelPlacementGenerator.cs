using System;
using System.Collections.Generic;
using System.Threading;

/// <summary>
/// Editor-only builder of verified layouts. It plans a reference play on anonymous products: each
/// match keeps part of its triple buried in a home Cell and brings the rest from other Cells, so the
/// planned cost of every Order equals its step target. A product receives its type only when its
/// match is planned, which keeps supply and Orders exact by construction and spreads the remaining
/// products over every layer. Each candidate is replayed by LevelSolver and its steps are proven by
/// LevelStepAnalysis; anything outside the target window is discarded.
/// </summary>
internal static class LevelPlacementGenerator
{
    private const int Width = ShelfLimits.LanesPerCell;
    // Tries per Order before an attempt restarts, and random draws per incoming selection.
    private const int OrderTries = 16, IncomingDraws = 24;
    // Redraws of one match whose triple breaks an earlier Order or forms an accidental match.
    private const int MatchDraws = 8;
    // Seed spacing between variants, and generations allowed per requested variant (duplicates).
    private const int VariantSeedStride = 7919, VariantDrawsPerLayout = 4;
    // Option weights: a buried pair anchors the match in its home Cell, which keeps the plan optimal.
    private const int PairWeight = 6, SingleWeight = 3, EmptyCellWeight = 1, BuriedBonus = 2;
    // Order in which a match keeps products: fixed to its type, free, fixed to another type (never kept).
    private const int SameTypeRank = 0, FreeRank = 1, OtherTypeRank = 2;
    // A product whose type is not assigned yet: occupied, never part of a pair or match.
    private const char Unknown = '?';

    internal sealed class Request
    {
        public LevelAudit Audit;
        public IReadOnlyList<int> Targets;
        public int Tolerance, Seed;
        public int Attempts = 200, ProofStates = 100000, ProofMilliseconds = 2000;
        // Optional, per active Cell and slot (layer-major, active-first): true keeps the authored product there.
        public bool[][] Locked;
        // Optional: called with the number of layouts found so far.
        public Action<int> Progress;
    }

    internal sealed class Layout
    {
        public string[] Cells;
        public List<LevelSolver.Move> Plan;
        public LevelStepAnalysis.StepRange[] Steps;
        public string Encoded => string.Join(LevelPlacement.CellSeparator.ToString(), Cells);
    }

    internal sealed class Result
    {
        public Layout Layout;
        public string Failure;
        public int Attempts;
        // Furthest Order that blocked an attempt, or -1 when the request itself is invalid.
        public int FailedOrder = -1;
    }

    /// <summary>
    /// Closest achievable step targets not above the requested ones. Each attempt plans every match
    /// at the largest cost it can reach up to its share of the Order budget and measures the exact
    /// steps. The measured vectors are ranked (most steps, then most Orders exactly on target) and the
    /// first one that exact generation reproduces in <paramref name="variants"/> distinct layouts is
    /// returned with those layouts: a vector reached only by a lucky draw would leave the level short
    /// of variants. Null with a reason when no vector is reproducible.
    /// </summary>
    internal static List<int> FitTargets(Request request, int variants, CancellationToken cancellation,
        out List<Layout> layouts, out string failure)
    {
        layouts = null;
        var desired = request.Targets;
        if (request.Audit != null && desired != null && desired.Count == request.Audit.Orders.Length)
        {
            // Nothing above the shelf's ceiling can be reached; aim at the ceiling instead.
            var capped = new List<int>(desired);
            for (int k = 0; k < capped.Count; k++) capped[k] = Math.Min(capped[k], Ceiling(request.Audit, k));
            request.Targets = capped;
        }
        failure = Validate(request);
        request.Targets = desired;
        if (failure != null) return null;
        var orders = request.Audit.Orders;
        var random = new Random(request.Seed);
        var unused = new int[orders.Length];
        var blame = new int[orders.Length];
        var found = new Dictionary<string, (List<int> vector, int steps, int hits)>();
        // Budgets start at the (capped) targets; an Order whose plan keeps being undercut by later
        // matches of the same type is lowered, so those matches can stay cheap enough.
        var budgets = new List<int>(desired.Count);
        for (int k = 0; k < desired.Count; k++) budgets.Add(Math.Min(desired[k], Ceiling(request.Audit, k)));
        var ranked = new List<(List<int> vector, int steps, int hits)>();
        try
        {
            request.Targets = budgets;
            for (int attempt = 0; attempt < request.Attempts; attempt++)
            {
                cancellation.ThrowIfCancellationRequested();
                Array.Clear(blame, 0, blame.Length);
                var layout = Plan(request, random, unused, blame, true);
                if (layout == null)
                {
                    int undercut = 0;
                    for (int k = 1; k < blame.Length; k++) if (blame[k] > blame[undercut]) undercut = k;
                    if (blame[undercut] > 0 && budgets[undercut] > 0) budgets[undercut]--;
                    continue;
                }
                var path = LevelStepAnalysis.Walk(layout.Cells, orders, layout.Plan, out _);
                if (path == null || !path[path.Count - 1].Won) continue;
                var steps = LevelStepAnalysis.MeasureOrders(path, orders, null, 0, request.ProofStates, request.ProofMilliseconds, cancellation);
                var vector = new List<int>(orders.Length);
                int total = 0, hits = 0;
                for (int k = 0; k < orders.Length; k++)
                {
                    if (!steps[k].Exact || steps[k].Lower > desired[k]) { vector = null; break; }
                    vector.Add(steps[k].Lower);
                    total += steps[k].Lower;
                    if (steps[k].Lower == desired[k]) hits++;
                }
                if (vector != null) found[string.Join(",", vector)] = (vector, total, hits);
            }
            ranked.AddRange(found.Values);
            ranked.Sort((x, y) => x.steps != y.steps ? y.steps.CompareTo(x.steps) : y.hits.CompareTo(x.hits));
            foreach (var candidate in ranked)
            {
                request.Targets = candidate.vector;
                var reproduced = GenerateVariants(request, variants, cancellation, out _);
                if (reproduced.Count == variants) { layouts = reproduced; failure = null; return candidate.vector; }
            }
        }
        finally { request.Targets = desired; }
        failure = ranked.Count == 0
            ? $"No attempt out of {request.Attempts} produced exactly measured steps; raise the proof budget or simplify the shelf."
            : $"None of the {ranked.Count} achievable step vectors could be reproduced in {variants} layouts; raise the attempts or the tolerance, or ask for fewer variants.";
        return null;
    }

    /// <summary>Distinct verified layouts (compared under Cell/lane symmetry), or a reason when none exist.</summary>
    internal static List<Layout> GenerateVariants(Request request, int count, CancellationToken cancellation, out string failure)
    {
        failure = null;
        var layouts = new List<Layout>(count);
        var signatures = new HashSet<string>();
        int baseSeed = request.Seed;
        // Duplicates are rare; the cap only bounds a pathological shelf with very few layouts.
        for (int i = 0; layouts.Count < count && i < count * VariantDrawsPerLayout; i++)
        {
            request.Seed = unchecked(baseSeed + i * VariantSeedStride);
            var result = Generate(request, cancellation);
            if (result.Layout == null)
            {
                failure = result.Failure;
                if (layouts.Count == 0) break;
                continue;
            }
            if (signatures.Add(LevelSolver.LayoutSignature(result.Layout.Cells)))
            {
                layouts.Add(result.Layout);
                request.Progress?.Invoke(layouts.Count);
            }
        }
        request.Seed = baseSeed;
        if (layouts.Count > 0) failure = null;
        return layouts;
    }

    internal static Result Generate(Request request, CancellationToken cancellation)
    {
        string invalid = Validate(request);
        if (invalid != null) return new Result { Failure = invalid };
        var orders = request.Audit.Orders;
        var planFailures = new int[orders.Length];
        var proofFailures = new int[orders.Length];
        var random = new Random(request.Seed);
        for (int attempt = 1; attempt <= request.Attempts; attempt++)
        {
            cancellation.ThrowIfCancellationRequested();
            var layout = Plan(request, random, planFailures, null, false);
            if (layout == null) continue;
            var path = LevelStepAnalysis.Walk(layout.Cells, orders, layout.Plan, out _);
            if (path == null || !path[path.Count - 1].Won) continue;
            layout.Steps = LevelStepAnalysis.MeasureOrders(path, orders, request.Targets, request.Tolerance,
                request.ProofStates, request.ProofMilliseconds, cancellation, true);
            int failed = -1;
            for (int k = 0; k < orders.Length && failed < 0; k++)
                if (!layout.Steps[k].Within(request.Targets[k], request.Tolerance)) failed = k;
            if (failed < 0) return new Result { Layout = layout, Attempts = attempt };
            proofFailures[failed]++;
        }
        // Attempts that reached an Order show every earlier one can be met, so blame the furthest.
        int worst = 0;
        for (int k = 1; k < orders.Length; k++)
            if (planFailures[k] + proofFailures[k] > 0) worst = k;
        string cause = planFailures[worst] >= proofFailures[worst]
            ? "no placement on this shelf reaches that many steps at that point of the level"
            : "every placement found leaves a shorter route";
        return new Result
        {
            FailedOrder = worst, Attempts = request.Attempts,
            Failure = $"No layout met every step target after {request.Attempts} attempts. Order {worst + 1} " +
                      $"(target {request.Targets[worst]}): {cause}. Lower that target, raise the tolerance or deepen the shelf."
        };
    }

    private static string Validate(Request request)
    {
        var audit = request.Audit;
        if (audit == null) return "No level to generate.";
        if (audit.Errors.Count > 0) return "Fix the level errors first: " + audit.Errors[0];
        var targets = request.Targets;
        if (targets == null || targets.Count != audit.Orders.Length)
            return $"Need one step target per Order ({audit.Orders.Length}), found {targets?.Count ?? 0}.";
        if (request.Tolerance < 0) return "Step tolerance cannot be negative.";
        if (request.Attempts < 1 || request.ProofStates < 1 || request.ProofMilliseconds < 1) return "Generator budgets must be positive.";
        if (request.Locked != null)
        {
            if (request.Locked.Length != audit.Cells.Count) return $"Locks list {request.Locked.Length} Cells for {audit.Cells.Count} active Cells.";
            for (int c = 0; c < audit.Cells.Count; c++)
                if (request.Locked[c] != null && request.Locked[c].Length != LevelSolver.Encode(audit.Cells[c].data).Length)
                    return $"Locks of Cell {c + 1} do not match its shape.";
        }
        for (int k = 0; k < targets.Count; k++)
        {
            if (targets[k] < 0) return $"Order {k + 1}: target {targets[k]} cannot be negative.";
            if (targets[k] > Ceiling(audit, k))
                return $"Order {k + 1}: target {targets[k]} exceeds what a {audit.MaximumDepth}-layer shelf can require ({Ceiling(audit, k)}).";
        }
        return null;
    }

    // Loose ceiling: each product of the Order's matches buried under every layer but the last.
    internal static int Ceiling(LevelAudit audit, int order)
    {
        int matches = 0;
        foreach (int quantity in audit.Orders[order]) matches += quantity;
        return matches * Width * Width * (audit.MaximumDepth - 1);
    }

    // ---------------------------------------------------------------- planning

    private sealed class Board
    {
        public readonly int[][] Slots; // per Cell, layer-major and active-first; product id or -1

        public Board(int[][] slots) { Slots = slots; }

        public Board Clone()
        {
            var copy = new int[Slots.Length][];
            for (int c = 0; c < copy.Length; c++) copy[c] = (int[])Slots[c].Clone();
            return new Board(copy);
        }

        public int Depth(int cell) => Slots[cell].Length / Width;

        // Same rule as LevelSolver.Promote: the first layer holding a product, else the last layer.
        public int Active(int cell)
        {
            for (int layer = 0; layer < Depth(cell); layer++)
                for (int lane = 0; lane < Width; lane++)
                    if (Slots[cell][layer * Width + lane] >= 0) return layer;
            return Depth(cell) - 1;
        }

        public int Count(int cell, int fromLayer, int toLayer)
        {
            int count = 0;
            for (int i = fromLayer * Width; i < toLayer * Width; i++)
                if (Slots[cell][i] >= 0) count++;
            return count;
        }

        public int FreeLanes(int cell)
        {
            int layer = Active(cell), free = 0;
            for (int lane = 0; lane < Width; lane++)
                if (Slots[cell][layer * Width + lane] < 0) free++;
            return free;
        }
    }

    private sealed class Option
    {
        public int Home, Layer, Cost, Weight;
        public List<int> Kept = new List<int>(), Incoming = new List<int>();
    }

    private sealed class Step
    {
        public Board Board;
        public int Cost;
        public int[] Triple;
        public readonly List<LevelSolver.Move> Moves = new List<LevelSolver.Move>();
        public readonly List<int[]> Fills = new List<int[]>();
    }

    // Exact mode hits each Order target (within tolerance); fit mode settles for the largest cost
    // reachable up to the target.
    // `blame` (optional) counts, per earlier Order, the plans rejected because they undercut it.
    private static Layout Plan(Request request, Random random, int[] planFailures, int[] blame, bool fit)
    {
        var audit = request.Audit;
        var board = InitialBoard(audit, out int products);
        var initial = board.Clone();
        // Locked products carry their type from the start; a match may only take them for that type.
        var fixedTypes = LockedTypes(request, initial, products);
        var types = (int[])fixedTypes.Clone();
        var plan = new List<LevelSolver.Move>();
        var fills = new List<int[]>();
        var matchTypes = new List<int>(2);
        var starts = new List<Board>(audit.Orders.Length);
        var planned = new List<int>(audit.Orders.Length);

        for (int k = 0; k < audit.Orders.Length; k++)
        {
            starts.Add(board);
            matchTypes.Clear();
            for (int type = 0; type < audit.Orders[k].Length; type++)
                for (int i = 0; i < audit.Orders[k][type]; i++) matchTypes.Add(type);
            bool placed = false;
            int budget = request.Targets[k];
            for (int attempt = 0; attempt < OrderTries && !placed; attempt++)
            {
                var trialTypes = (int[])types.Clone();
                var trialFills = new List<int[]>(fills);
                var steps = new List<Step>(matchTypes.Count);
                var current = board;
                int remaining = budget;
                for (int j = 0; j < matchTypes.Count; j++)
                {
                    int later = matchTypes.Count - 1 - j;
                    Step step = null;
                    for (int draw = 0; draw < MatchDraws && step == null; draw++)
                    {
                        step = PlanMatchNear(current, remaining, later, request.Tolerance, fit, random, trialTypes, matchTypes[j]);
                        if (step == null) break;
                        if (!Accepts(trialTypes, step.Triple, matchTypes[j])) { step = null; continue; }
                        foreach (int product in step.Triple) trialTypes[product] = matchTypes[j];
                        int fillCount = trialFills.Count;
                        trialFills.AddRange(step.Fills);
                        // A type shared with an earlier Order may open a shortcut there; draw again.
                        bool rejected = FormsAccidentalMatch(trialFills, trialTypes, step.Triple);
                        if (!rejected)
                        {
                            int broken = BrokenOrder(audit, starts, planned, trialTypes, request.Tolerance, matchTypes[j]);
                            rejected = broken >= 0;
                            if (rejected && blame != null) blame[broken]++;
                        }
                        if (rejected)
                        {
                            foreach (int product in step.Triple) trialTypes[product] = fixedTypes[product];
                            trialFills.RemoveRange(fillCount, trialFills.Count - fillCount);
                            step = null;
                        }
                    }
                    if (step == null) break;
                    steps.Add(step);
                    current = step.Board;
                    remaining -= step.Cost;
                }
                if (steps.Count != matchTypes.Count || (!fit && Math.Abs(remaining) > request.Tolerance)) continue;
                planned.Add(budget - remaining);
                int undercut = BrokenOrder(audit, starts, planned, trialTypes, request.Tolerance, -1);
                if (undercut >= 0)
                {
                    planned.RemoveAt(k);
                    // Matches planned one after another can share moves; fit mode then aims lower.
                    if (fit && undercut == k) budget = Math.Max(0, budget - 1);
                    else if (blame != null) blame[undercut]++;
                    continue;
                }
                board = current;
                types = trialTypes;
                fills = trialFills;
                foreach (var step in steps) plan.AddRange(step.Moves);
                placed = true;
            }
            if (!placed)
            {
                planFailures[k]++;
                return null;
            }
        }

        var cells = new string[initial.Slots.Length];
        for (int c = 0; c < cells.Length; c++)
        {
            var chars = new char[initial.Slots[c].Length];
            for (int i = 0; i < chars.Length; i++)
                chars[i] = initial.Slots[c][i] < 0 ? LevelSolver.Empty : ItemTypeCatalog.Encode((ItemType)types[initial.Slots[c][i]]);
            cells[c] = new string(chars);
        }
        return new Layout { Cells = cells, Plan = plan };
    }

    // A match costing its share of the remaining budget: the last match of an Order takes the rest,
    // within tolerance; fit mode settles for less when nothing that expensive exists.
    // `types` holds the products whose type is already fixed (locked ones); `type` is the match's.
    private static Step PlanMatchNear(Board current, int remaining, int later, int tolerance, bool fit, Random random, int[] types, int type)
    {
        int desired = later == 0 ? remaining : random.Next(remaining + 1);
        var step = PlanMatch(current, desired, random, types, type);
        if (step == null && later == 0)
            for (int delta = 1; delta <= tolerance && step == null; delta++)
                step = PlanMatch(current, remaining - delta, random, types, type) ?? PlanMatch(current, remaining + delta, random, types, type);
        for (int lower = desired - 1; fit && step == null && lower >= 0; lower--)
            step = PlanMatch(current, lower, random, types, type);
        return step;
    }

    // First planned Order whose lower bound, with the types assigned so far (others unknown, so they
    // never match), falls below its planned cost; -1 if none. More types can only shorten routes, so
    // such a plan could never be proven; the rest is proven again once every type is known. With
    // `type` set, only Orders demanding that type are checked.
    private static int BrokenOrder(LevelAudit audit, List<Board> starts, List<int> planned, int[] types, int tolerance, int type)
    {
        for (int k = 0; k < planned.Count; k++)
        {
            if (type >= 0 && audit.Orders[k][type] == 0) continue;
            var slots = starts[k].Slots;
            var cells = new string[slots.Length];
            for (int c = 0; c < cells.Length; c++)
            {
                var chars = new char[slots[c].Length];
                for (int i = 0; i < chars.Length; i++)
                {
                    int product = slots[c][i];
                    chars[i] = product < 0 ? LevelSolver.Empty : types[product] < 0 ? Unknown : ItemTypeCatalog.Encode((ItemType)types[product]);
                }
                cells[c] = new string(chars);
            }
            if (LevelStepAnalysis.ClearingLowerBound(cells, audit.Orders[k]) < planned[k] - tolerance) return k;
        }
        return -1;
    }

    private static int[] LockedTypes(Request request, Board initial, int products)
    {
        var types = new int[products];
        for (int i = 0; i < types.Length; i++) types[i] = -1;
        if (request.Locked == null) return types;
        for (int c = 0; c < initial.Slots.Length; c++)
        {
            if (request.Locked[c] == null) continue;
            string authored = LevelSolver.Encode(request.Audit.Cells[c].data);
            for (int i = 0; i < initial.Slots[c].Length; i++)
                if (request.Locked[c][i] && initial.Slots[c][i] >= 0) types[initial.Slots[c][i]] = ItemTypeCatalog.Decode(authored[i]);
        }
        return types;
    }

    private static bool Fits(int[] types, int product, int type) => types[product] < 0 || types[product] == type;

    private static int Preference(int[] types, int product, int type) =>
        types[product] == type ? SameTypeRank : types[product] < 0 ? FreeRank : OtherTypeRank;

    // Every product of the triple is still free or already fixed to the match's type.
    private static bool Accepts(int[] types, int[] triple, int type)
    {
        foreach (int product in triple)
            if (types[product] >= 0 && types[product] != type) return false;
        return true;
    }

    // The authored shelf fixes the shape (lane lengths); product identities are discarded.
    private static Board InitialBoard(LevelAudit audit, out int products)
    {
        products = 0;
        var slots = new int[audit.Cells.Count][];
        for (int c = 0; c < slots.Length; c++)
        {
            var data = audit.Cells[c].data;
            int depth = 1;
            for (int lane = 0; lane < Width; lane++) depth = Math.Max(depth, data.GetStack(lane).Count);
            slots[c] = new int[depth * Width];
            for (int i = 0; i < slots[c].Length; i++)
                slots[c][i] = i / Width < data.GetStack(i % Width).Count ? products++ : -1;
        }
        return new Board(slots);
    }

    // A non-matching drop that fills a layer must not hold three products of one type.
    private static bool FormsAccidentalMatch(List<int[]> fills, int[] types, int[] committed)
    {
        foreach (var fill in fills)
        {
            if (Array.IndexOf(fill, committed[0]) < 0 && Array.IndexOf(fill, committed[1]) < 0 && Array.IndexOf(fill, committed[2]) < 0)
                continue;
            if (types[fill[0]] >= 0 && types[fill[0]] == types[fill[1]] && types[fill[1]] == types[fill[2]]) return true;
        }
        return false;
    }

    private static Step PlanMatch(Board board, int desired, Random random, int[] types, int type)
    {
        if (desired < 0) return null;
        var options = new List<Option>();
        int totalWeight = 0;
        for (int home = 0; home < board.Slots.Length; home++)
        {
            int active = board.Active(home), depth = board.Depth(home);
            for (int layer = active; layer < depth; layer++)
            {
                var onLayer = new List<int>(Width);
                for (int lane = 0; lane < Width; lane++)
                    if (board.Slots[home][layer * Width + lane] >= 0) onLayer.Add(board.Slots[home][layer * Width + lane]);
                int above = board.Count(home, active, layer);
                int keepable = 0;
                foreach (int product in onLayer) if (Fits(types, product, type)) keepable++;
                for (int kept = 0; kept <= Math.Min(2, keepable); kept++)
                {
                    // With nothing kept the layer would empty and reveal the next one, so only an
                    // emptied Cell can host a match without a kept product.
                    if (kept == 0 && layer != depth - 1) continue;
                    // Products above kept ones are blockers; the rest of the layer and the drops are free.
                    int cost = kept > 0 ? above : 0;
                    if (cost > desired) continue;
                    var option = new Option { Home = home, Layer = layer };
                    Shuffle(onLayer, random);
                    // Products fixed to this type are kept first; products fixed to another type never are.
                    // (stable, and skipped without fixed products, so unlocked runs draw exactly as before).
                    if (onLayer.Exists(product => types[product] >= 0))
                    {
                        var ordered = new List<int>(onLayer);
                        onLayer.Clear();
                        for (int rank = SameTypeRank; rank <= OtherTypeRank; rank++)
                            foreach (int product in ordered) if (Preference(types, product, type) == rank) onLayer.Add(product);
                    }
                    option.Kept.AddRange(onLayer.GetRange(0, kept));
                    int dig = PickIncoming(board, home, Width - kept, desired - cost, random, option.Incoming, out int parkedFromDig, types, type);
                    if (dig < 0) continue;
                    option.Cost = cost + dig;
                    if (above + (onLayer.Count - kept) + parkedFromDig > ParkingCapacity(board, home, option.Incoming)) continue;
                    option.Weight = (kept == 2 ? PairWeight : kept == 1 ? SingleWeight : EmptyCellWeight) * (layer > active ? BuriedBonus : 1);
                    totalWeight += option.Weight;
                    options.Add(option);
                }
            }
        }
        if (options.Count == 0) return null;
        int roll = random.Next(totalWeight);
        foreach (var option in options)
        {
            roll -= option.Weight;
            if (roll < 0) return Execute(board, option, random);
        }
        return null;
    }

    // Chooses products from other Cells whose digging costs exactly `dig` clearing moves; returns -1 if
    // none. `parked` counts the dug products that do not go home.
    private static int PickIncoming(Board board, int home, int count, int dig, Random random, List<int> chosen, out int parked, int[] types, int type)
    {
        parked = 0;
        var reachable = new List<(int product, int cell, int layer, int cost)>();
        int preferred = 0;
        for (int c = 0; c < board.Slots.Length; c++)
        {
            if (c == home) continue;
            int active = board.Active(c);
            for (int i = active * Width; i < board.Slots[c].Length; i++)
            {
                int product = board.Slots[c][i];
                if (product < 0 || !Fits(types, product, type)) continue;
                int cost = board.Count(c, active, i / Width);
                if (cost > dig) continue;
                // Products fixed to this type go first so the sample always takes them.
                if (types[product] == type) reachable.Insert(preferred++, (product, c, i / Width, cost));
                else reachable.Add((product, c, i / Width, cost));
            }
        }
        if (reachable.Count < count) return -1;
        var pick = new List<(int product, int cell, int layer, int cost)>(count);
        for (int draw = 0; draw < IncomingDraws; draw++)
        {
            // Partial Fisher-Yates: the first `count` entries become a uniform sample without repeats,
            // after the fixed products of this type.
            pick.Clear();
            for (int n = 0; n < count; n++)
            {
                int j = n < preferred ? n + random.Next(preferred - n) : n + random.Next(reachable.Count - n);
                (reachable[n], reachable[j]) = (reachable[j], reachable[n]);
                pick.Add(reachable[n]);
            }
            if (DigCost(pick, out parked) == dig)
            {
                chosen.Clear();
                foreach (var p in pick) chosen.Add(p.product);
                return dig;
            }
        }
        return -1;
    }

    // Per source Cell: every product above its deepest chosen product is a blocker, a chosen one too
    // (it uncovers the next); the chosen ones above go straight home instead of being parked.
    private static int DigCost(List<(int product, int cell, int layer, int cost)> pick, out int parked)
    {
        int total = 0;
        parked = 0;
        foreach (var p in pick)
        {
            bool deepest = true;
            foreach (var q in pick)
                if (q.cell == p.cell && (q.layer > p.layer || (q.layer == p.layer && q.product > p.product))) deepest = false;
            if (!deepest) continue;
            int chosenAbove = 0;
            foreach (var q in pick)
                if (q.cell == p.cell && q.layer < p.layer) chosenAbove++;
            total += p.cost;
            parked += p.cost - chosenAbove;
        }
        return total;
    }

    private static int ParkingCapacity(Board board, int home, List<int> incoming)
    {
        int capacity = 0;
        for (int c = 0; c < board.Slots.Length; c++)
            if (c != home && !Holds(board, c, incoming)) capacity += board.FreeLanes(c);
        return capacity;
    }

    private static bool Holds(Board board, int cell, List<int> products)
    {
        foreach (int product in board.Slots[cell])
            if (product >= 0 && products.Contains(product)) return true;
        return false;
    }

    private static Step Execute(Board source, Option option, Random random)
    {
        var step = new Step { Board = source.Clone(), Cost = option.Cost };
        var board = step.Board;
        int home = option.Home;
        var sources = new List<int>();
        for (int c = 0; c < board.Slots.Length; c++)
            if (c != home && Holds(board, c, option.Incoming)) sources.Add(c);

        // Clear the home Cell down to the match layer, then the layer's unused products.
        while (board.Active(home) < option.Layer)
            if (!ParkActiveLayer(step, home, home, sources, null, random)) return null;
        if (!ParkActiveLayer(step, home, home, sources, option.Kept, random)) return null;

        // Dig every source Cell; chosen products go straight home.
        Shuffle(sources, random);
        foreach (int cell in sources)
        {
            while (true)
            {
                int layer = board.Active(cell);
                bool deeper = false;
                for (int i = (layer + 1) * Width; i < board.Slots[cell].Length; i++)
                    if (board.Slots[cell][i] >= 0 && option.Incoming.Contains(board.Slots[cell][i])) deeper = true;
                for (int lane = 0; lane < Width; lane++)
                {
                    int product = board.Slots[cell][layer * Width + lane];
                    if (product < 0) continue;
                    if (option.Incoming.Contains(product)) MoveHome(step, cell, lane, home, random);
                    else if (deeper && !Park(step, cell, lane, home, sources, random)) return null;
                }
                if (!deeper) break;
            }
        }
        if (step.Triple == null) return null;
        return step;
    }

    private static bool ParkActiveLayer(Step step, int cell, int home, List<int> sources, List<int> keep, Random random)
    {
        var board = step.Board;
        int layer = board.Active(cell);
        for (int lane = 0; lane < Width; lane++)
        {
            int product = board.Slots[cell][layer * Width + lane];
            if (product < 0 || (keep != null && keep.Contains(product))) continue;
            if (!Park(step, cell, lane, home, sources, random)) return false;
        }
        return true;
    }

    private static bool Park(Step step, int cell, int lane, int home, List<int> sources, Random random)
    {
        var board = step.Board;
        var targets = new List<int>();
        for (int c = 0; c < board.Slots.Length; c++)
            if (c != home && c != cell && !sources.Contains(c) && board.FreeLanes(c) > 0) targets.Add(c);
        if (targets.Count == 0) return false;
        int target = targets[random.Next(targets.Count)];
        int dropped = Transfer(step, cell, lane, target, random);
        int layer = board.Active(target);
        if (board.FreeLanes(target) == 0)
            step.Fills.Add(new[] { board.Slots[target][layer * Width], board.Slots[target][layer * Width + 1], board.Slots[target][layer * Width + 2] });
        return dropped >= 0;
    }

    // The home layer has exactly as many free lanes as incoming products, so the drop that fills it
    // is the last one and completes the planned triple, which LevelSolver then matches.
    private static void MoveHome(Step step, int cell, int lane, int home, Random random)
    {
        var board = step.Board;
        Transfer(step, cell, lane, home, random);
        if (board.FreeLanes(home) != 0) return;
        int layer = board.Active(home);
        step.Triple = new[] { board.Slots[home][layer * Width], board.Slots[home][layer * Width + 1], board.Slots[home][layer * Width + 2] };
        for (int i = 0; i < Width; i++) board.Slots[home][layer * Width + i] = -1;
    }

    private static int Transfer(Step step, int fromCell, int fromLane, int toCell, Random random)
    {
        var board = step.Board;
        int fromLayer = board.Active(fromCell), toLayer = board.Active(toCell);
        var free = new List<int>(Width);
        for (int lane = 0; lane < Width; lane++)
            if (board.Slots[toCell][toLayer * Width + lane] < 0) free.Add(lane);
        if (free.Count == 0) return -1;
        int toLane = free[random.Next(free.Count)];
        board.Slots[toCell][toLayer * Width + toLane] = board.Slots[fromCell][fromLayer * Width + fromLane];
        board.Slots[fromCell][fromLayer * Width + fromLane] = -1;
        step.Moves.Add(new LevelSolver.Move(fromCell * Width + fromLane, toCell * Width + toLane));
        return toLane;
    }

    private static void Shuffle<T>(List<T> values, Random random)
    {
        for (int i = values.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (values[i], values[j]) = (values[j], values[i]);
        }
    }
}
