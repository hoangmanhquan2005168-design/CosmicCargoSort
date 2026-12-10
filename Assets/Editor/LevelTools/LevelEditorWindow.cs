using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > Cosmic Cargo Sort > Level Editor. Edits a copy of a level (Undo/Redo, nothing reaches the
/// asset before Save), fits it to per-Order step targets in the background with LevelAutoFit, and
/// shows the solver's diagnostics. Heavy work runs on a worker thread with progress, a time limit
/// and Cancel; the worker only sees a snapshot of the level.
/// </summary>
internal sealed class LevelEditorWindow : EditorWindow
{
    private const string Title = "Level Editor";
    private const string ConfigPath = "Assets/Settings/LevelGeneration/LevelGenerationConfig.asset";
    private const string VisualsPath = "Assets/Settings/ItemLibrary/ItemVisualLibrary.asset";
    private const string CsvPath = "_level_work/level_validation.csv";
    private const float ListWidth = 210f, PanelWidth = 360f, BarHeight = 14f, StatusWidth = 54f;
    private const double AnalysisDelaySeconds = .75;
    private const int DefaultTimeLimitSeconds = 300, MillisecondsPerSecond = 1000;
    private const int MaxOrderTypes = 2;
    private static readonly Color MetColor = new Color(.3f, .75f, .35f), NearColor = new Color(.95f, .8f, .2f),
        MissColor = new Color(.9f, .3f, .25f), BarColor = new Color(.35f, .6f, .9f);

    [MenuItem("Tools/Cosmic Cargo Sort/Level Editor")]
    private static void Open() => GetWindow<LevelEditorWindow>(Title).Show();

    private List<LevelData> levels = new List<LevelData>();
    private readonly Dictionary<LevelData, (int problems, bool missed)> badges = new Dictionary<LevelData, (int, bool)>();
    // The working copy is a hidden, unsaved object; serialized here it survives domain reloads
    // (compiles, Playtest), so unsaved edits are not lost.
    [SerializeField] private LevelData asset, working;
    [SerializeField] private bool dirty, configured;
    [SerializeField] private string search = string.Empty;
    [SerializeField] private int seed, variants, timeLimitSeconds = DefaultTimeLimitSeconds;
    private LevelGenerationConfig config;
    private bool ownsConfig, edited, lastKeepLocks;
    private LevelEditorBoardView board;
    private Vector2 listScroll, boardScroll, panelScroll;
    private List<LevelAutoFit.Warning> warnings = new List<LevelAutoFit.Warning>();
    private LevelAutoFit.Outcome fit;
    private LevelStepAnalysis.Diagnostics analysis;
    private LevelSolver.Result solve;
    private List<string> validation = new List<string>();
    private double analyseAt = double.MaxValue;

    // Background job: the worker writes progress; Update hands the result to `finish` on the main thread.
    private Task job;
    private CancellationTokenSource cancel;
    private string jobName, progressText;
    private float progress;
    private Action finish;
    private bool analysisJob;

    // ---------------------------------------------------------------- lifecycle

    private void OnEnable()
    {
        titleContent = new GUIContent(Title);
        saveChangesMessage = "The level has unsaved changes. Save them?";
        config = AssetDatabase.LoadAssetAtPath<LevelGenerationConfig>(ConfigPath);
        ownsConfig = !config;
        if (ownsConfig) config = LevelGenerationConfig.CreateDefaults();
        if (!configured)
        {
            variants = config.layoutVariantCount;
            seed = config.baseSeed;
            configured = true;
        }
        board = new LevelEditorBoardView(AssetDatabase.LoadAssetAtPath<ItemVisualLibrary>(VisualsPath));
        Undo.undoRedoPerformed += OnUndoRedo;
        RefreshList();
        if (working) { hasUnsavedChanges = dirty; Changed(false); }
        else if (asset) Select(asset, false);
    }

    // Also runs on every domain reload: keep the working copy, stop the worker.
    private void OnDisable()
    {
        Undo.undoRedoPerformed -= OnUndoRedo;
        cancel?.Cancel();
        if (ownsConfig && config) DestroyImmediate(config);
    }

    private void OnDestroy()
    {
        if (working) { Undo.ClearUndo(working); DestroyImmediate(working); }
    }

    public override void SaveChanges()
    {
        Save();
        base.SaveChanges();
    }

    private void OnUndoRedo()
    {
        if (!working) return;
        Changed();
        Repaint();
    }

    private void Update()
    {
        if (job != null)
        {
            if (!job.IsCompleted) { Repaint(); return; }
            var done = finish;
            job = null;
            finish = null;
            cancel?.Dispose();
            cancel = null;
            done?.Invoke();
            Repaint();
        }
        if (working && EditorApplication.timeSinceStartup >= analyseAt)
        {
            analyseAt = double.MaxValue;
            Analyse(false);
        }
    }

    // ---------------------------------------------------------------- level list

    private void RefreshList()
    {
        levels = LevelAssetStore.All();
        badges.Clear();
        foreach (var level in levels)
        {
            var audit = LevelAudit.Inspect(level);
            var found = LevelAutoFit.Inspect(level, audit);
            bool missed = level.orderStepTargets.Count > 0 &&
                          (level.placementVariants.Count == 0 || level.placementFingerprint != LevelPlacement.Fingerprint(level));
            badges[level] = (found.Count, missed);
        }
    }

    private bool ConfirmLeave()
    {
        if (!hasUnsavedChanges) return true;
        int choice = EditorUtility.DisplayDialogComplex(Title, saveChangesMessage, "Save", "Cancel", "Discard");
        if (choice == 1) return false;
        if (choice == 0) Save();
        return true;
    }

    private void Select(LevelData level, bool confirm)
    {
        if (confirm && !ConfirmLeave()) return;
        CancelJob();
        if (working) { Undo.ClearUndo(working); DestroyImmediate(working); }
        asset = level;
        working = level ? Instantiate(level) : null;
        if (working) { working.name = level.name; working.hideFlags = HideFlags.HideAndDontSave; }
        dirty = hasUnsavedChanges = false;
        fit = null;
        analysis = null;
        solve = null;
        board.Locks.Clear();
        Changed(false);
    }

    private void DrawList()
    {
        GUILayout.BeginVertical(GUILayout.Width(ListWidth));
        search = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField);
        listScroll = GUILayout.BeginScrollView(listScroll);
        for (int i = 0; i < levels.Count; i++)
        {
            var level = levels[i];
            if (!level) continue;
            if (search.Length > 0 && level.name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0 &&
                (level.purpose ?? string.Empty).IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
            badges.TryGetValue(level, out var badge);
            string mark = badge.missed ? "  ✖ targets" : badge.problems > 0 ? $"  ⚠ {badge.problems}" : string.Empty;
            bool chosen = level == asset;
            if (GUILayout.Toggle(chosen, $"{level.levelNumber}. {level.name}{mark}", EditorStyles.toolbarButton) && !chosen)
                Select(level, true);
        }
        GUILayout.EndScrollView();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(new GUIContent("+", "New level")) && ConfirmLeave()) { var created = LevelAssetStore.Create(); RefreshList(); Select(created, false); }
        GUI.enabled = asset;
        if (GUILayout.Button(new GUIContent("Dup", "Duplicate")) && ConfirmLeave()) { var copy = LevelAssetStore.Duplicate(asset); RefreshList(); if (copy) Select(copy, false); }
        if (GUILayout.Button(new GUIContent("Del", "Delete (backed up first)")) &&
            EditorUtility.DisplayDialog(Title, $"Delete {asset.name}? A backup is kept in Library.", "Delete", "Cancel"))
        {
            LevelAssetStore.Delete(asset);
            dirty = hasUnsavedChanges = false;
            RefreshList();
            Select(null, false);
        }
        int index = levels.IndexOf(asset);
        if (GUILayout.Button(new GUIContent("▲", "Move up")) && index > 0 && ConfirmLeave()) { LevelAssetStore.Swap(asset, levels[index - 1]); RefreshList(); Select(asset, false); }
        if (GUILayout.Button(new GUIContent("▼", "Move down")) && index >= 0 && index < levels.Count - 1 && ConfirmLeave()) { LevelAssetStore.Swap(asset, levels[index + 1]); RefreshList(); Select(asset, false); }
        GUI.enabled = true;
        GUILayout.EndHorizontal();
        if (levels.Count > CosmicCargo.Player.LevelCatalog.ReleasedLevelCount)
            EditorGUILayout.HelpBox($"The game releases levels 1-{CosmicCargo.Player.LevelCatalog.ReleasedLevelCount}; later ones are not played yet.", MessageType.Info);
        GUILayout.EndVertical();
    }

    // ---------------------------------------------------------------- frame

    private void OnGUI()
    {
        DrawToolbar();
        GUILayout.BeginHorizontal();
        DrawList();
        if (!working)
        {
            GUILayout.Label("Select or create a level.", EditorStyles.centeredGreyMiniLabel);
            GUILayout.EndHorizontal();
            return;
        }
        boardScroll = GUILayout.BeginScrollView(boardScroll);
        board.Draw(working, Record);
        DrawLayerChart();
        GUILayout.EndScrollView();
        panelScroll = GUILayout.BeginScrollView(panelScroll, GUILayout.Width(PanelWidth));
        DrawParameters();
        DrawFit();
        DrawDiagnostics();
        GUILayout.EndScrollView();
        GUILayout.EndHorizontal();
        // Changes are recorded before they happen; inspect the level once they have.
        if (edited) { edited = false; Changed(); }
    }

    private void DrawToolbar()
    {
        GUILayout.BeginHorizontal(EditorStyles.toolbar);
        GUI.enabled = working && job == null;
        if (GUILayout.Button("Save", EditorStyles.toolbarButton)) Save();
        if (GUILayout.Button(new GUIContent("Revert", "Discard unsaved changes"), EditorStyles.toolbarButton) && hasUnsavedChanges &&
            EditorUtility.DisplayDialog(Title, "Discard unsaved changes?", "Discard", "Cancel")) Select(asset, false);
        if (GUILayout.Button(new GUIContent("Restore backup", "Put the newest backup back over the asset"), EditorStyles.toolbarButton) &&
            EditorUtility.DisplayDialog(Title, $"Restore {asset.name} from its newest backup ({LevelAssetStore.LatestBackup(asset) ?? "none"})?", "Restore", "Cancel"))
        {
            if (!LevelAssetStore.RestoreLatest(asset)) ShowNotification(new GUIContent("No backup yet"));
            RefreshList();
            Select(asset, false);
        }
        if (GUILayout.Button(new GUIContent("Playtest", "Play this layout in Play Mode"), EditorStyles.toolbarButton) &&
            !LevelPlaytest.Start(working, out string problem)) ShowNotification(new GUIContent(problem));
        GUI.enabled = job == null;
        if (GUILayout.Button("Validate All", EditorStyles.toolbarButton)) ValidateAll();
        if (GUILayout.Button(new GUIContent("Fix All", "Apply the safe fixes to every level (backed up first)"), EditorStyles.toolbarButton)) FixAllLevels();
        if (GUILayout.Button(new GUIContent("Export CSV", CsvPath), EditorStyles.toolbarButton)) ExportCsv();
        GUI.enabled = true;
        GUILayout.FlexibleSpace();
        if (job != null)
        {
            var bar = GUILayoutUtility.GetRect(PanelWidth, BarHeight, GUILayout.Width(PanelWidth));
            EditorGUI.ProgressBar(bar, progress, $"{jobName}: {progressText}");
            if (GUILayout.Button("Cancel", EditorStyles.toolbarButton)) CancelJob();
        }
        GUILayout.EndHorizontal();
    }

    // ---------------------------------------------------------------- editing

    // Called before a change to the working copy.
    private void Record(string action)
    {
        Undo.RecordObject(working, action);
        edited = true;
    }

    // Called after a change: marks it unsaved, refreshes the warnings, schedules the analysis.
    private void Changed(bool unsaved = true)
    {
        if (unsaved) dirty = hasUnsavedChanges = true;
        if (!working) return;
        var audit = LevelAudit.Inspect(working);
        warnings = LevelAutoFit.Inspect(working, audit);
        analyseAt = EditorApplication.timeSinceStartup + AnalysisDelaySeconds;
    }

    private void DrawParameters()
    {
        GUILayout.Label(working.name, EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        float timer = EditorGUILayout.FloatField(new GUIContent("Timer (s)", "0 uses the scene timer"), working.timerSeconds);
        string purpose = EditorGUILayout.TextField("Purpose", working.purpose);
        if (EditorGUI.EndChangeCheck()) { Record("Level settings"); working.timerSeconds = Mathf.Max(0, timer); working.purpose = purpose; }

        var rows = working.shelfData.rows;
        int columns = rows.Count > 0 ? rows.Max(r => r.cells.Count) : 0;
        GUILayout.BeginHorizontal();
        GUILayout.Label($"Shelf {rows.Count} x {columns}, {LevelPlacement.CountActiveCells(working)} active Cells");
        if (GUILayout.Button("-Row") && rows.Count > 1) { Record("Remove row"); rows.RemoveAt(rows.Count - 1); }
        if (GUILayout.Button("+Row") && rows.Count < ShelfLimits.MaxRows) { Record("Add row"); rows.Add(NewRow(Math.Max(1, columns))); }
        if (GUILayout.Button("-Col") && columns > 1) { Record("Remove column"); foreach (var r in rows) if (r.cells.Count == columns) r.cells.RemoveAt(columns - 1); }
        if (GUILayout.Button("+Col") && columns < ShelfLimits.MaxColumns) { Record("Add column"); foreach (var r in rows) r.cells.Add(new CellData()); }
        GUILayout.EndHorizontal();

        DrawSupply();
        DrawOrders();

        GUILayout.Space(EditorGUIUtility.standardVerticalSpacing * 2);
        GUILayout.Label("Generation", EditorStyles.boldLabel);
        seed = EditorGUILayout.IntField("Seed", seed);
        variants = Mathf.Max(1, EditorGUILayout.IntField(new GUIContent("Layouts per level", "Verified layouts stored; each run permutes one"), variants));
        timeLimitSeconds = Mathf.Max(1, EditorGUILayout.IntField("Time limit (s)", timeLimitSeconds));
        EditorGUI.BeginChangeCheck();
        bool randomize = EditorGUILayout.Toggle(new GUIContent("Randomize per run", "Off plays the shelf as shown"), working.randomizePlacement);
        if (EditorGUI.EndChangeCheck()) { Record("Randomize"); working.randomizePlacement = randomize; }
        DrawConfig();
    }

    private static RowData NewRow(int columns)
    {
        var row = new RowData();
        for (int c = 0; c < columns; c++) row.cells.Add(new CellData());
        return row;
    }

    private void DrawSupply()
    {
        var supply = new int[ItemTypeCatalog.Count];
        foreach (var row in working.shelfData.rows)
            foreach (var cell in row.cells)
                for (int lane = 0; lane < ShelfLimits.LanesPerCell; lane++)
                    foreach (var type in cell.GetStack(lane).items) supply[(int)type]++;
        var text = new StringBuilder("Products: ");
        for (int type = 0; type < supply.Length; type++)
            if (supply[type] > 0) text.Append($"{(ItemType)type} {supply[type]}  ");
        GUILayout.Label(text.ToString(), EditorStyles.wordWrappedMiniLabel);
    }

    private void DrawOrders()
    {
        var orders = working.orders;
        var targets = working.orderStepTargets;
        GUILayout.Label("Orders and step targets", EditorStyles.boldLabel);
        EditorGUI.BeginChangeCheck();
        int tolerance = Mathf.Max(0, EditorGUILayout.IntField(new GUIContent("Tolerance (steps)"), working.orderStepTolerance));
        if (EditorGUI.EndChangeCheck()) { Record("Tolerance"); working.orderStepTolerance = tolerance; }
        for (int k = 0; k < orders.Count; k++)
        {
            GUILayout.BeginVertical(EditorStyles.helpBox);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"Order {k + 1}", EditorStyles.miniBoldLabel, GUILayout.Width(StatusWidth));
            EditorGUI.BeginChangeCheck();
            int target = EditorGUILayout.IntField(new GUIContent("Target", "Clearing steps"), k < targets.Count ? targets[k] : 0);
            if (EditorGUI.EndChangeCheck()) { Record("Step target"); LevelAutoFit.SetTarget(working, k, target); }
            if (GUILayout.Button("▲", GUILayout.ExpandWidth(false)) && k > 0) { Record("Move Order"); LevelAutoFit.SwapOrders(working, k - 1); }
            if (GUILayout.Button("▼", GUILayout.ExpandWidth(false)) && k < orders.Count - 1) { Record("Move Order"); LevelAutoFit.SwapOrders(working, k); }
            if (GUILayout.Button("✕", GUILayout.ExpandWidth(false)))
            {
                Record("Remove Order");
                orders.RemoveAt(k);
                if (k < targets.Count) targets.RemoveAt(k);
                GUILayout.EndHorizontal();
                GUILayout.EndVertical();
                break;
            }
            GUILayout.EndHorizontal();
            var requirements = orders[k].requirements;
            for (int i = 0; i < requirements.Count; i++)
            {
                GUILayout.BeginHorizontal();
                EditorGUI.BeginChangeCheck();
                var type = (ItemType)EditorGUILayout.EnumPopup(requirements[i].type);
                int quantity = Mathf.Max(1, EditorGUILayout.IntField(requirements[i].quantity, GUILayout.Width(StatusWidth)));
                if (EditorGUI.EndChangeCheck()) { Record("Order requirement"); requirements[i].type = type; requirements[i].quantity = quantity; }
                GUILayout.Label("match(es)", GUILayout.ExpandWidth(false));
                if (GUILayout.Button("-", GUILayout.ExpandWidth(false))) { Record("Order requirement"); requirements.RemoveAt(i); GUILayout.EndHorizontal(); break; }
                GUILayout.EndHorizontal();
            }
            if (requirements.Count < MaxOrderTypes && GUILayout.Button("+ product type"))
            {
                Record("Order requirement");
                requirements.Add(new CargoRequirement(board.Brush, 1));
            }
            GUILayout.EndVertical();
        }
        if (GUILayout.Button("+ Order"))
        {
            Record("Add Order");
            orders.Add(new CargoOrder { requirements = { new CargoRequirement(board.Brush, 1) } });
            if (targets.Count > 0) targets.Add(0);
        }
    }

    private void DrawConfig()
    {
        GUILayout.Label("Difficulty equation", EditorStyles.boldLabel);
        EditorGUILayout.ObjectField(ownsConfig ? "Config (defaults)" : "Config", config, typeof(LevelGenerationConfig), false);
        EditorGUI.BeginChangeCheck();
        float baseSteps = EditorGUILayout.FloatField(new GUIContent("Steps per match (base)"), config.stepsPerMatchBase);
        float span = EditorGUILayout.FloatField(new GUIContent("Steps per match (+100 score)"), config.stepsPerMatchSpan);
        float first = EditorGUILayout.Slider(new GUIContent("First Order factor"), config.firstOrderFactor, 0, 1);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(config, "Difficulty equation");
            config.stepsPerMatchBase = Mathf.Max(0, baseSteps);
            config.stepsPerMatchSpan = Mathf.Max(0, span);
            config.firstOrderFactor = first;
            if (!ownsConfig) EditorUtility.SetDirty(config);
        }
        GUILayout.Label($"Target score for level {working.levelNumber}: {config.TargetScore(working.levelNumber):0.#}", EditorStyles.miniLabel);
    }

    // ---------------------------------------------------------------- fitting

    private void DrawFit()
    {
        GUILayout.Space(EditorGUIUtility.standardVerticalSpacing * 2);
        GUILayout.Label("Auto-fit", EditorStyles.boldLabel);
        GUI.enabled = job == null;
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(new GUIContent("Suggest targets", "From the difficulty equation, capped by the shelf"))) SuggestTargets();
        if (GUILayout.Button(new GUIContent("Auto-fit", "Rearrange every product to meet the targets"))) StartFit(false);
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button(new GUIContent("Auto-complete", "Keep locked products, arrange the rest"))) StartFit(true);
        if (GUILayout.Button(new GUIContent("Randomize", "New seed, same targets"))) { seed = new System.Random().Next(); StartFit(false); }
        GUILayout.EndHorizontal();
        GUI.enabled = true;

        DrawComparison();
        if (fit == null || fit.Succeeded) return;
        EditorGUILayout.HelpBox(fit.Failure, MessageType.Warning);
        foreach (string cause in fit.Causes) GUILayout.Label("• " + cause, EditorStyles.wordWrappedMiniLabel);
        foreach (var suggestion in fit.Suggestions)
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label(suggestion.Text, EditorStyles.wordWrappedMiniLabel);
            GUI.enabled = suggestion.Apply != null && job == null;
            if (GUILayout.Button("Apply", GUILayout.ExpandWidth(false)))
            {
                Record("Apply suggestion");
                suggestion.Apply(working);
                Changed();
                StartFit(lastKeepLocks);
            }
            GUI.enabled = true;
            GUILayout.EndHorizontal();
        }
    }

    // Target | Achieved | Difference | Status per Order, from the last fit or the live analysis.
    private void DrawComparison()
    {
        var targets = working.orderStepTargets;
        var rows = new List<LevelAutoFit.OrderRow>();
        if (fit != null && fit.Rows.Count == targets.Count && fit.Targets.SequenceEqual(targets)) rows.AddRange(fit.Rows);
        else if (analysis != null && analysis.Orders.Length == targets.Count)
            for (int k = 0; k < targets.Count; k++)
                rows.Add(LevelAutoFit.Row(targets[k], analysis.Orders[k].Lower, analysis.Orders[k].Exact, working.orderStepTolerance));
        if (rows.Count == 0)
        {
            GUILayout.Label(targets.Count == 0 ? "No step targets: the level keeps its authored layout." : "Measuring...", EditorStyles.miniLabel);
            return;
        }
        GUILayout.BeginHorizontal();
        foreach (string head in new[] { "Order", "Target", "Achieved", "Diff", "Status" }) GUILayout.Label(head, EditorStyles.miniBoldLabel, GUILayout.Width(StatusWidth));
        GUILayout.EndHorizontal();
        int target = 0, achieved = 0;
        for (int k = 0; k < rows.Count; k++)
        {
            var row = rows[k];
            target += row.Target;
            achieved += Math.Max(0, row.Achieved);
            GUILayout.BeginHorizontal();
            GUILayout.Label((k + 1).ToString(), GUILayout.Width(StatusWidth));
            GUILayout.Label(row.Target.ToString(), GUILayout.Width(StatusWidth));
            GUILayout.Label(row.Achieved < 0 ? "-" : row.Exact ? row.Achieved.ToString() : row.Achieved + "+", GUILayout.Width(StatusWidth));
            GUILayout.Label(row.Achieved < 0 ? "-" : row.Difference.ToString("+0;-0;0"), GUILayout.Width(StatusWidth));
            var swatch = GUILayoutUtility.GetRect(StatusWidth, EditorGUIUtility.singleLineHeight, GUILayout.Width(StatusWidth));
            EditorGUI.DrawRect(swatch, row.Status == LevelAutoFit.Status.Met ? MetColor : row.Status == LevelAutoFit.Status.WithinTolerance ? NearColor : MissColor);
            GUILayout.EndHorizontal();
        }
        bool fresh = working.placementVariants.Count > 0 && working.placementFingerprint == LevelPlacement.Fingerprint(working);
        GUILayout.Label($"Total {achieved} / {target} steps. Verified layouts: {(fit != null && fit.Succeeded ? fit.Layouts.Count : working.placementVariants.Count)}" +
                        $"{(fresh ? string.Empty : " (stale or none)")} of {variants}.", EditorStyles.miniLabel);
    }

    private void SuggestTargets()
    {
        var audit = LevelAudit.Inspect(working);
        if (audit.Errors.Count > 0) { ShowNotification(new GUIContent("Fix the level errors first")); return; }
        var (targets, ceilings) = LevelAutoFit.FormulaTargets(audit, working.levelNumber, config);
        Record("Suggest targets");
        working.orderStepTargets = targets.Select((t, k) => Math.Min(t, ceilings[k])).ToList();
        ShowNotification(new GUIContent($"Formula [{string.Join(",", targets)}], shelf ceiling [{string.Join(",", ceilings)}]"));
    }

    private void StartFit(bool keepLocks)
    {
        lastKeepLocks = keepLocks;
        var snapshot = Instantiate(working);
        var audit = LevelAudit.Inspect(snapshot);
        var targets = snapshot.orderStepTargets.ToList();
        var settings = new LevelAutoFit.Settings
        {
            Seed = seed, Variants = variants, Tolerance = snapshot.orderStepTolerance, Attempts = config.maxAttempts,
            ProofStates = config.solverStateBudget, ProofMilliseconds = config.solverTimeBudgetMs,
            Locked = keepLocks ? board.LockedSlots(audit) : null,
            Progress = (text, value) => { progressText = text; progress = value; }
        };
        DestroyImmediate(snapshot);
        LevelAutoFit.Outcome result = null;
        Run(keepLocks ? "Auto-complete" : "Auto-fit", timeLimitSeconds, token => result = LevelAutoFit.Run(audit, targets, settings, token), () =>
        {
            fit = result;
            if (result == null || !result.Succeeded) return;
            Record(keepLocks ? "Auto-complete" : "Auto-fit");
            LevelAutoFit.Apply(working, result);
            Changed();
        });
    }

    // ---------------------------------------------------------------- analysis

    // Measures the shown layout: a solver route, then exact steps per Order along it.
    private void Analyse(bool full)
    {
        if (job != null)
        {
            if (!analysisJob) { analyseAt = EditorApplication.timeSinceStartup + AnalysisDelaySeconds; return; }
            CancelJob();
        }
        var snapshot = Instantiate(working);
        var audit = LevelAudit.Inspect(snapshot);
        var targets = snapshot.orderStepTargets.ToList();
        int tolerance = snapshot.orderStepTolerance;
        float timer = snapshot.timerSeconds;
        DestroyImmediate(snapshot);
        if (audit.Errors.Count > 0) { analysis = null; solve = null; return; }
        int states = full ? config.retryStateBudget : config.solverStateBudget;
        int milliseconds = full ? config.retryTimeBudgetMs : config.solverTimeBudgetMs;
        LevelSolver.Result route = null;
        LevelStepAnalysis.Diagnostics measured = null;
        Run(full ? "Solve" : "Analysis", timeLimitSeconds, token =>
        {
            progressText = "Solving";
            route = LevelSolver.Search(audit, states, milliseconds);
            if (route.Outcome != LevelSolver.Status.SOLVABLE) return;
            progressText = "Measuring steps";
            var cells = audit.Cells.Select(c => LevelSolver.Encode(c.data)).ToArray();
            measured = LevelStepAnalysis.Diagnose(cells, audit.Orders, route.Moves, config, timer,
                targets.Count == audit.Orders.Length ? targets : null, tolerance, states, milliseconds, token);
        }, () => { solve = route; analysis = measured; }, !full);
    }

    private void DrawDiagnostics()
    {
        GUILayout.Space(EditorGUIUtility.standardVerticalSpacing * 2);
        GUILayout.BeginHorizontal();
        GUILayout.Label("Diagnostics", EditorStyles.boldLabel);
        GUI.enabled = job == null || analysisJob;
        if (GUILayout.Button(new GUIContent("Solve", "Larger solver budget"), GUILayout.ExpandWidth(false))) Analyse(true);
        GUI.enabled = true;
        GUILayout.EndHorizontal();
        if (solve != null)
        {
            string exact = analysis != null && analysis.Orders.All(o => o.Exact) ? "exact" : "estimate";
            GUILayout.Label(solve.Outcome == LevelSolver.Status.SOLVABLE
                ? $"Solvable: route of {solve.Moves.Count} moves found in {solve.ElapsedMilliseconds} ms ({solve.States} states); steps per Order {exact}."
                : $"{solve.Outcome}: {solve.Reason}", EditorStyles.wordWrappedMiniLabel);
        }
        if (analysis != null)
        {
            GUILayout.Label($"Order products on the front layer: {analysis.OrderFrontRatio:P0} (all products {analysis.FrontRatio:P0})", EditorStyles.miniLabel);
            GUILayout.Label($"Difficulty score {analysis.Score:0.#} (target {config.TargetScore(working.levelNumber):0.#}), Storage slack {analysis.StorageSlack}, " +
                            $"peak {analysis.PeakStorage}, mean choices {analysis.MeanChoices:0.#}", EditorStyles.wordWrappedMiniLabel);
        }
        foreach (string finding in LevelAutoFit.RouteFindings(solve, analysis))
            EditorGUILayout.HelpBox(finding, MessageType.Warning);

        GUILayout.BeginHorizontal();
        GUILayout.Label($"Warnings ({warnings.Count})", EditorStyles.miniBoldLabel);
        GUI.enabled = warnings.Any(w => w.Fix != null);
        if (GUILayout.Button("Fix automatically", GUILayout.ExpandWidth(false)))
        {
            Record("Fix automatically");
            LevelAutoFit.FixAll(working);
        }
        GUI.enabled = true;
        GUILayout.EndHorizontal();
        foreach (var warning in warnings.ToList())
        {
            GUILayout.BeginHorizontal();
            GUILayout.Label("• " + warning.Text, EditorStyles.wordWrappedMiniLabel);
            if (warning.Fix != null && GUILayout.Button("Fix", GUILayout.ExpandWidth(false)))
            {
                Record("Fix");
                warning.Fix(working);
            }
            GUILayout.EndHorizontal();
        }
        if (validation.Count == 0) return;
        GUILayout.Label("Validate All", EditorStyles.miniBoldLabel);
        foreach (string line in validation) GUILayout.Label(line, EditorStyles.wordWrappedMiniLabel);
    }

    // Products per layer (front first) over the whole shelf.
    private void DrawLayerChart()
    {
        var counts = new List<int>();
        foreach (var row in working.shelfData.rows)
            foreach (var cell in row.cells)
                for (int lane = 0; lane < ShelfLimits.LanesPerCell; lane++)
                {
                    int count = cell.GetStack(lane).Count;
                    for (int layer = 0; layer < count; layer++)
                    {
                        while (counts.Count <= layer) counts.Add(0);
                        counts[layer]++;
                    }
                }
        if (counts.Count == 0) return;
        GUILayout.Label("Products per layer (front first)", EditorStyles.miniBoldLabel);
        int max = counts.Max();
        for (int layer = 0; layer < counts.Count; layer++)
        {
            var rect = GUILayoutUtility.GetRect(PanelWidth, BarHeight, GUILayout.Width(PanelWidth));
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width * counts[layer] / max, rect.height - 2), BarColor);
            GUI.Label(rect, $"Layer {layer + 1}: {counts[layer]}", EditorStyles.miniLabel);
        }
    }

    // ---------------------------------------------------------------- jobs

    private void Run(string name, int seconds, Action<CancellationToken> work, Action done, bool background = false)
    {
        CancelJob();
        cancel = new CancellationTokenSource(seconds * MillisecondsPerSecond);
        var token = cancel.Token;
        jobName = name;
        progressText = "Starting";
        progress = 0;
        analysisJob = background;
        string error = null;
        job = Task.Run(() =>
        {
            try { work(token); }
            catch (OperationCanceledException) { error = token.IsCancellationRequested ? "cancelled or out of time" : null; }
            catch (Exception exception) { error = exception.Message; Debug.LogException(exception); }
        });
        finish = () =>
        {
            if (error != null) ShowNotification(new GUIContent($"{name}: {error}"));
            else done();
        };
    }

    private void CancelJob()
    {
        if (job == null) return;
        cancel?.Cancel();
        // The worker checks the token between steps; drop its result.
        finish = null;
        job = null;
        cancel = null;
    }

    // ---------------------------------------------------------------- whole project

    private void Save()
    {
        if (!working || !asset) return;
        LevelAssetStore.Save(working, asset);
        dirty = hasUnsavedChanges = false;
        Changed(false);
        RefreshList();
    }

    private List<(LevelData level, LevelAudit audit, List<LevelAutoFit.Warning> found)> InspectAll() =>
        levels.Where(level => level).Select(level =>
        {
            var audit = LevelAudit.Inspect(level);
            return (level, audit, LevelAutoFit.Inspect(level, audit));
        }).ToList();

    private void ValidateAll()
    {
        RefreshList();
        validation = InspectAll().Select(entry =>
        {
            badges.TryGetValue(entry.level, out var badge);
            string state = entry.audit.Errors.Count > 0 ? "ERROR" : badge.missed ? "TARGETS NOT MET" : entry.found.Count > 0 ? "WARN" : "OK";
            return $"{entry.level.name}: {state}, {entry.audit.Errors.Count} error(s), {entry.found.Count} finding(s)" +
                   (entry.found.Count > 0 ? " - " + entry.found[0].Text : string.Empty);
        }).ToList();
        Debug.Log("Level Editor - Validate All\n" + string.Join("\n", validation));
    }

    private void FixAllLevels()
    {
        var fixable = InspectAll().Where(entry => entry.found.Any(w => w.Fix != null)).ToList();
        if (fixable.Count == 0) { ShowNotification(new GUIContent("Nothing to fix safely")); return; }
        if (!EditorUtility.DisplayDialog(Title, $"Apply safe fixes to {fixable.Count} level(s)? Each file is backed up first.", "Fix", "Cancel")) return;
        foreach (var entry in fixable)
        {
            LevelAssetStore.Backup(AssetDatabase.GetAssetPath(entry.level));
            LevelAutoFit.FixAll(entry.level);
            EditorUtility.SetDirty(entry.level);
        }
        AssetDatabase.SaveAssets();
        if (asset && fixable.Any(entry => entry.level == asset)) Select(asset, false);
        ValidateAll();
    }

    private void ExportCsv()
    {
        var csv = new StringBuilder("level,number,errors,findings,orders,targets,layouts,layouts_current,first_finding\n");
        foreach (var (level, audit, found) in InspectAll())
        {
            bool current = level.placementVariants.Count > 0 && level.placementFingerprint == LevelPlacement.Fingerprint(level);
            string first = found.Count > 0 ? found[0].Text.Replace("\"", "\"\"") : string.Empty;
            csv.Append($"{level.name},{level.levelNumber},{audit.Errors.Count},{found.Count},{audit.Orders.Length}," +
                       $"\"{string.Join(" ", level.orderStepTargets)}\",{level.placementVariants.Count},{current},\"{first}\"\n");
        }
        Directory.CreateDirectory(Path.GetDirectoryName(CsvPath));
        File.WriteAllText(CsvPath, csv.ToString());
        ShowNotification(new GUIContent($"Saved {CsvPath}"));
    }
}
