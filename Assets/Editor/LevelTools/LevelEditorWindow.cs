using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.ShortcutManagement;
using UnityEngine;
using UnityEngine.UIElements;
using T = LevelEditorText;

/// <summary>
/// Tools > Cosmic Cargo Sort > Level Editor. Edits a copy of a level (Undo/Redo, nothing reaches the
/// asset before Save): pick a shelf, set the items per Lane, list the Orders in waves, press Sinh item,
/// adjust Cells by hand and reshuffle. Proving a shelf runs on a worker thread with Cancel
/// (LevelEditorWindow.Proof.cs); the worker sees a snapshot of the level. Layout lives in LevelEditorWindow.uxml, the theme in
/// LevelEditorWindow.uss, the shown text in LevelEditorText; the right-hand column is built in
/// LevelEditorWindow.Panel.cs.
/// </summary>
internal sealed partial class LevelEditorWindow : EditorWindow
{
    private const string ConfigPath = "Assets/Settings/LevelGeneration/LevelGenerationConfig.asset";
    private const string VisualsPath = "Assets/Settings/ItemLibrary/ItemVisualLibrary.asset";
    private const string LayoutPath = "Assets/Editor/LevelTools/LevelEditorWindow.uxml";
    private const string StylePath = "Assets/Editor/LevelTools/LevelEditorWindow.uss";
    private const string Hidden = "le-hidden";
    private const float PercentScale = 100f;
    private const int MillisecondsPerSecond = 1000, MaxRecentBrushes = 9, ToastMilliseconds = 3500;
    private static readonly Vector2 MinimumSize = new Vector2(1180, 640);

    [MenuItem("Tools/Cosmic Cargo Sort/" + T.WindowTitle)]
    private static void Open() => GetWindow<LevelEditorWindow>(T.WindowTitle).Show();

    private List<LevelData> levels = new List<LevelData>();
    private readonly Dictionary<LevelData, int> badges = new Dictionary<LevelData, int>();
    // The working copy is a hidden, unsaved object; serialized here it survives domain reloads
    // (compiles, Playtest), so unsaved edits are not lost. So do the view choices.
    [SerializeField] private LevelData asset, working;
    [SerializeField] private bool dirty, heatmap;
    [SerializeField] private string search = string.Empty, shelfKey = string.Empty;
    [SerializeField] private int zoom = LevelEditorBoardView.DefaultZoom;
    [SerializeField] private List<ItemType> recentBrushes = new List<ItemType>();
    private LevelGenerationConfig config;
    private bool ownsConfig, edited;

    // Background job (a proof, or generating until one succeeds): the worker writes its progress text; the bar
    // follows the time limit. Update hands the result to `finish`; `release` runs however the job ends.
    private Task job;
    private CancellationTokenSource cancel;
    private volatile string progressText;
    private string jobName;
    private readonly System.Diagnostics.Stopwatch jobTime = new System.Diagnostics.Stopwatch();
    private int jobMilliseconds;
    private Action finish, release;

    // Views, rebuilt by CreateGUI after every domain reload.
    private LevelEditorBoardView board;
    private VisualElement levelList, boardArea, panelColumn, progressRow, toast, mismatch;
    private Label levelTitle, unsavedBadge, releaseNote, emptyHint, toastText, zoomLabel, mismatchText;
    private Button heatmapButton, zoomOutButton, zoomInButton;
    private ProgressBar progressBar;
    private readonly List<Button> levelButtons = new List<Button>(), editButtons = new List<Button>();
    // Save, Playtest and the solver check: off while the shelf does not match the Orders.
    private readonly List<Button> matchedButtons = new List<Button>();
    private bool refreshQueued, listStale = true, mismatched;
    private IVisualElementScheduledItem toastTimer;

    // ---------------------------------------------------------------- lifecycle

