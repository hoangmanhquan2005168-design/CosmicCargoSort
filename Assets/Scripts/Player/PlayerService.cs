using System;
using System.Globalization;
using UnityEngine;

namespace CosmicCargo.Player
{
    public enum PlayerResult
    {
        Applied, Unchanged, Duplicate, Conflict, Ineligible, Invalid, MissingLevel, Locked, Insufficient, SaveFailed, Unavailable
    }

    public enum LevelAccess { Unavailable, Locked, Playable }

    public sealed class PlayerEconomyPolicy
    {
        public readonly int MaxHearts, HeartPeriodSeconds;
        public readonly int StartingCoins;
        public readonly bool ChargeOnFailure;
        public readonly bool EnforceBoosterMilestones;
        private readonly Func<int, int> firstWinCoins;

        public PlayerEconomyPolicy(int maxHearts, int heartPeriodSeconds, Func<int, int> firstWinCoins = null,
            int startingCoins = 0, bool chargeOnFailure = false, bool enforceBoosterMilestones = true)
        {
            if (maxHearts < 1) throw new ArgumentOutOfRangeException(nameof(maxHearts));
            if (heartPeriodSeconds < 0) throw new ArgumentOutOfRangeException(nameof(heartPeriodSeconds));
            if (startingCoins < 0) throw new ArgumentOutOfRangeException(nameof(startingCoins));
            MaxHearts = maxHearts;
            HeartPeriodSeconds = heartPeriodSeconds;
            this.firstWinCoins = firstWinCoins;
            StartingCoins = startingCoins;
            ChargeOnFailure = chargeOnFailure;
            EnforceBoosterMilestones = enforceBoosterMilestones;
        }

        internal int FirstWinCoins(int levelId) => firstWinCoins?.Invoke(levelId) ?? 0;
    }

    /// <summary>Main-thread authority for the local player profile. Only durable changes are published.</summary>
    public sealed partial class PlayerService
    {
        private const long MaxUnixSeconds = 253402300799L;
        private readonly LevelCatalog catalog;
        private readonly PlayerEconomyPolicy policy;
        private readonly Func<long> utcSeconds;
        private readonly PlayerSaveStore store;
        private PlayerSave state;

        public PlayerService(string directory, LevelCatalog catalog, PlayerEconomyPolicy policy, Func<long> utcSeconds)
            : this(new PlayerSaveStore(directory), catalog, policy, utcSeconds)
        {
        }

        internal PlayerService(PlayerSaveStore store, LevelCatalog catalog, PlayerEconomyPolicy policy,
            Func<long> utcSeconds, (PlayerSave save, SaveLoadStatus status)? preloaded = null)
        {
            this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
            this.policy = policy ?? throw new ArgumentNullException(nameof(policy));
            this.utcSeconds = utcSeconds ?? throw new ArgumentNullException(nameof(utcSeconds));
            this.store = store;
            var loaded = preloaded ?? store.Load();
            state = loaded.save ?? new PlayerSave
            {
                hearts = policy.MaxHearts,
                coins = loaded.status == SaveLoadStatus.FirstLaunch ? policy.StartingCoins : 0
            };
            LoadStatus = loaded.status;
            if (LoadStatus == SaveLoadStatus.FirstLaunch && policy.StartingCoins > 0)
                Commit(state.Copy());
        }

        public SaveLoadStatus LoadStatus { get; }
        public string LastSaveError => store.LastError;
        public bool CanWrite => LoadStatus != SaveLoadStatus.NewerVersion && LoadStatus != SaveLoadStatus.Corrupt &&
                                LoadStatus != SaveLoadStatus.Unavailable;
        public long Revision => state.revision;
        public int Coins => state.coins;
        public int Hearts => Math.Min(state.hearts, MaxHearts);
        public int MaxHearts => policy.MaxHearts;
        public event Action Changed;
        public event Action<BoosterKind> BoosterUnlocked;

        public bool CanAfford(int amount) => amount > 0 && state.coins >= amount;
        public bool CanStartLevel => !policy.ChargeOnFailure || Hearts > 0;
        public int BoosterQuantity(BoosterKind kind) => BoosterEconomy.IsValid(kind) ? state.boosters[(int)kind] : 0;

