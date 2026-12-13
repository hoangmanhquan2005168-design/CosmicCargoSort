using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using T = LevelEditorText;

/// <summary>
/// Proving the shelf on screen: "Kiểm tra giải được" (<see cref="LevelProver"/>), "Sinh đến khi giải được"
/// (<see cref="LevelFillSearch"/>) and the card that shows every Order of the result. Both run on a worker
/// thread with Cancel; a proof belongs to one exact shelf and its Orders, and goes away when either changes.
/// </summary>
internal sealed partial class LevelEditorWindow
{
    private const int MaxProofSeconds = 120, MaxFillTries = 500, MaxFillSeconds = 600;

    [SerializeField] private int proofSeconds = 15, fillTries = 30, fillSeconds = 60;
    private LevelProver.Report proof;
    private LevelFillSearch.Result fillResult;
    // The shelf and Orders the proof and the search result are about.
    private string proofKey = string.Empty;
    // What to do with a search the designer cancels; true when it left a result.
    private Func<bool> salvage;

    private static string ProofKey(LevelData level) => ShelfKey(level) + "|" + string.Join(";", level.orders.Select(order =>
        string.Join(",", order.requirements.Select(requirement => (int)requirement.type + ":" + requirement.quantity))));

    private void ForgetProof()
    {
        proof = null;
        fillResult = null;
        proofKey = string.Empty;
    }

    // After an edit: a proof of another shelf says nothing about this one, and neither would a running job.
    private void DropStaleProof()
    {
        if (!working || (job == null && proof == null && fillResult == null) || ProofKey(working) == proofKey) return;
        ForgetProof();
        if (job == null) return;
        string name = jobName;
        CancelJob();
        Toast(T.JobOutdated(name), false);
    }

    // ---------------------------------------------------------------- check

    private void CheckSolvable()
    {
        if (job != null || !working || !Matched()) return;
        if (!Readable(out var level)) return;
        var cells = LevelFillSearch.Encode(level);
        var orders = LevelFillSearch.Orders(level);
        DestroyImmediate(level);
        ForgetProof();
        proofKey = ProofKey(working);
        LevelProver.Report report = null;
        var settings = new LevelProver.Settings { Milliseconds = proofSeconds * MillisecondsPerSecond, Seed = NewSeed(), Progress = (stage, run) => progressText = T.ProofStage(stage, run) };
        Run(T.Solve, proofSeconds, token => report = LevelProver.Prove(cells, orders, settings, token), () =>
        {
            proof = report;
            Toast(T.ProofToast(report), report.Verdict != LevelProver.Verdict.Proven);
        });
        RequestRefresh();
    }

    // A copy of the level for the worker; false with a message when the level has errors to fix first.
    private bool Readable(out LevelData level)
    {
        level = Instantiate(working);
        level.hideFlags = HideFlags.HideAndDontSave;
        // The check is about the shelf on screen, not stored layouts.
        level.placementVariants.Clear();
        var errors = LevelAudit.Inspect(level).Errors;
        if (errors.Count == 0) return true;
        DestroyImmediate(level);
        Toast(T.FixErrorsFirst + ": " + T.Translate(errors[0]), true);
        return false;
    }

    // ---------------------------------------------------------------- generate until proven

    private void FillUntilProven()
    {
        if (job != null || !working) return;
        var plan = Plan();
        if (!plan.Ok) { Toast(PlanProblem(plan), true); return; }
        var scratch = Instantiate(working);
        scratch.hideFlags = HideFlags.HideAndDontSave;
        ForgetProof();
        proofKey = ProofKey(working);
        LevelFillSearch.Result result = null;
        var settings = new LevelFillSearch.Settings
        {
            Auto = laneAuto, Min = laneMin, Max = laneMax, Layers = layersAuto ? 0 : layerCount, Free = FreeLanes, Hide = hideFirstWave,
            Tries = fillTries, Milliseconds = fillSeconds * MillisecondsPerSecond, Seed = NewSeed(),
            Progress = (tried, proven) => progressText = T.FillProgress(tried, fillTries, proven),
            Advising = () => progressText = T.FillAdvising
        };
        Run(T.FillUntil, fillSeconds, token => LevelFillSearch.Run(scratch, settings, kept => result = kept, token), () => ShowFill(result),
            () => DestroyImmediate(scratch));
        // Cancelling keeps a shelf that is already proven; without one the shelf stays as it was.
        salvage = () =>
        {
            if (result?.Cells == null) return false;
            ShowFill(result);
            return true;
        };
        RequestRefresh();
    }

    // Puts the proven shelf on the level as one undo step, or explains what was tried.
    private void ShowFill(LevelFillSearch.Result result)
    {
        fillResult = result;
        if (result.Cells == null)
        {
            Toast(T.FillFailed(result), true);
            RequestRefresh();
            return;
        }
        Record(T.UndoFillUntil);
        LevelFillSearch.Apply(working, result.Cells);
        proof = result.Report;
        proofKey = ProofKey(working);
        extraLayers = 0;
        Toast(T.FillDone(result), !result.Clean);
    }