    private void OnEnable()
    {
        titleContent = new GUIContent(T.WindowTitle);
        minSize = MinimumSize;
        saveChangesMessage = T.UnsavedQuestion;
        config = AssetDatabase.LoadAssetAtPath<LevelGenerationConfig>(ConfigPath);
        ownsConfig = !config;
        if (ownsConfig) config = LevelGenerationConfig.CreateDefaults();
        Undo.undoRedoPerformed += OnUndoRedo;
        RefreshList();
        if (working) { hasUnsavedChanges = dirty; Changed(false); }
        else if (asset) Select(asset, false);
        // A fresh window opens on the first level rather than an empty board.
        else if (levels.Count > 0) Select(levels[0], false);
    }

    // Also runs on every domain reload: keep the working copy, stop the worker.
    private void OnDisable()
    {
        Undo.undoRedoPerformed -= OnUndoRedo;
        CancelJob();
        if (ownsConfig && config) DestroyImmediate(config);
    }

    private void OnDestroy()
    {
        if (working) { Undo.ClearUndo(working); DestroyImmediate(working); }
    }

    // A blocked save keeps the window marked as unsaved, so closing it does not drop the edits.
    public override void SaveChanges()
    {
        if (Save()) base.SaveChanges();
    }

    private void OnUndoRedo()
    {
        if (!working) return;
        if (Shape() != fittedShape) FitFreeLanes();
        Changed(true, true);
    }

    private void Update()
    {
        if (job == null) return;
        if (!job.IsCompleted)
        {
            if (progressBar == null) return;
            ShowProgress();
            return;
        }
        var done = finish;
        EndJob();
        done?.Invoke();
        RequestRefresh();
    }

    // ---------------------------------------------------------------- views

    private void CreateGUI()
    {
        var root = rootVisualElement;
        var layout = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(LayoutPath);
        var style = AssetDatabase.LoadAssetAtPath<StyleSheet>(StylePath);
        if (!layout || !style)
        {
            root.Add(new HelpBox(T.MissingLayout(LayoutPath, StylePath), HelpBoxMessageType.Error));
            return;
        }
        root.styleSheets.Add(style);
        layout.CloneTree(root);
        root.Q("shell").RegisterCallback<KeyDownEvent>(OnKeyDown, TrickleDown.TrickleDown);

        var levelSearch = root.Q<TextField>("level-search");
        levelSearch.SetValueWithoutNotify(search);
        levelSearch.textEdition.placeholder = T.SearchLevels;
        levelSearch.RegisterValueChangedCallback(change => { search = change.newValue; BuildList(); });
        levelList = root.Q("level-list");
        releaseNote = root.Q<Label>("release-note");
        Bind("level-new", T.New, T.NewTip, NewLevel, null);
        Bind("level-duplicate", T.Duplicate, T.DuplicateTip, DuplicateLevel, levelButtons);
        Bind("level-delete", T.Delete, T.DeleteTip, DeleteLevel, levelButtons);
        Bind("level-up", T.Up, T.UpTip, () => MoveLevel(-1), levelButtons);
        Bind("level-down", T.Down, T.DownTip, () => MoveLevel(1), levelButtons);

        Bind("save", T.Save, T.SaveTip, () => Save(), matchedButtons);
        Bind("revert", T.Revert, T.RevertTip, Revert, editButtons);
        Bind("playtest", T.Playtest, T.PlaytestTip, Playtest, matchedButtons);
        Bind("solve", T.Solve, T.SolveTip, CheckSolvable, matchedButtons);
        Bind("restore", T.RestoreBackup, T.RestoreBackupTip, RestoreBackup, editButtons);
        Bind("top-up", T.TopUp, T.TopUpTip, TopUp, editButtons);
        mismatch = root.Q("mismatch");
        mismatchText = root.Q<Label>("mismatch-text");
        Bind("shortcuts", T.ShortcutsButton, T.ShortcutsTip, () => Toast(T.ShortcutsTip, false), null);
        Bind("cancel", T.Cancel, T.CancelTip, CancelByUser, null);
        zoomOutButton = Bind("zoom-out", T.ZoomOut, T.ZoomOutTip, () => SetZoom(board.ShownZoom - 1), null);
        zoomInButton = Bind("zoom-in", T.ZoomIn, T.ZoomInTip, () => SetZoom(board.ShownZoom + 1), null);
        heatmapButton = Bind("heatmap", T.Heatmap, T.HeatmapTip, () => { heatmap = !heatmap; RequestRefresh(); }, null);
        zoomLabel = root.Q<Label>("zoom-label");
        progressRow = root.Q("progress-row");
        progressBar = root.Q<ProgressBar>("progress");
        toast = root.Q("toast");
        toastText = root.Q<Label>("toast-text");
        root.Q<Label>("levels-heading").text = T.LevelsHeading;

        levelTitle = root.Q<Label>("level-title");
        unsavedBadge = root.Q<Label>("unsaved");
        unsavedBadge.text = T.Unsaved;
        emptyHint = root.Q<Label>("empty-hint");
        emptyHint.text = T.EmptyBoard;
        boardArea = root.Q("board-area");
        panelColumn = root.Q("panel-column");
        board = new LevelEditorBoardView(AssetDatabase.LoadAssetAtPath<ItemVisualLibrary>(VisualsPath),
            root.Q("palette"), root.Q("board-tools"), root.Q<ScrollView>("board"), Record, BrushChosen, SelectCell, reason => Toast(reason, true));
        board.ShownZoomChanged += RefreshZoom;
        BuildPanel(root.Q<ScrollView>("panel"));
        listStale = true;
        RefreshView();
    }

