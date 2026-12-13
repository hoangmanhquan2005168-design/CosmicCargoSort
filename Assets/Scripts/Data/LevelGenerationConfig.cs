using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Designer-owned contract for the first-ten level generator. The asset is
/// data only; generation lives in the Editor assembly and never runs in a
/// player build.
/// </summary>
[CreateAssetMenu(fileName = "LevelGenerationConfig", menuName = "Game/Level Generation Config")]
public sealed class LevelGenerationConfig : ScriptableObject
{
    public string modelVersion = "V1.0";
    public string generatorVersion = "1.0.0";
    public int baseSeed = 20261201;
    public int maxAttempts = 200;
    public int solverStateBudget = 100000;
    public int solverTimeBudgetMs = 2000;
    public int retryStateBudget = 500000;
    public int retryTimeBudgetMs = 10000;
    public float difficultyTolerance = 5f;

    [Header("Production envelope")]
    public int maxRows = ShelfLimits.MaxRows;
    public int maxColumns = ShelfLimits.MaxColumns;
    public int maxActiveCells = ShelfLimits.MaxActiveCells;
    public int lanesPerCell = ShelfLimits.LanesPerCell;
    public int maxActiveLayerCapacity = ShelfLimits.MaxActiveLayerCapacity;
    public int maxDepth = ShelfLimits.FirstTenMaxDepth;
    public int maxItemTypes = 4;
    public int baseStorageCapacity = ShelfLimits.BaseStorageCapacity;

    [Header("Difficulty model V1.0")]
    [Range(0, 1)] public float weightMoves = .25f;
    [Range(0, 1)] public float weightStaging = .15f;
    [Range(0, 1)] public float weightReveal = .15f;
    [Range(0, 1)] public float weightStorage = .25f;
    [Range(0, 1)] public float weightVariety = .10f;
    [Range(0, 1)] public float weightTime = .10f;
    public float moveScale = 60f;
    public float promotionScale = 18f;
    public float typeScale = 3f;
    public float readingSeconds = 8f;
    public float secondsPerMove = 2f;
    public float secondsPerReveal = 1f;
    public float timeLow = .35f;
    public float timeSpan = .55f;
    public float curveBase = 8f;
    public float curveRise = 62f;
    public float curveExponent = .8f;
    public float peakBonus = 8f;
    public float recoveryPenalty = 5f;
    public int curveHorizon = 49;
    public int minTimerSeconds = 30;
    public int maxTimerSeconds = 300;

    [Header("Difficulty and candidate profiles")]
    public List<LevelGenerationProfile> profiles = new List<LevelGenerationProfile>();

    [Header("Order step targets")]
    [Min(0), Tooltip("Clearing steps per required match at difficulty score 0.")]
    public float stepsPerMatchBase = 2f;
    [Min(0), Tooltip("Extra clearing steps per required match for every 100 difficulty points.")]
    public float stepsPerMatchSpan = 10f;
    [Range(0, 1), Tooltip("Multiplier for the first Order so a level opens gently.")]
    public float firstOrderFactor = .6f;
    [Min(1), Tooltip("Verified layouts the Editor stores per level; each run permutes one of them.")]
    public int layoutVariantCount = 24;

    [Header("Automatic generation (Editor)")]
    [Min(1), Tooltip("Levels per batch; memory is collected between batches.")]
    public int generationBatchSize = 5;
    [Min(1), Tooltip("Shelf shapes tried per level; the one whose targets stay closest to the formula wins.")]
    public int generationShapeTries = 4;
    [Min(1), Tooltip("Generator attempts per try of one step-target vector.")]
    public int generationAttempts = 30;
    [Min(1), Tooltip("One-step changes of the targets of one shape, when the closest reachable targets cannot be reproduced.")]
    public int generationLowerings = 40;
    [Min(0), Tooltip("Accepted difference, in clearing steps, between an Order's target and its layouts.")]
    public int generationTolerance;
    [Min(1), Tooltip("Time limit, in seconds, for generating one level.")]
    public int generationLevelSeconds = 300;
    [Min(1), Tooltip("Time limit, in seconds, for one search of distinct layouts; targets that take longer count as too rare.")]
    public int generationSearchSeconds = 60;
    [Min(0), Tooltip("Lanes left empty on a generated shelf so blockers have somewhere to go.")]
    public int generationFreeLanes = 3;
    [Min(1), Tooltip("Minimum Timer / (solver moves x secondsPerMove).")]
    public float generationMinTimeSlack = 1.5f;
    [Range(0, 1), Tooltip("Largest time-pressure share (0..1 of the time component) a Timer may ask for.")]
    public float generationMaxTimePressure = .6f;
    [Min(1), Tooltip("Timers are rounded to this many seconds.")]
    public int generationTimerStep = 5;
    [Min(0), Tooltip("Largest target-score rise between two consecutive levels before it is reported.")]
    public float generationMaxScoreJump = 12f;
    [Tooltip("Item types in the order levels introduce them; a level uses the first maxItemTypes of its profile.")]
    public List<ItemType> generationItemTypes = new List<ItemType>();

