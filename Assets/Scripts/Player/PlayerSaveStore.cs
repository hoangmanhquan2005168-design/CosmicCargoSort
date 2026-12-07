using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace CosmicCargo.Player
{
    public enum SaveLoadStatus { FirstLaunch, Loaded, Migrated, Recovered, Corrupt, NewerVersion, Unavailable }
    public enum RewardSource { LevelCompletion, DailyReward, Achievement, RewardedAd, ApprovedGrant, ShopSpend, BoosterPurchase, LevelWinBonus }

    public struct LevelBest
    {
        [JsonProperty(Required = Required.Always)] public int levelId;
        [JsonProperty(Required = Required.Always)] public int bestStars;
        [JsonProperty(Required = Required.Always)] public int bestTimeMs;
    }

    internal struct CoinTransaction
    {
        [JsonProperty(Required = Required.Always)] public RewardSource source;
        [JsonProperty(Required = Required.Always)] public string id;
        [JsonProperty(Required = Required.Always)] public int delta;
        [JsonProperty(Required = Required.Always)] public long utc;
        public BoosterKind? booster;
    }

    internal sealed class PlayerSave
    {
        public const int CurrentVersion = 5;
        [JsonProperty(Required = Required.Always)] public int version = CurrentVersion;
        [JsonProperty(Required = Required.Always)] public long revision;
        [JsonProperty(Required = Required.Always)] public int coins;
        [JsonProperty(Required = Required.Always)] public int hearts;
        [JsonProperty(Required = Required.Always)] public long heartAnchorUtc;
        [JsonProperty(Required = Required.Always)] public List<LevelBest> levels = new List<LevelBest>();
        [JsonProperty(Required = Required.Always)] public List<CoinTransaction> claims = new List<CoinTransaction>();
        [JsonProperty(Required = Required.Always)] public int[] boosters = BoosterEconomy.InitialInventory();
        [JsonProperty(Required = Required.Always)] public List<string> failedAttempts = new List<string>();
        [JsonProperty(Required = Required.Always)] public Dictionary<string, TutorialProgress> onboarding =
            new Dictionary<string, TutorialProgress>(StringComparer.Ordinal);
        [JsonProperty(Required = Required.Always)] public long dailyLastDay = -1;
        [JsonProperty(Required = Required.Always)] public int dailyClaims;

        public PlayerSave Copy()
        {
            var copy = (PlayerSave)MemberwiseClone();
            copy.levels = new List<LevelBest>(levels);
            copy.claims = new List<CoinTransaction>(claims);
            copy.boosters = (int[])boosters.Clone();
            copy.failedAttempts = new List<string>(failedAttempts);
            copy.onboarding = new Dictionary<string, TutorialProgress>(onboarding, StringComparer.Ordinal);
            return copy;
        }

        public bool IsValid()
        {
            if (version != CurrentVersion || revision < 1 || coins < 0 || hearts < 0 || levels == null || claims == null)
                return false;
            if (dailyClaims < 0 || dailyClaims > DailyRewardConfig.Days ||
                dailyLastDay < -1 || dailyLastDay > DailyRewardConfig.MaxUtcDay ||
                (dailyClaims == 0) != (dailyLastDay == -1)) return false;
            if (boosters == null || boosters.Length != BoosterEconomy.Count || boosters.Any(quantity => quantity < 0) ||
                failedAttempts == null || failedAttempts.Any(id => !ValidClaimId(id)) ||
                failedAttempts.Distinct(StringComparer.Ordinal).Count() != failedAttempts.Count) return false;
            const TutorialProgress allowed = TutorialProgress.Introduced | TutorialProgress.Completed |
                TutorialProgress.Skipped | TutorialProgress.FirstUsed | TutorialProgress.FreeUseConsumed;
            if (onboarding == null || onboarding.Any(entry => !ValidClaimId(entry.Key) ||
                entry.Value == TutorialProgress.None || (entry.Value & ~allowed) != 0 ||
                (entry.Value & (TutorialProgress.Completed | TutorialProgress.Skipped)) ==
                    (TutorialProgress.Completed | TutorialProgress.Skipped))) return false;
            var completed = new HashSet<int>();
            foreach (var level in levels)
                if (level.levelId < 1 || level.bestStars < 1 || level.bestStars > 3 ||
                    level.bestTimeMs < -1 || !completed.Add(level.levelId)) return false;
            var receipts = new HashSet<(RewardSource, string)>();
            foreach (var claim in claims)
                if (!Enum.IsDefined(typeof(RewardSource), claim.source) || !ValidClaimId(claim.id) ||
                    (claim.source == RewardSource.ShopSpend || claim.source == RewardSource.BoosterPurchase ? claim.delta >= 0 : claim.delta <= 0) ||
                    (claim.source == RewardSource.BoosterPurchase ? !claim.booster.HasValue || !BoosterEconomy.IsValid(claim.booster.Value) : claim.booster.HasValue) ||
                    !receipts.Add((claim.source, claim.id))) return false;
            return true;
        }

        internal static bool ValidClaimId(string id) => !string.IsNullOrWhiteSpace(id) && id.Length <= 128;
    }

    // One writer per profile. Publish only to the inactive slot, so a failed save leaves the current slot intact.
    internal sealed class PlayerSaveStore
    {
        private readonly string directory;
        private int activeSlot = -1;
        public string LastError { get; private set; }

        public PlayerSaveStore(string directory) => this.directory = directory;
        private string Slot(int index) => Path.Combine(directory, $"player-{index}.json");

        public (PlayerSave save, SaveLoadStatus status) Load()
        {
            var slots = new (PlayerSave save, SaveLoadStatus status)[2];
            for (int i = 0; i < slots.Length; i++)
                slots[i] = ReadSlot(Slot(i));

            if (slots.Any(slot => slot.status == SaveLoadStatus.NewerVersion))
                return (null, SaveLoadStatus.NewerVersion);
            if (slots.Any(slot => slot.status == SaveLoadStatus.Unavailable))
                return (null, SaveLoadStatus.Unavailable);

            activeSlot = -1;
            for (int i = 0; i < slots.Length; i++)
                if (slots[i].save != null && (activeSlot < 0 || slots[i].save.revision > slots[activeSlot].save.revision))
                    activeSlot = i;
            bool damaged = slots.Any(slot => slot.status == SaveLoadStatus.Corrupt);
            return activeSlot >= 0
                ? (slots[activeSlot].save, damaged ? SaveLoadStatus.Recovered : slots[activeSlot].status)
                : (null, damaged ? SaveLoadStatus.Corrupt : SaveLoadStatus.FirstLaunch);
        }

        private (PlayerSave save, SaveLoadStatus status) ReadSlot(string path)
        {
            try
            {
                var json = JObject.Parse(File.ReadAllText(path, Encoding.UTF8),
                    new JsonLoadSettings { DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error });
                var schema = json["version"];
                if (schema?.Type != JTokenType.Integer) return (null, SaveLoadStatus.Corrupt);
                long version = schema.ToObject<long>();
                if (version > PlayerSave.CurrentVersion) return (null, SaveLoadStatus.NewerVersion);
                if (version < 1) return (null, SaveLoadStatus.Corrupt);
                if (version == 1)
                {
                    var oldAnchor = json["heartStartedUtc"];
                    if (oldAnchor == null || !(json["levels"] is JArray levels)) return (null, SaveLoadStatus.Corrupt);
                    json["heartAnchorUtc"] = oldAnchor.DeepClone();
                    foreach (var level in levels)
                    {
                        if (!(level is JObject record)) return (null, SaveLoadStatus.Corrupt);
                        record["bestTimeMs"] = -1;
                    }
                }
                if (version < 3)
                {
                    json["boosters"] = JArray.FromObject(BoosterEconomy.InitialInventory());
                    json["failedAttempts"] = new JArray();
                }
                if (version < 4)
                    json["onboarding"] = new JObject();
                if (version < 5)
                {
                    json["dailyLastDay"] = -1;
                    json["dailyClaims"] = 0;
                    json["version"] = PlayerSave.CurrentVersion;
                }

                var save = json.ToObject<PlayerSave>();
                return save != null && save.IsValid()
                    ? (save, version < PlayerSave.CurrentVersion ? SaveLoadStatus.Migrated : SaveLoadStatus.Loaded)
                    : (null, SaveLoadStatus.Corrupt);
            }
            catch (FileNotFoundException) { return (null, SaveLoadStatus.FirstLaunch); }
            catch (DirectoryNotFoundException) { return (null, SaveLoadStatus.FirstLaunch); }
            catch (JsonException) { return (null, SaveLoadStatus.Corrupt); }
            catch (OverflowException) { return (null, SaveLoadStatus.Corrupt); }
            catch (IOException e) { LastError = e.GetType().Name; return (null, SaveLoadStatus.Unavailable); }
            catch (UnauthorizedAccessException e) { LastError = e.GetType().Name; return (null, SaveLoadStatus.Unavailable); }
        }

        public bool Publish(PlayerSave next)
        {
            int target = activeSlot == 0 ? 1 : 0;
            string staged = Path.Combine(directory, "player.pending");
            try
            {
                Directory.CreateDirectory(directory);
                var bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(next));
                using (var stream = new FileStream(staged, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                string inactive = Slot(target);
                if (File.Exists(inactive)) File.Delete(inactive);
                File.Move(staged, inactive);
                activeSlot = target;
                LastError = null;
                return true;
            }
            catch (IOException e) { LastError = e.GetType().Name; return false; }
            catch (UnauthorizedAccessException e) { LastError = e.GetType().Name; return false; }
        }
    }
}