    private Button Bind(string name, string text, string tooltip, Action click, List<Button> group)
    {
        var button = rootVisualElement.Q<Button>(name);
        button.text = text;
        button.tooltip = tooltip;
        button.clicked += click;
        group?.Add(button);
        return button;
    }

    // Coalesces the refreshes of one frame; safe to call from inside pointer handlers.
    private void RequestRefresh()
    {
        if (refreshQueued || levelList == null) return;
        refreshQueued = true;
        rootVisualElement.schedule.Execute(() => { refreshQueued = false; RefreshView(); });
    }

    private void RefreshView()
    {
        if (levelList == null) return;
        levelTitle.text = working ? T.LevelTitle(working.levelNumber, working.name) : T.NoLevel;
        unsavedBadge.EnableInClassList(Hidden, !hasUnsavedChanges);
        emptyHint.EnableInClassList(Hidden, working);
        boardArea.EnableInClassList(Hidden, !working);
        panelColumn.EnableInClassList(Hidden, !working);
        heatmapButton.EnableInClassList("le-chip--on", heatmap);
        // Edits never change the level list; only rebuild it when a level was opened, saved or renamed.
        if (listStale) BuildList();
        var health = working ? Health() : null;
        mismatched = health != null && health.Differences.Count > 0;
        mismatch.EnableInClassList(Hidden, !mismatched);
        if (mismatched) mismatchText.text = T.Mismatch(health.Differences) + " " + T.MismatchBlocks;
        board.Show(working, heatmap, zoom, recentBrushes, SelectedCell, health?.OutsideLanes);
        RefreshZoom();
        RefreshChrome();
        RefreshPanel(health);
    }

    // Enabled states and progress, which follow the job state.
    private void RefreshChrome()
    {
        if (levelList == null) return;
        bool idle = job == null;
        foreach (var button in editButtons) button.SetEnabled(working && idle);
        foreach (var button in matchedButtons) button.SetEnabled(working && idle && !mismatched);
        foreach (var button in levelButtons) button.SetEnabled(asset && idle);
        progressRow.EnableInClassList(Hidden, idle);
        if (!idle) ShowProgress();
    }