        public bool IsBoosterUnlocked(BoosterKind kind) => IsBoosterUnlocked(state, kind);

        private bool IsBoosterUnlocked(PlayerSave profile, BoosterKind kind)
        {
            if (!BoosterEconomy.IsValid(kind)) return false;
            if (!policy.EnforceBoosterMilestones) return true;
            int unlock = OnboardingMilestones.UnlockLevel(kind);
            return catalog.HasContent(unlock) &&
                profile.levels.Exists(level => level.levelId >= unlock - 1 && catalog.HasContent(level.levelId));
        }

        internal bool CanUseBoosterInRun(BoosterKind kind, int levelId) => IsBoosterUnlocked(kind) &&
            (!policy.EnforceBoosterMilestones || levelId >= OnboardingMilestones.UnlockLevel(kind));

        internal bool CanUseBoosterTutorial(BoosterKind kind, int levelId)
        {
            if (!CanWrite || !CanUseBoosterInRun(kind, levelId)) return false;
            return (GetTutorialProgress(OnboardingMilestones.BoosterTutorialFreeUseId(kind)) &
                TutorialProgress.FreeUseConsumed) == 0;
        }

        public TutorialProgress GetTutorialProgress(string id) =>
            id != null && state.onboarding.TryGetValue(id, out var progress) ? progress : TutorialProgress.None;

        internal PlayerResult RecordTutorial(string id, TutorialProgress flag)
        {
            if (!PlayerSave.ValidClaimId(id) || (flag != TutorialProgress.Introduced &&
                flag != TutorialProgress.Completed && flag != TutorialProgress.Skipped)) return PlayerResult.Invalid;
            var existing = GetTutorialProgress(id);
            if ((existing & flag) != 0 ||
                (flag != TutorialProgress.Introduced && (existing & (TutorialProgress.Completed | TutorialProgress.Skipped)) != 0))
                return PlayerResult.Unchanged;
            var next = state.Copy();
            next.onboarding[id] = existing | flag;
            return Commit(next);
        }

        public PlayerResult PurchaseBooster(BoosterKind kind, string purchaseId)
        {
            if (!BoosterEconomy.IsValid(kind) || !PlayerSave.ValidClaimId(purchaseId)) return PlayerResult.Invalid;
            int price = BoosterEconomy.Price(kind);
            int receipt = state.claims.FindIndex(claim => claim.source == RewardSource.BoosterPurchase && claim.id == purchaseId);
            if (receipt >= 0)
                return state.claims[receipt].booster == kind ? PlayerResult.Duplicate : PlayerResult.Conflict;
            if (!IsBoosterUnlocked(kind)) return PlayerResult.Locked;
            if (!CanAfford(price)) return PlayerResult.Insufficient;
            if (BoosterQuantity(kind) == int.MaxValue) return PlayerResult.Invalid;
            var next = state.Copy();
            next.boosters[(int)kind]++;
            ApplyCoins(next, RewardSource.BoosterPurchase, purchaseId, -price, kind);
            return Commit(next);
        }

        // Called only after the scene prepares a valid synchronous operation under its input lock.
        internal PlayerResult ConsumeBooster(BoosterKind kind, Action applyPreparedMove, int levelId = 0)
        {
            if (!BoosterEconomy.IsValid(kind)) return PlayerResult.Invalid;
            if (!CanUseBoosterInRun(kind, levelId)) return PlayerResult.Locked;
            if (BoosterQuantity(kind) == 0) return PlayerResult.Insufficient;
            var next = state.Copy();
            next.boosters[(int)kind]--;
            if (policy.EnforceBoosterMilestones)
                next.onboarding[OnboardingMilestones.BoosterUseId(kind)] = TutorialProgress.FirstUsed;
            return Commit(next, applyPreparedMove);
        }