    public float WeightSum => weightMoves + weightStaging + weightReveal + weightStorage + weightVariety + weightTime;

    /// <summary>
    /// Approved target curve, reconstructed from this asset: it reproduces every profile
    /// targetScore except the peak (+peakBonus) and recovery (-recoveryPenalty) levels.
    /// </summary>
    public float CurveScore(int levelNumber) =>
        curveBase + curveRise * Mathf.Pow(Mathf.Max(0, levelNumber - 1) / (float)curveHorizon, curveExponent);

    public float TargetScore(int levelNumber) => ProfileFor(levelNumber)?.targetScore ?? CurveScore(levelNumber);

    /// <summary>
    /// Reconstructed V1.0 score. The original implementation is not in this repository; each
    /// component is normalised to 0..1 with this asset's scales and combined with its weights.
    /// </summary>
    public float Score(int moves, int stagingMoves, int promotions, int peakStorage, int itemTypes, float timerSeconds)
    {
        float requiredSeconds = readingSeconds + moves * secondsPerMove + promotions * secondsPerReveal;
        float time = timerSeconds > 0 && timeSpan > 0 ? Mathf.Clamp01((requiredSeconds / timerSeconds - timeLow) / timeSpan) : 0;
        float sum = weightMoves * Mathf.Clamp01(moves / moveScale)
                  + weightStaging * (moves > 0 ? (float)stagingMoves / moves : 0)
                  + weightReveal * Mathf.Clamp01(promotions / promotionScale)
                  + weightStorage * Mathf.Clamp01((float)peakStorage / baseStorageCapacity)
                  + weightVariety * Mathf.Clamp01((itemTypes - 1) / typeScale)
                  + weightTime * time;
        return WeightSum > 0 ? 100f * sum / WeightSum : 0;
    }

    /// <summary>Proposed clearing-step target per Order: harder levels and larger Orders need more.</summary>
    public List<int> OrderStepTargets(int levelNumber, IReadOnlyList<int> matchesPerOrder)
    {
        float perMatch = stepsPerMatchBase + stepsPerMatchSpan * TargetScore(levelNumber) / 100f;
        var targets = new List<int>(matchesPerOrder.Count);
        for (int i = 0; i < matchesPerOrder.Count; i++)
        {
            float steps = perMatch * matchesPerOrder[i] * (i == 0 ? firstOrderFactor : 1f);
            targets.Add(Mathf.Max(0, Mathf.RoundToInt(steps)));
        }
        return targets;
    }

    public static LevelGenerationConfig CreateDefaults()
    {
        var config = CreateInstance<LevelGenerationConfig>();
        config.profiles = CreateDefaultProfiles();
        return config;
    }

    public void EnsureDefaults()
    {
        if (profiles == null) profiles = new List<LevelGenerationProfile>();
        if (profiles.Count == 0) profiles = CreateDefaultProfiles();
    }

    public LevelGenerationProfile ProfileFor(int levelNumber)
    {
        EnsureDefaults();
        return profiles.Find(p => p != null && p.levelNumber == levelNumber);
    }