    private void ShowProgress()
    {
        progressBar.value = Mathf.Min(1, jobTime.ElapsedMilliseconds / (float)jobMilliseconds) * PercentScale;
        progressBar.title = T.Progress(jobName, progressText, (int)jobTime.Elapsed.TotalSeconds, jobMilliseconds / MillisecondsPerSecond);
    }

    // The label shows the step on screen; zooming in is off while the board is already shrunk to fit.
    private void RefreshZoom()
    {
        int shown = board.ShownZoom;
        bool fitted = shown < zoom;
        zoomLabel.text = fitted ? T.ZoomFitted(LevelEditorBoardView.ZoomPercent(shown)) : T.ZoomPercent(LevelEditorBoardView.ZoomPercent(shown));
        zoomLabel.tooltip = fitted ? T.ZoomFittedTip : string.Empty;
        zoomOutButton.SetEnabled(shown > 0);
        zoomInButton.SetEnabled(!fitted && shown < LevelEditorBoardView.ZoomLevels - 1);
    }

    private void SetZoom(int value)
    {
        zoom = Mathf.Clamp(value, 0, LevelEditorBoardView.ZoomLevels - 1);
        RequestRefresh();
    }

    private void Toast(string text, bool error)
    {
        if (toast == null) return;
        toastText.text = text;
        toast.EnableInClassList("le-toast--error", error);
        toast.EnableInClassList(Hidden, false);
        toastTimer?.Pause();
        toastTimer = toast.schedule.Execute(() => toast.EnableInClassList(Hidden, true)).StartingIn(ToastMilliseconds);
    }

    private void BrushChosen(ItemType type)
    {
        recentBrushes.Remove(type);
        recentBrushes.Insert(0, type);
        if (recentBrushes.Count > MaxRecentBrushes) recentBrushes.RemoveRange(MaxRecentBrushes, recentBrushes.Count - MaxRecentBrushes);
    }

    // ---------------------------------------------------------------- shortcuts

    // The window shortcut wins over the global one (Ctrl+S saves the scene).
    [Shortcut(T.ShortcutSave, typeof(LevelEditorWindow), KeyCode.S, ShortcutModifiers.Action)]
    private static void SaveShortcut(ShortcutArguments arguments) => (arguments.context as LevelEditorWindow)?.Command(KeyCode.S, true);

    private void OnKeyDown(KeyDownEvent key)
    {
        if (Typing(key.target as VisualElement)) return;
        if (Command(key.keyCode, key.actionKey)) key.StopPropagation();
    }

    private static bool Typing(VisualElement element)
    {
        for (; element != null; element = element.parent)
            if (element.ClassListContains(TextField.ussClassName) || element.ClassListContains("unity-base-text-field")) return true;
        return false;
    }

    // One place for every key: the shortcut manager and the panel's key events both land here.
    private bool Command(KeyCode key, bool action)
    {
        if (!working) return false;
        if (action)
        {
            if (key == KeyCode.S) { Save(); return true; }
            if (key == KeyCode.Z) { Undo.PerformUndo(); return true; }
            if (key == KeyCode.Y) { Undo.PerformRedo(); return true; }
            return false;
        }
        if (key == KeyCode.Escape) { board.SelectMode(); SelectCell(-1, -1); return true; }
        if (key == KeyCode.Delete) return RemoveSelectedItem();
        int recent = key - KeyCode.Alpha1;
        if (recent < 0 || recent >= MaxRecentBrushes || recent >= recentBrushes.Count) return false;
        board.Choose(recentBrushes[recent]);
        return true;
    }

    // ---------------------------------------------------------------- level list

    private void RefreshList()
    {
        levels = LevelAssetStore.All();
        badges.Clear();
        foreach (var level in levels) badges[level] = LevelAudit.Inspect(level).Errors.Count;
        listStale = true;
        RequestRefresh();
    }