    private void BuildFillUntil(VisualElement card, LevelShelfFiller.Plan plan)
    {
        var until = LevelEditorBoardView.Button(T.FillUntil, T.FillUntilTip, FillUntilProven, "le-button");
        until.name = "fill-until";
        until.AddToClassList("le-button--wide");
        until.SetEnabled(plan.Ok && job == null);
        card.Add(until);
        var limits = Row("le-row");
        limits.Add(LimitInput("fill-tries", T.FillTries, T.FillTriesTip, fillTries, value => fillTries = Mathf.Clamp(value, 1, MaxFillTries)));
        limits.Add(LimitInput("fill-seconds", T.FillSeconds, T.FillSecondsTip, fillSeconds, value => fillSeconds = Mathf.Clamp(value, 1, MaxFillSeconds)));
        card.Add(limits);
        if (fillResult == null) return;
        var summary = LevelEditorBoardView.Text(T.FillSummary(fillResult), fillResult.Cells != null ? "le-hint-text" : "le-problem");
        summary.name = "fill-summary";
        card.Add(summary);
        foreach (var advice in fillResult.Advice) card.Add(LevelEditorBoardView.Text(T.FillAdvice(advice, laneAuto), "le-hint-text"));
    }

    private VisualElement LimitInput(string name, string label, string tooltip, int value, Action<int> set)
    {
        var field = IntInput(label, tooltip, value, typed => { set(typed); RequestRefresh(); });
        field.name = name;
        field.AddToClassList("le-field--compact");
        return field;
    }

    // ---------------------------------------------------------------- result card

    private void BuildProof()
    {
        var card = Card(T.SectionProof);
        card.name = "proof";
        card.Add(LimitInput("proof-seconds", T.ProofSeconds, T.ProofSecondsTip, proofSeconds, value => proofSeconds = Mathf.Clamp(value, 1, MaxProofSeconds)));
        if (proof == null) { card.Add(LevelEditorBoardView.Text(T.ProofHint, "le-hint-text")); return; }

        bool proven = proof.Verdict == LevelProver.Verdict.Proven, impossible = proof.Verdict == LevelProver.Verdict.Impossible;
        var verdict = Pill(T.ProofVerdict(proof), proven ? "le-pill--ok" : impossible ? "le-pill--bad" : "le-pill--near");
        verdict.name = "proof-verdict";
        card.Add(verdict);
        card.Add(LevelEditorBoardView.Text(T.ProofDetail(proof), "le-hint-text"));
        if (!proven)
        {
            var cause = LevelEditorBoardView.Text(T.ProofCause(proof), "le-problem");
            cause.name = "proof-cause";
            card.Add(cause);
        }
        var head = Row("le-proof-row");
        head.AddToClassList("le-proof-row--head");
        foreach (var (text, tooltip, column) in new[] { (T.ProofOrder, string.Empty, "le-proof-number"), (T.OrderItem, string.Empty, "le-proof-item"), (T.Wave, T.WaveTip, "le-proof-number"),
                     (T.ProofMove, T.ProofMoveTip(proven), "le-proof-move"), (T.ProofSteps, T.ProofStepsTip, "le-proof-move") })
        {
            var label = LevelEditorBoardView.Text(text, column);
            label.tooltip = tooltip;
            head.Add(label);
        }
        card.Add(head);
        var waves = LevelShelfFiller.EffectiveWaves(working.orders);
        for (int k = 0; k < proof.Orders.Length && k < working.orders.Count; k++) card.Add(ProofRow(k, waves[k]));
        var ending = LevelEditorBoardView.Text(T.ProofEnding(proof), "le-proof-ending");
        ending.name = "proof-ending";
        ending.EnableInClassList("le-proof-ending--ok", proven);
        card.Add(ending);
    }

    private VisualElement ProofRow(int k, int wave)
    {
        var result = proof.Orders[k];
        bool finished = result.FinishedAt > 0;
        var row = Row("le-proof-row");
        row.name = "proof-order-" + k;
        row.EnableInClassList("le-proof-row--stuck", !finished && k == proof.Order);
        row.Add(LevelEditorBoardView.Text((k + 1).ToString(), "le-proof-number"));
        var items = Row("le-proof-item");
        var requirements = working.orders[k].requirements;
        foreach (var requirement in requirements)
        {
            var icon = board.Icon(requirement.type);
            icon.AddToClassList("le-type__icon");
            items.Add(icon);
        }
        // Two names do not fit; the icons stay and the tooltip has both.
        items.Add(LevelEditorBoardView.Text(requirements.Count == 1 ? requirements[0].type.ToString() : string.Empty, "le-type__name"));
        items.tooltip = string.Join(", ", requirements.Select(requirement => T.ProofNeed(requirement.type.ToString(), requirement.quantity)));
        row.Add(items);
        row.Add(LevelEditorBoardView.Text(wave.ToString(), "le-proof-number"));
        row.Add(LevelEditorBoardView.Text(finished ? result.FinishedAt.ToString() : T.ProofNotFinished, "le-proof-move"));
        row.Add(LevelEditorBoardView.Text(T.ProofStepCount(result.Steps), "le-proof-move"));
        return row;
    }
}