        // Tutorial activation is a real booster operation, but its first activation is granted
        // by onboarding and must not consume the player's inventory. The marker is durable so
        // restart/exit cannot be used to repeat the free charge.
        internal PlayerResult ConsumeBoosterTutorial(BoosterKind kind, Action applyPreparedMove, int levelId = 0)
        {
            if (!CanUseBoosterTutorial(kind, levelId)) return PlayerResult.Locked;
            string id = OnboardingMilestones.BoosterTutorialFreeUseId(kind);
            var next = state.Copy();
            next.onboarding[id] = GetTutorialProgress(id) | TutorialProgress.FreeUseConsumed;
            // The onboarding interaction is still the player's first real use for tutorial
            // analytics and replay gating; only the inventory quantity remains untouched.
            next.onboarding[OnboardingMilestones.BoosterUseId(kind)] = TutorialProgress.FirstUsed;
            return Commit(next, applyPreparedMove);
        }

        public PlayerResult RecordFailedAttempt(string attemptId)
        {
            if (!PlayerSave.ValidClaimId(attemptId)) return PlayerResult.Invalid;
            if (!policy.ChargeOnFailure) return PlayerResult.Unchanged;
            if (state.failedAttempts.Contains(attemptId)) return PlayerResult.Duplicate;
            var next = state.Copy();
            var now = Now();
            AdvanceHearts(next, now);
            if (next.hearts == MaxHearts && policy.HeartPeriodSeconds > 0)
                next.heartAnchorUtc = Math.Max(next.heartAnchorUtc, now);
            if (next.hearts > 0) next.hearts--;
            next.failedAttempts.Add(attemptId);
            return Commit(next);
        }

        public LevelBest? BestFor(int levelId)
        {
            int index = state.levels.FindIndex(level => level.levelId == levelId);
            return index >= 0 ? state.levels[index] : (LevelBest?)null;
        }

        internal bool HasApprovedBest(int levelId, int minimumStars = 1) =>
            catalog.HasContent(levelId) && BestFor(levelId)?.bestStars >= minimumStars;

        public LevelAccess AccessTo(int levelId)
        {
            int index = catalog.IndexOf(levelId);
            if (index < 0 || !catalog.At(index).data) return LevelAccess.Unavailable;
            for (int i = 0; i < index; i++)
            {
                var previous = catalog.At(i);
                if (!previous.data || !BestFor(previous.id).HasValue) return LevelAccess.Locked;
            }
            return LevelAccess.Playable;
        }

        public int HighestPlayableLevel
        {
            get
            {
                int highest = 0;
                for (int i = 0; i < catalog.Count; i++)
                {
                    var entry = catalog.At(i);
                    if (!entry.data) break;
                    highest = entry.id;
                    if (!BestFor(entry.id).HasValue) break;
                }
                return highest;
            }
        }

        public bool TryGetPlayableLevel(int levelId, out LevelData level)
        {
            level = AccessTo(levelId) == LevelAccess.Playable ? catalog.At(catalog.IndexOf(levelId)).data : null;
            return level != null;
        }

        public bool IsCatalogComplete
        {
            get
            {
                if (catalog.Count == 0) return false;
                var last = catalog.At(catalog.Count - 1);
                return HighestPlayableLevel == last.id && HasApprovedBest(last.id);
            }
        }

        internal int NextPlayableLevelAfter(int levelId)
        {
            int index = catalog.IndexOf(levelId) + 1;
            if (index <= 0 || index >= catalog.Count) return 0;
            int next = catalog.At(index).id;
            return AccessTo(next) == LevelAccess.Playable ? next : 0;
        }

        internal bool TryGetWinBonus(int levelId, out int baseCoins, out int multiplier)
        {
            string id = levelId.ToString(CultureInfo.InvariantCulture);
            baseCoins = state.claims.Find(claim => claim.source == RewardSource.LevelCompletion && claim.id == id).delta;
            int bonus = state.claims.Find(claim => claim.source == RewardSource.LevelWinBonus && claim.id == id).delta;
            multiplier = baseCoins > 0 && bonus > 0 ? 1 + bonus / baseCoins : 0;
            return HasApprovedBest(levelId) && baseCoins > 0;
        }

        internal PlayerResult ClaimWinBonus(int levelId, int multiplier)
        {
            if (multiplier < 2 || multiplier > 5) return PlayerResult.Invalid;
            if (!TryGetWinBonus(levelId, out int baseCoins, out int claimed)) return PlayerResult.Ineligible;
            if (claimed != 0) return PlayerResult.Duplicate;
            if (baseCoins > int.MaxValue / multiplier) return PlayerResult.Invalid;
            return TransactCoins(RewardSource.LevelWinBonus, levelId.ToString(CultureInfo.InvariantCulture),
                baseCoins * (multiplier - 1));
        }