    private void BuildList()
    {
        listStale = false;
        levelList.Clear();
        foreach (var level in levels)
        {
            if (!level) continue;
            if (search.Length > 0 && level.name.IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0 &&
                (level.purpose ?? string.Empty).IndexOf(search, StringComparison.OrdinalIgnoreCase) < 0) continue;
            badges.TryGetValue(level, out int errors);
            var row = new VisualElement { tooltip = errors > 0 ? T.LevelErrorsTip(errors) : T.LevelOkTip };
            row.AddToClassList("le-level");
            row.EnableInClassList("le-level--selected", level == asset);
            var dot = new VisualElement { pickingMode = PickingMode.Ignore };
            dot.AddToClassList("le-dot");
            dot.AddToClassList(errors > 0 ? "le-dot--error" : "le-dot--ok");
            row.Add(dot);
            row.Add(LevelEditorBoardView.Text(T.LevelTitle(level.levelNumber, level.name), "le-level__name"));
            if (errors > 0) row.Add(LevelEditorBoardView.Text(errors.ToString(), "le-level__count"));
            var chosen = level;
            row.RegisterCallback<ClickEvent>(_ => { if (chosen != asset) Select(chosen, true); });
            levelList.Add(row);
        }
        int released = CosmicCargo.Player.LevelCatalog.ReleasedLevelCount;
        releaseNote.text = T.ReleaseNote(released);
        releaseNote.EnableInClassList(Hidden, levels.Count <= released);
    }

    private bool ConfirmLeave()
    {
        if (!hasUnsavedChanges) return true;
        int choice = EditorUtility.DisplayDialogComplex(T.WindowTitle, saveChangesMessage, T.Save, T.Cancel, T.Discard);
        if (choice == 1) return false;
        // A save that was blocked or declined keeps the level open, with its edits.
        return choice != 0 || Save();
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
        ForgetProof();
        shelfKey = working ? ShelfKey(working) : string.Empty;
        fittedShape = Shape();
        listStale = true;
        board?.Reset();
        ResetPanel();
        Changed(false);
        // A file that does not match its Orders says so at once, and cannot be saved until it does.
        if (working) Matched();
    }

    private void NewLevel()
    {
        if (!ConfirmLeave()) return;
        var created = LevelAssetStore.Create();
        RefreshList();
        Select(created, false);
    }

    private void DuplicateLevel()
    {
        if (!asset || !ConfirmLeave()) return;
        var copy = LevelAssetStore.Duplicate(asset);
        RefreshList();
        if (copy) Select(copy, false);
    }

    private void DeleteLevel()
    {
        if (!asset || !EditorUtility.DisplayDialog(T.WindowTitle, T.DeleteQuestion(asset.name), T.Delete, T.Cancel)) return;
        LevelAssetStore.Delete(asset);
        dirty = hasUnsavedChanges = false;
        RefreshList();
        Select(null, false);
    }

    private void MoveLevel(int offset)
    {
        int index = levels.IndexOf(asset), other = index + offset;
        if (index < 0 || other < 0 || other >= levels.Count || !ConfirmLeave()) return;
        LevelAssetStore.Swap(asset, levels[other]);
        RefreshList();
        Select(asset, false);
    }

    // ---------------------------------------------------------------- toolbar

    private void Revert()
    {
        if (hasUnsavedChanges && EditorUtility.DisplayDialog(T.WindowTitle, T.RevertQuestion, T.Discard, T.Cancel)) Select(asset, false);
    }

    private void RestoreBackup()
    {
        string backup = LevelAssetStore.LatestBackup(asset) ?? T.NoBackupName;
        if (!EditorUtility.DisplayDialog(T.WindowTitle, T.RestoreQuestion(asset.name, backup), T.Restore, T.Cancel)) return;
        if (!LevelAssetStore.RestoreLatest(asset)) Toast(T.NoBackup, true);
        RefreshList();
        Select(asset, false);
    }

    // Whether the shelf matches the Orders; says what is short or in excess when it does not.
    private bool Matched()
    {
        var differences = LevelItemBalance.Differences(working);
        if (differences.Count == 0) return true;
        Toast(T.Mismatch(differences), true);
        return false;
    }

