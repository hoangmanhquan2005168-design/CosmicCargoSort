using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// Drives the Level Editor window's own commands on in-memory copies of real levels and checks that none of
// them loses or invents items. Commands are called by name, so the same tests also run on older versions of
// the window. The window is never shown and nothing is saved.
public sealed class LevelEditorItemCountTests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const int Width = ShelfLimits.LanesPerCell, MatchSize = ShelfLimits.LanesPerCell;
    private const int Chains = 500, MinSteps = 20, MaxSteps = 40, Seed = 20261212;
    private static readonly int[] Levels = { 5, 10, 15, 20, 30 };
    private static readonly (int rows, int columns)[] Shelves = { (2, 2), (3, 2), (3, 3), (4, 3) };
    private LevelEditorWindow window;
    private LevelData copy;

    [SetUp] public void OpenWindow()
    {
        window = ScriptableObject.CreateInstance<LevelEditorWindow>();
        Call("CreateGUI");
    }

    [TearDown] public void CloseWindow()
    {
        if (window) Object.DestroyImmediate(window);
        if (copy) Object.DestroyImmediate(copy);
    }

    private object Call(string name, params object[] arguments) => Invoke(window, name, arguments);
    private static object Invoke(object target, string name, object[] arguments) =>
        target.GetType().GetMethods(Any).First(m => m.Name == name && m.GetParameters().Length == arguments.Length).Invoke(target, arguments);
    private static FieldInfo Field(object target, string name) => target.GetType().GetField(name, Any);
    private object Get(string name) => Field(window, name).GetValue(window);
    private void Set(string name, object value) => Field(window, name)?.SetValue(window, value);
    private object Board => Get("board");
    private LevelData Working => (LevelData)Get("working");

    private void OpenCopy(int number)
    {
        var previous = copy;
        copy = Object.Instantiate(Resources.Load<LevelData>($"Levels/Level_{number:000}"));
        copy.hideFlags = HideFlags.HideAndDontSave;
        Call("Select", copy, false);
        // Hands the opened level to the board, as the next frame would.
        Call("RefreshView");
        Set("laneAuto", true);
        Set("layersAuto", true);
        Set("hideFirstWave", true);
        if (previous) Object.DestroyImmediate(previous);
    }

    // Every command of one frame is one undo step; without a running panel the frame is ended by hand.
    private void Step(Action action)
    {
        Set("edited", false);
        action();
        Set("edited", false);
        Undo.FlushUndoRecordObjects();
    }

    private static int[] OnShelf(LevelData level)
    {
        var counts = new int[ItemTypeCatalog.Count];
        foreach (var cell in level.shelfData.rows.SelectMany(row => row.cells))
            for (int lane = 0; lane < Width; lane++) foreach (var type in cell.GetStack(lane).items) counts[(int)type]++;
        return counts;
    }

    private static int[] Needed(LevelData level)
    {
        var counts = new int[ItemTypeCatalog.Count];
        foreach (var requirement in level.orders.SelectMany(order => order.requirements)) counts[(int)requirement.type] += MatchSize * requirement.quantity;
        return counts;
    }

    // Everything the commands edit, position by position.
    private static string State(LevelData level)
    {
        var text = new StringBuilder();
        foreach (var row in level.shelfData.rows)
        {
            foreach (var cell in row.cells)
            {
                text.Append(cell.inactive ? "x" : "o");
                for (int lane = 0; lane < Width; lane++) { foreach (var type in cell.GetStack(lane).items) text.Append((char)('A' + (int)type)); text.Append('|'); }
            }
            text.Append('/');
        }
        foreach (var order in level.orders) foreach (var requirement in order.requirements) text.Append(requirement.type).Append(requirement.quantity).Append(';');
        return text.ToString();
    }

    private (int rows, int columns) Shape => (Working.shelfData.rows.Count, Working.shelfData.rows[0].cells.Count);

    [TestCase(3, 3)] [TestCase(3, 2)] [TestCase(4, 2)]
    public void ResizingLevelElevenKeepsAllThirtyThreeItems(int rows, int columns)
    {
        OpenCopy(11);
        Assert.That(OnShelf(Working).Sum(), Is.EqualTo(33));
        var before = State(Working);
        Step(() => Call("SetShelf", rows, columns));
        Assert.That(Shape, Is.EqualTo((rows, columns)));
        Assert.That(OnShelf(Working), Is.EqualTo(Needed(Working)));
        Undo.PerformUndo();
        Assert.That(State(Working), Is.EqualTo(before), "Undo brings every item back to its place.");
    }

    [Test] public void ResizingBackAndForthKeepsItemsAndUndoesStepByStep()
    {
        OpenCopy(11);
        var states = new List<string> { State(Working) };
        foreach (var (rows, columns) in new[] { (3, 3), (2, 2), (3, 3), (4, 3), (3, 2), (4, 3) })
        {
            Step(() => Call("SetShelf", rows, columns));
            Assert.That(OnShelf(Working), Is.EqualTo(Needed(Working)), $"{rows}x{columns}");
            states.Add(State(Working));
        }
        for (int i = states.Count - 2; i >= 0; i--)
        {
            Undo.PerformUndo();
            Assert.That(State(Working), Is.EqualTo(states[i]), "undo " + i);
        }
    }

    [TestCase("RemoveLayer")] [TestCase("FillLayer")] [TestCase("FillLane")]
    public void LayerCommandsNeverDropOrInventItems(string command)
    {
        OpenCopy(10);
        for (int row = 0; row < Working.shelfData.rows.Count; row++)
            for (int column = 0; column < Working.shelfData.rows[row].cells.Count; column++)
            {
                int r = row, c = column;
                Step(() => LayerCommand(command, r, c, 0, 1, Working.orders[0].requirements[0].type));
                Assert.That(OnShelf(Working), Is.EqualTo(Needed(Working)), $"{command} at {r},{c}");
            }
    }

    private void LayerCommand(string command, int row, int column, int lane, int layer, ItemType brush)
    {
        var cell = Working.shelfData.rows[row].cells[column];
        if (cell.inactive) return;
        Field(Board, "Brush").SetValue(Board, brush);
        Field(Board, "Layer").SetValue(Board, layer);
        if (command == "RemoveLayer") Invoke(Board, command, new object[] { row, column, cell });
        else if (command == "FillLayer") Invoke(Board, command, new object[] { cell });
        else Invoke(Board, command, new object[] { cell, lane, layer + 1 });
    }

    /// <summary>
    /// Long random sessions: after every command the shelf holds exactly three items per match of every type,
    /// or the command was refused and nothing moved. Undo and redo return to the exact earlier shelf.
    /// </summary>
    [Test] public void RandomSessionsConserveEveryItem()
    {
        var random = new System.Random(Seed);
        var used = new SortedDictionary<string, (int done, int still)>();
        int steps = 0, undos = 0;
        for (int chain = 0; chain < Chains; chain++)
        {
            OpenCopy(Levels[chain % Levels.Length]);
            var (startRows, startColumns) = Shelves[chain / Levels.Length % Shelves.Length];
            Step(() => Call("SetShelf", startRows, startColumns));
            Assert.That(OnShelf(Working), Is.EqualTo(Needed(Working)), $"session {chain}: first resize");
            var history = new List<string> { State(Working) };
            int at = 0, length = random.Next(MinSteps, MaxSteps + 1);
            for (int step = 0; step < length; step++, steps++)
            {
                string before = State(Working), command = null;
                var counts = OnShelf(Working);
                bool ordersChanged = false;
                int kind = random.Next(16);
                if (kind == 14 && at > 0)
                {
                    command = "undo";
                    Undo.PerformUndo();
                    // A recorded command that changed nothing is a step of its own.
                    if (State(Working) != before) { at--; undos++; }
                    Assert.That(State(Working), Is.EqualTo(history[at]), Context(chain, step, command));
                }
                else if (kind == 15 && at < history.Count - 1)
                {
                    command = "redo";
                    Undo.PerformRedo();
                    if (State(Working) != before) at++;
                    Assert.That(State(Working), Is.EqualTo(history[at]), Context(chain, step, command));
                }
                else
                {
                    Step(() => command = RandomCommand(kind, random, out ordersChanged));
                    string after = State(Working);
                    if (after != before) { history.RemoveRange(at + 1, history.Count - at - 1); history.Add(after); at++; }
                    if (!ordersChanged) Assert.That(OnShelf(Working), Is.EqualTo(counts), Context(chain, step, command));
                }
                Assert.That(OnShelf(Working), Is.EqualTo(Needed(Working)), Context(chain, step, command));
                used.TryGetValue(command, out var tally);
                used[command] = State(Working) == before ? (tally.done, tally.still + 1) : (tally.done + 1, tally.still);
            }
        }
        Debug.Log($"LevelEditorItemCountTests: {Chains} sessions, {steps} commands, {undos} undos. Changed/unchanged: " +
                  string.Join(", ", used.Select(pair => $"{pair.Key} {pair.Value.done}/{pair.Value.still}")));
    }

    private static string Context(int chain, int step, string command) => $"session {chain}, step {step}: {command}";

    private string RandomCommand(int kind, System.Random random, out bool ordersChanged)
    {
        ordersChanged = false;
        var rows = Working.shelfData.rows;
        int row = random.Next(rows.Count), column = random.Next(rows[row].cells.Count), lane = random.Next(Width);
        var cell = rows[row].cells[column];
        int toRow = random.Next(rows.Count), toColumn = random.Next(rows[toRow].cells.Count), toLane = random.Next(Width);
        var brush = Working.orders[random.Next(Working.orders.Count)].requirements[0].type;
        int layer = random.Next(LevelShelfFiller.MaxLayers);
        switch (kind)
        {
            case 0: case 1:
                var (toRows, toColumns) = Shelves[random.Next(Shelves.Length)];
                Call("SetShelf", toRows, toColumns);
                return "resize";
            case 2:
                // Sizes outside the game's limits are clamped.
                Call("SetShelf", random.Next(0, 6), random.Next(0, 5));
                return "resize (any size)";
            case 3: Call("FillItems"); return "fill";
            case 4: Call("Reshuffle"); return "reshuffle";
            case 5:
                Set("laneAuto", random.Next(2) == 0);
                Set("laneMin", random.Next(1, 3));
                Set("laneMax", random.Next(1, 4));
                Set("laneFree", random.Next(0, 10));
                Set("laneFreeTyped", Get("laneFree"));
                Set("hideFirstWave", random.Next(2) == 0);
                return "limits";
            case 6:
                var extra = (IDictionary)Field(Board, "capacity").GetValue(Board);
                extra[(row, column)] = layer + 1;
                return "add layer";
            case 7: LayerCommand("RemoveLayer", row, column, lane, layer, brush); return "remove layer";
            case 8: LayerCommand("FillLayer", row, column, lane, layer, brush); return "fill layer";
            case 9: LayerCommand("FillLane", row, column, lane, layer, brush); return "fill lane";
            case 10:
                int items = Enumerable.Range(0, Width).Sum(i => cell.GetStack(i).Count);
                Invoke(Board, "SetActive", new object[] { cell, cell.inactive, items });
                return "switch Cell";
            case 11:
                if (cell.inactive || rows[toRow].cells[toColumn].inactive) return "drag";
                Field(Board, "Layer").SetValue(Board, layer);
                Invoke(Board, "Drop", new object[] { (row, column, lane), (toRow, toColumn, toLane) });
                return "drag";
            case 12:
                Call("MoveInCell", cell, (lane, layer), (toLane, random.Next(LevelShelfFiller.MaxLayers)));
                return "drag in Cell";
            default:
                // One more or one fewer match, then the fill that follows; an Order the shelf cannot hold is taken back.
                ordersChanged = true;
                Call("Record", "test");
                var requirement = Working.orders[random.Next(Working.orders.Count)].requirements[0];
                int old = requirement.quantity;
                requirement.quantity = Math.Max(1, old + (random.Next(2) == 0 ? 1 : -1));
                Call("FillItems");
                if (OnShelf(Working).SequenceEqual(Needed(Working))) return "order, then fill";
                requirement.quantity = old;
                return "order refused";
        }
    }
}