        public PlayerResult CompleteLevel(int levelId, int stars, int elapsedMs)
        {
            if (levelId < 1 || stars < 1 || stars > 3 || elapsedMs < 0) return PlayerResult.Invalid;
            var access = AccessTo(levelId);
            if (access == LevelAccess.Unavailable) return PlayerResult.MissingLevel;
            if (access == LevelAccess.Locked) return PlayerResult.Locked;

            int index = state.levels.FindIndex(level => level.levelId == levelId);
            var next = state.Copy();
            if (index >= 0)
            {
                var best = next.levels[index];
                int bestStars = Math.Max(stars, best.bestStars);
                int bestTime = best.bestTimeMs < 0 ? elapsedMs : Math.Min(elapsedMs, best.bestTimeMs);
                if (best.bestStars == bestStars && best.bestTimeMs == bestTime) return PlayerResult.Unchanged;
                best.bestStars = bestStars;
                best.bestTimeMs = bestTime;
                next.levels[index] = best;
            }
            else
            {
                int award = policy.FirstWinCoins(levelId);
                if (award < 0 || next.coins > int.MaxValue - award) return PlayerResult.Invalid;
                string claimId = levelId.ToString(CultureInfo.InvariantCulture);
                if (next.claims.Exists(claim => claim.source == RewardSource.LevelCompletion && claim.id == claimId))
                    return PlayerResult.Conflict;
                next.levels.Add(new LevelBest { levelId = levelId, bestStars = stars, bestTimeMs = elapsedMs });
                if (award > 0) ApplyCoins(next, RewardSource.LevelCompletion, claimId, award);
            }
            return Commit(next);
        }

        // Approved adapters validate eligibility before submitting a stable claim ID.
        public PlayerResult GrantCoins(RewardSource source, string claimId, int amount, bool eligible)
        {
            if (source == RewardSource.ApprovedGrant && claimId == LevelChestReceipt) return PlayerResult.Invalid;
            if (!Enum.IsDefined(typeof(RewardSource), source) || source == RewardSource.LevelCompletion ||
                source == RewardSource.LevelWinBonus || source == RewardSource.ShopSpend ||
                source == RewardSource.BoosterPurchase || amount <= 0) return PlayerResult.Invalid;
            if (!eligible) return PlayerResult.Ineligible;
            return TransactCoins(source, claimId, amount);
        }

        public PlayerResult SpendCoins(string purchaseId, int amount)
        {
            if (amount <= 0) return PlayerResult.Invalid;
            return TransactCoins(RewardSource.ShopSpend, purchaseId, -amount);
        }

        private PlayerResult TransactCoins(RewardSource source, string id, int delta)
        {
            if (!PlayerSave.ValidClaimId(id)) return PlayerResult.Invalid;
            int receipt = state.claims.FindIndex(claim => claim.source == source && claim.id == id);
            if (receipt >= 0) return state.claims[receipt].delta == delta ? PlayerResult.Duplicate : PlayerResult.Conflict;
            long balance = (long)state.coins + delta;
            if (balance < 0) return PlayerResult.Insufficient;
            if (balance > int.MaxValue) return PlayerResult.Invalid;
            var next = state.Copy();
            ApplyCoins(next, source, id, delta);
            return Commit(next);
        }

        private void ApplyCoins(PlayerSave next, RewardSource source, string id, int delta, BoosterKind? booster = null)
        {
            next.coins += delta;
            next.claims.Add(new CoinTransaction { source = source, id = id, delta = delta, utc = Now(), booster = booster });
        }

        public int? SecondsToNextHeart
        {
            get
            {
                int period = policy.HeartPeriodSeconds;
                if (Hearts >= MaxHearts || period == 0) return null;
                if (!ValidAnchor(state.heartAnchorUtc)) return period;
                long elapsed = Math.Max(0, Now() - state.heartAnchorUtc);
                return (int)Math.Max(0, period - elapsed);
            }
        }