    private void Playtest()
    {
        if (!working || !Matched()) return;
        if (!LevelPlaytest.Start(working, out string problem)) Toast(problem, true);
    }

    /// <summary>False when nothing was written: no level, a running job, items that do not match the Orders, or declined.</summary>
    private bool Save()
    {
        if (!working || !asset || job != null || !Matched()) return false;
        var errors = LevelAudit.Inspect(working).Errors;
        if (errors.Count > 0 && !EditorUtility.DisplayDialog(T.WindowTitle, T.SaveWithErrorsQuestion(errors.Count, T.Translate(errors[0])), T.Save, T.Cancel)) return false;
        LevelAssetStore.Save(working, asset);
        dirty = hasUnsavedChanges = false;
        Changed(false);
        RefreshList();
        Toast(T.Saved(asset.name), false);
        return true;
    }

    // ---------------------------------------------------------------- editing

    // Called before a change to the working copy; the change is inspected on the next frame.
    // Each frame's edit is its own undo step, whatever event caused it.
    private void Record(string action)
    {
        if (!edited) Undo.IncrementCurrentGroup();
        Undo.RecordObject(working, action);
        if (edited) return;
        edited = true;
        rootVisualElement.schedule.Execute(() => { edited = false; Changed(); });
    }

    // Called after a change: marks it unsaved and drops a proof of the earlier shelf. Undo brings stored layouts
    // back together with the shelf they were verified for, so they stay.
    private void Changed(bool unsaved = true, bool undone = false)
    {
        if (unsaved)
        {
            dirty = hasUnsavedChanges = true;
            DropStaleProof();
            // Stored layouts were verified for the old shelf; the game would play them instead of the edit.
            string key = working ? ShelfKey(working) : string.Empty;
            if (working && key != shelfKey && !undone) ForgetLayouts();
            shelfKey = key;
        }
        RequestRefresh();
    }

    private void ForgetLayouts()
    {
        if (working.placementVariants.Count == 0) return;
        working.placementVariants.Clear();
        working.placementFingerprint = string.Empty;
    }

    private static string ShelfKey(LevelData level) =>
        string.Join("/", level.shelfData.rows.SelectMany(row => row.cells).Select(cell => cell.inactive ? "-" : LevelSolver.Encode(cell)));

    // ---------------------------------------------------------------- jobs

    // The worker keeps to the time limit itself; the bar shows it.
    private void Run(string name, int seconds, Action<CancellationToken> work, Action done, Action always = null)
    {
        CancelJob();
        cancel = new CancellationTokenSource();
        var token = cancel.Token;
        jobName = name;
        progressText = T.ProgressStarting;
        jobMilliseconds = seconds * MillisecondsPerSecond;
        jobTime.Restart();
        release = always;
        string error = null;
        job = Task.Run(() =>
        {
            try { work(token); }
            catch (OperationCanceledException) { error = T.Cancelled; }
            catch (Exception exception) { error = exception.Message; Debug.LogException(exception); }
        });
        finish = () =>
        {
            if (error == null) done();
            else Toast(T.JobFailed(name, error), true);
        };
        RefreshChrome();
    }

    private void CancelByUser()
    {
        if (job == null) return;
        string name = jobName;
        var keep = salvage;
        CancelJob();
        if (keep?.Invoke() != true) Toast(T.JobCancelled(name), false);
    }

    private void CancelJob()
    {
        if (job == null) return;
        // The worker checks the token between steps; its result is dropped.
        cancel.Cancel();
        EndJob();
        RefreshChrome();
    }

    private void EndJob()
    {
        // The worker may still look at the token, so it is disposed after the worker is gone.
        var source = cancel;
        job.ContinueWith(_ => source.Dispose(), TaskScheduler.Default);
        var always = release;
        job = null;
        cancel = null;
        finish = release = null;
        salvage = null;
        jobTime.Stop();
        always?.Invoke();
    }
}
