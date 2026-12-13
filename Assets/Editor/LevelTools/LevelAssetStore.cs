using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Level assets on disk for the Level Editor: the released folder the game loads, numbered
/// Level_NNN; creation, duplication, deletion and reordering keep file names and levelNumber in
/// step. Every write is preceded by a copy of the old file outside Assets, which Revert restores.
/// </summary>
internal static class LevelAssetStore
{
    internal const string Folder = "Assets/Resources/Levels";
    private const string Prefix = "Level_";
    private const string NumberFormat = "000";
    private const string Extension = ".asset";
    private const string BackupFolder = "Library/LevelEditorBackups";
    private const string BackupStamp = "yyyyMMdd_HHmmss_fff";
    private const string RevertedExtension = ".reverted";
    private const string RenameSuffix = "_renaming";
    private const int NewLevelRows = 2, NewLevelColumns = ShelfLimits.MaxColumns;

    internal static string PathOf(int number) => $"{Folder}/{Prefix}{number.ToString(NumberFormat)}{Extension}";

    /// <summary>Every level in the released folder, by levelNumber.</summary>
    internal static List<LevelData> All() =>
        AssetDatabase.FindAssets("t:LevelData", new[] { Folder })
            .Select(AssetDatabase.GUIDToAssetPath)
            .Where(path => Path.GetDirectoryName(path)?.Replace('\\', '/') == Folder && IsNumbered(path))
            .Select(AssetDatabase.LoadAssetAtPath<LevelData>)
            .Where(level => level)
            .OrderBy(level => level.levelNumber)
            .ToList();

    // Only Level_NNN files are released levels; others (such as the legacy LevelData.asset) are left alone.
    private static bool IsNumbered(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        return name.StartsWith(Prefix, StringComparison.Ordinal) && name.Length > Prefix.Length && name.Substring(Prefix.Length).All(char.IsDigit);
    }

    private static int NextNumber() => All().Select(level => level.levelNumber).DefaultIfEmpty(0).Max() + 1;

    internal static LevelData Create()
    {
        var level = ScriptableObject.CreateInstance<LevelData>();
        level.levelNumber = NextNumber();
        for (int r = 0; r < NewLevelRows; r++)
        {
            var row = new RowData();
            for (int c = 0; c < NewLevelColumns; c++) row.cells.Add(new CellData());
            level.shelfData.rows.Add(row);
        }
        AssetDatabase.CreateAsset(level, PathOf(level.levelNumber));
        AssetDatabase.SaveAssets();
        return level;
    }

    /// <summary>The level with this number, created as an empty asset when the file does not exist yet.</summary>
    internal static LevelData LoadOrCreate(int number)
    {
        var level = AssetDatabase.LoadAssetAtPath<LevelData>(PathOf(number));
        if (level) return level;
        level = ScriptableObject.CreateInstance<LevelData>();
        level.levelNumber = number;
        AssetDatabase.CreateAsset(level, PathOf(number));
        AssetDatabase.SaveAssets();
        return level;
    }

    internal static LevelData Duplicate(LevelData source)
    {
        int number = NextNumber();
        string path = PathOf(number);
        if (!AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(source), path)) return null;
        var copy = AssetDatabase.LoadAssetAtPath<LevelData>(path);
        copy.levelNumber = number;
        EditorUtility.SetDirty(copy);
        AssetDatabase.SaveAssets();
        return copy;
    }

    internal static bool Delete(LevelData level)
    {
        string path = AssetDatabase.GetAssetPath(level);
        Backup(path);
        return AssetDatabase.DeleteAsset(path);
    }

    /// <summary>Swaps two levels' numbers and file names, so the game plays them in the new order.</summary>
    internal static void Swap(LevelData a, LevelData b)
    {
        string pathA = AssetDatabase.GetAssetPath(a), pathB = AssetDatabase.GetAssetPath(b);
        Backup(pathA);
        Backup(pathB);
        (a.levelNumber, b.levelNumber) = (b.levelNumber, a.levelNumber);
        EditorUtility.SetDirty(a);
        EditorUtility.SetDirty(b);
        string nameA = Path.GetFileNameWithoutExtension(pathA), nameB = Path.GetFileNameWithoutExtension(pathB);
        AssetDatabase.RenameAsset(pathA, nameA + RenameSuffix);
        AssetDatabase.RenameAsset(pathB, nameA);
        AssetDatabase.RenameAsset($"{Folder}/{nameA}{RenameSuffix}{Extension}", nameB);
        AssetDatabase.SaveAssets();
    }

    /// <summary>Copies the edited level over its asset after backing the old file up.</summary>
    internal static void Save(LevelData working, LevelData asset)
    {
        Backup(AssetDatabase.GetAssetPath(asset));
        string name = asset.name;
        EditorUtility.CopySerialized(working, asset);
        asset.name = name;
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssetIfDirty(asset);
    }

    internal static string Backup(string assetPath) => CopyAside(assetPath, Extension);

    private static string CopyAside(string assetPath, string extension)
    {
        if (string.IsNullOrEmpty(assetPath) || !File.Exists(assetPath)) return null;
        Directory.CreateDirectory(BackupFolder);
        string file = $"{BackupFolder}/{Path.GetFileNameWithoutExtension(assetPath)}_{DateTime.Now.ToString(BackupStamp)}{extension}";
        File.Copy(assetPath, file);
        return file;
    }

    /// <summary>Newest backup of a level file, or null.</summary>
    internal static string LatestBackup(LevelData asset)
    {
        if (!Directory.Exists(BackupFolder)) return null;
        string name = Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(asset));
        return Directory.GetFiles(BackupFolder, name + "_*" + Extension).OrderByDescending(file => file, StringComparer.Ordinal).FirstOrDefault();
    }

    /// <summary>
    /// Puts the newest backup back over the asset and consumes it, so each Revert steps one save
    /// further back. The replaced file is kept aside under a separate extension, never lost.
    /// </summary>
    internal static bool RestoreLatest(LevelData asset)
    {
        string backup = LatestBackup(asset);
        if (backup == null) return false;
        string path = AssetDatabase.GetAssetPath(asset);
        CopyAside(path, RevertedExtension);
        File.Copy(backup, path, true);
        File.Delete(backup);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        return true;
    }
}