        public PlayerResult SpendHearts(int amount)
        {
            if (amount <= 0 || amount > MaxHearts) return PlayerResult.Invalid;
            var next = state.Copy();
            long now = Now();
            AdvanceHearts(next, now);
            if (next.hearts < amount) return PlayerResult.Insufficient;
            bool wasFull = next.hearts == MaxHearts;
            next.hearts -= amount;
            if (wasFull && policy.HeartPeriodSeconds > 0)
                next.heartAnchorUtc = Math.Max(next.heartAnchorUtc, now);
            return Commit(next);
        }

        public PlayerResult ReconcileHearts()
        {
            if (!CanWrite) return PlayerResult.Unavailable;
            if (state.hearts == MaxHearts && (state.heartAnchorUtc == 0 ||
                (policy.HeartPeriodSeconds > 0 && ValidAnchor(state.heartAnchorUtc)))) return PlayerResult.Unchanged;
            if (state.hearts < MaxHearts && SecondsToNextHeart is int remaining && remaining > 0 &&
                ValidAnchor(state.heartAnchorUtc)) return PlayerResult.Unchanged;
            if (policy.HeartPeriodSeconds == 0 && state.hearts <= MaxHearts && state.heartAnchorUtc == 0)
                return PlayerResult.Unchanged;
            var next = state.Copy();
            AdvanceHearts(next, Now());
            return next.hearts == state.hearts && next.heartAnchorUtc == state.heartAnchorUtc
                ? PlayerResult.Unchanged : Commit(next);
        }

        private long Now() => Math.Min(MaxUnixSeconds - policy.HeartPeriodSeconds, Math.Max(1, utcSeconds()));
        private bool ValidAnchor(long value) => value > 0 && value <= MaxUnixSeconds - policy.HeartPeriodSeconds;

        private void AdvanceHearts(PlayerSave next, long now)
        {
            int period = policy.HeartPeriodSeconds;
            next.hearts = Math.Min(next.hearts, MaxHearts);
            if (period == 0)
            {
                next.heartAnchorUtc = 0;
                return;
            }
            if (next.hearts == MaxHearts)
            {
                if (!ValidAnchor(next.heartAnchorUtc)) next.heartAnchorUtc = 0;
                return;
            }
            if (!ValidAnchor(next.heartAnchorUtc))
            {
                next.heartAnchorUtc = now;
                return;
            }
            long elapsedPeriods = Math.Max(0, now - next.heartAnchorUtc) / period;
            int refill = (int)Math.Min(MaxHearts - next.hearts, elapsedPeriods);
            next.hearts += refill;
            // Retain the last clock floor when full. Spending after a rollback cannot start an earlier timer.
            next.heartAnchorUtc = next.hearts == MaxHearts ? now : next.heartAnchorUtc + (long)refill * period;
        }

        private PlayerResult Commit(PlayerSave next, Action applyPreparedMove = null)
        {
            if (!CanWrite) return PlayerResult.Unavailable;
            if (state.revision == long.MaxValue) return PlayerResult.SaveFailed;
            next.revision = state.revision + 1;
            if (!store.Publish(next)) return PlayerResult.SaveFailed;
            var previous = state;
            state = next;
            applyPreparedMove?.Invoke();
            if (policy.EnforceBoosterMilestones && next.levels.Count != previous.levels.Count)
                for (int i = 0; i < BoosterEconomy.Count; i++)
                {
                    var kind = (BoosterKind)i;
                    if (IsBoosterUnlocked(previous, kind) || !IsBoosterUnlocked(next, kind)) continue;
                    LearningEvents.Report("BoosterUnlocked", OnboardingMilestones.UnlockLevel(kind), value: i);
                    if (BoosterUnlocked != null)
                        foreach (Action<BoosterKind> observer in BoosterUnlocked.GetInvocationList())
                            try { observer(kind); }
                            catch (Exception exception) { Debug.LogException(exception); }
                }
            var observers = Changed;
            if (observers != null)
                foreach (Action observer in observers.GetInvocationList())
                    try { observer(); }
                    catch (Exception exception) { Debug.LogException(exception); }
            return PlayerResult.Applied;
        }
    }
}
