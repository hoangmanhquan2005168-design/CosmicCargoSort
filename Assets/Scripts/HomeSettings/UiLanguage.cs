using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using TMPro;
using UnityEngine;

namespace CosmicCargo.Home
{
    /// <summary>Shared UI copy, driven by the saved language preference.</summary>
    public static class UiLanguage
    {
        [Serializable] private sealed class Entry { public string key, en, vi; }
        [Serializable] private sealed class Catalog { public Entry[] entries; }
        private sealed class Template
        {
            internal Entry Entry;
            internal Regex English, Vietnamese;
            internal int Arguments;
        }

        private static readonly Dictionary<string, string> Vietnamese = new();
        private static readonly Dictionary<string, string> English = new();
        private static readonly List<Template> Templates = new();
        private static bool loaded;
        public static TMP_FontAsset InterfaceFont => TMP_Settings.defaultFontAsset;

        public static string Canonical(string copy)
        {
            Load();
            if (string.IsNullOrEmpty(copy)) return copy ?? "";
            if (English.TryGetValue(copy, out var english)) return english;
            foreach (var template in Templates)
            {
                var match = template.Vietnamese.Match(copy);
                if (match.Success) return Format(template.Entry.en, match, template.Arguments, false);
            }
            return copy;
        }

        public static string Translate(string copy)
        {
            Load();
            if (string.IsNullOrEmpty(copy)) return copy ?? "";
            if (Application.isPlaying && CosmicPreferences.Instance.Language != "vi") return Canonical(copy);
            if (Vietnamese.TryGetValue(copy, out var vietnamese)) return vietnamese;
            foreach (var template in Templates)
            {
                var match = template.English.Match(copy);
                if (match.Success) return Format(template.Entry.vi, match, template.Arguments, true);
            }
            return copy;
        }

        private static string Format(string pattern, Match match, int count, bool toVietnamese)
        {
            var values = new object[count];
            for (int i = 0; i < count; i++)
            {
                string value = match.Groups["a" + i].Value;
                values[i] = toVietnamese ? Translate(value) : Canonical(value);
            }
            return string.Format(System.Globalization.CultureInfo.InvariantCulture, pattern, values);
        }

        private static Regex Pattern(string copy)
        {
            string expression = Regex.Escape(copy);
            expression = Regex.Replace(expression, @"\\\{(\d+)}", m => "(?<a" + m.Groups[1].Value + ">.+?)");
            return new Regex("\\A" + expression + "\\z", RegexOptions.CultureInvariant | RegexOptions.Singleline);
        }

        private static void Load()
        {
            if (loaded) return;
            loaded = true;
            var file = Resources.Load<TextAsset>("UI/InterfaceTranslations");
            if (!file) throw new InvalidOperationException("InterfaceTranslations is missing.");
            foreach (var entry in JsonUtility.FromJson<Catalog>(file.text).entries)
            {
                Vietnamese[entry.en] = entry.vi;
                English[entry.vi] = entry.en;
                var placeholders = Regex.Matches(entry.en, @"\{\d+}");
                if (placeholders.Count == 0) continue;
                Templates.Add(new Template { Entry = entry, English = Pattern(entry.en),
                    Vietnamese = Pattern(entry.vi), Arguments = placeholders.Count });
            }
            Templates.Sort((a, b) => b.Entry.en.Length.CompareTo(a.Entry.en.Length));
        }
    }
}