    public static List<LevelGenerationProfile> CreateDefaultProfiles()
    {
        // Target scores are copied from the approved workbook curve for L2-L10.
        // L1 is intentionally absent: the released Level_001 is never overwritten.
        return new List<LevelGenerationProfile>
        {
            Profile(2, "Temporary storage", LevelStage.Introduction, LevelDifficulty.Guided, 10.7557183f,
                "Introduce wrong-order cargo, one safe Storage slot and automatic consume.", 2, 2, 3, 3, 9, 12, 1, 1, 2, 2, 1, 1, false, false, false),
            Profile(3, "Behind the cargo", LevelStage.Introduction, LevelDifficulty.Guided, 12.7979843f,
                "Reveal one deeper layer after the active layer is cleared.", 2, 2, 3, 3, 12, 18, 2, 2, 2, 3, 1, 2, false, true, false),
            Profile(4, "Plan your moves", LevelStage.Expansion, LevelDifficulty.Guided, 14.6363889f,
                "Require a staging move while introducing the Undo milestone.", 2, 2, 3, 3, 15, 21, 2, 2, 2, 3, 1, 2, false, true, true),
            Profile(5, "First cargo challenge", LevelStage.Expansion, LevelDifficulty.Easy, 24.3537759f,
                "Combine match, Storage, reveal and staging without requiring a booster.", 3, 3, 3, 3, 21, 30, 2, 2, 3, 3, 2, 3, true, true, true),
            Profile(6, "More room to breathe", LevelStage.Expansion, LevelDifficulty.Guided, 12.9864430f,
                "Recovery level that consolidates Storage with a lower pressure profile.", 3, 3, 3, 3, 18, 27, 2, 2, 3, 4, 1, 2, true, false, false),
            Profile(7, "Mixed cargo", LevelStage.Expansion, LevelDifficulty.Easy, 19.5546242f,
                "Introduce all four supported product identities with readable dispersion.", 3, 3, 3, 3, 24, 33, 2, 2, 4, 4, 2, 3, true, false, false),
            Profile(8, "Deep storage", LevelStage.Expansion, LevelDifficulty.Easy, 21.0711337f,
                "Use depth three and layer planning; Shuffle remains optional.", 3, 3, 3, 3, 27, 36, 3, 3, 4, 4, 2, 3, true, true, true),
            Profile(9, "Expanded cargo bay", LevelStage.Expansion, LevelDifficulty.Easy, 22.5447686f,
                "Use the full 4x3 standard shelf while preserving readable item scale.", 4, 4, 3, 3, 30, 42, 2, 2, 4, 4, 2, 3, true, false, false),
            Profile(10, "Cargo commander", LevelStage.Pressure, LevelDifficulty.Standard, 31.9819156f,
                "Finish onboarding with four types, depth three, Orders and Storage planning.", 4, 4, 3, 3, 36, 54, 3, 3, 4, 4, 3, 4, true, true, true)
        };
    }

    private static LevelGenerationProfile Profile(int level, string name, LevelStage stage, LevelDifficulty tier,
        float target, string purpose, int minRows, int maxRows, int minCols, int maxCols,
        int minItems, int maxItems, int minDepth, int maxDepth, int minTypes, int maxTypes,
        int minPeakStorage, int maxPeakStorage, bool storage, bool reveal, bool staging)
    {
        return new LevelGenerationProfile
        {
            levelNumber = level, levelName = name, stage = stage, targetDifficulty = tier,
            targetScore = target, purpose = purpose, minRows = minRows, maxRows = maxRows,
            minColumns = minCols, maxColumns = maxCols, minTotalItems = minItems,
            maxTotalItems = maxItems, minDepth = minDepth, maxDepth = maxDepth,
            minItemTypes = minTypes, maxItemTypes = maxTypes,
            minPeakStorage = minPeakStorage,
            maxPeakStorage = Math.Min(ShelfLimits.BaseStorageCapacity, maxPeakStorage),
            requiresStorage = storage, requiresReveal = reveal, requiresStaging = staging,
            minActiveCells = minRows * minCols, maxActiveCells = maxRows * maxCols,
            minCargoGroups = Math.Max(2, minItems / 3), maxCargoGroups = Math.Max(2, maxItems / 3)
        };
    }
}

[Serializable]
public sealed class LevelGenerationProfile
{
    public int levelNumber;
    public string levelName;
    public LevelStage stage;
    public LevelDifficulty targetDifficulty;
    [Range(0, 100)] public float targetScore;
    [TextArea] public string purpose;
    public int minRows = 1, maxRows = ShelfLimits.MaxRows;
    public int minColumns = 1, maxColumns = ShelfLimits.MaxColumns;
    public int minActiveCells = 1, maxActiveCells = ShelfLimits.MaxActiveCells;
    public int minDepth = 1, maxDepth = ShelfLimits.FirstTenMaxDepth;
    public int minItemTypes = 1, maxItemTypes = 4;
    public int minTotalItems = 3, maxTotalItems = ShelfLimits.MaxActiveLayerCapacity;
    public int minCargoGroups = 1, maxCargoGroups = 12;
    public int minPeakStorage, maxPeakStorage = ShelfLimits.BaseStorageCapacity;
    public bool requiresStorage, requiresReveal, requiresStaging;
    [Min(0), Tooltip("Orders of a generated level; 0 lets the generator use one per item type.")]
    public int orderCount;
}
