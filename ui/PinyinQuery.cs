using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Kcs
{
    // One query per search change. Reuse its scratch space across all visible rows.
    internal sealed class PinyinQuery
    {
        private sealed class Reading
        {
            public readonly string[] Syllables;
            public readonly string[] Spellings;

            public Reading(params string[] syllables)
            {
                Syllables = syllables;
                var forms = new HashSet<string>(StringComparer.Ordinal);
                foreach (var s in syllables)
                {
                    AddFinals(forms, s);
                    if (s.Length > 1 && "zcs".IndexOf(s[0]) >= 0)
                        AddFinals(forms, s[1] == 'h' ? s.Remove(1, 1) : s.Insert(1, "h"));
                    if (s == "lu" || s == "nu") forms.Add(s[0] + "v");
                }
                Spellings = new List<string>(forms).ToArray();
            }

            private static void AddFinals(HashSet<string> forms, string syllable)
            {
                forms.Add(syllable);
                if (syllable.EndsWith("ng", StringComparison.Ordinal))
                    forms.Add(syllable.Substring(0, syllable.Length - 1));
                else if (syllable.EndsWith("n", StringComparison.Ordinal))
                    forms.Add(syllable + "g");
            }

            public bool SoundsLike(Reading other)
            {
                if (this == other) return true;
                foreach (string s in Syllables)
                    if (Array.IndexOf(other.Syllables, s) >= 0) return true;
                return false;
            }
        }

        private static readonly Dictionary<char, char> Variants = new Dictionary<char, char>();
        private static readonly Dictionary<char, Reading> Table = LoadTable();

        private static Dictionary<char, Reading> LoadTable()
        {
            var table = new Dictionary<char, Reading>();
            using (var reader = new StreamReader(typeof(PinyinQuery).Assembly.GetManifestResourceStream("Kcs.Pinyin.txt")))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    string[] groups = line.Split(' ');
                    var reading = new Reading(groups[0]);
                    for (int i = 1; i < groups.Length; i++)
                    {
                        string forms = groups[i];
                        table[forms[0]] = reading;
                        for (int j = 1; j < forms.Length; j++) Variants[forms[j]] = forms[0];
                    }
                }
            }

            // The general table supplies a single reading. Include common alternate readings
            // and Japanese character forms found in POI ship names and class names.
            const string japanese = "蔵浜軽戦駆暁満峯歳択黒巻穂稲戸対叡皐楽";
            const string chinese  = "藏滨轻战驱晓满峰岁择黑卷穗稻户对睿皋乐";
            for (int i = 0; i < japanese.Length; i++) Variants[japanese[i]] = chinese[i];
            table['长'] = new Reading("chang", "zhang");
            table['藏'] = new Reading("cang", "zang");
            table['滨'] = new Reading("bin", "bang");
            table['朝'] = new Reading("chao", "zhao");
            table['薄'] = new Reading("bo", "bao");
            table['曾'] = new Reading("zeng", "ceng");
            table['泊'] = new Reading("bo", "po");
            table['霰'] = new Reading("xian", "san");
            table['重'] = new Reading("zhong", "chong");
            table['乐'] = new Reading("le", "yue");
            table['行'] = new Reading("xing", "hang");
            table['和'] = new Reading("he", "huo");
            table['给'] = new Reading("ji", "gei");
            return table;
        }

        // Fold full-width text, tone marks and syllable separators without changing the CSV.
        public static string Fold(string text)
        {
            var key = new StringBuilder(text.Length);
            foreach (char c in text.Normalize(NormalizationForm.FormKD).ToLowerInvariant())
            {
                if (char.IsWhiteSpace(c) || "'’.-_:\u0300\u0301\u0304\u030C\u0308".IndexOf(c) >= 0)
                    continue;
                char simple;
                key.Append(Variants.TryGetValue(c, out simple) ? simple : c);
            }
            return key.ToString().Normalize(NormalizationForm.FormC);
        }

        private readonly string pattern;
        private readonly bool[] reached;
        public readonly string Text;

        public PinyinQuery(string text)
        {
            Text = text;
            pattern = Fold(text);
            reached = new bool[pattern.Length + 1];
        }

        public bool Matches(string key, bool whole = false)
        {
            if (pattern.Length == 0 || pattern.Length > key.Length * 7) return false;
            // A lone Han character should match its variants, not every homophone (风 vs 凤).
            if (pattern.Length == 1 && Table.ContainsKey(pattern[0]))
                return whole ? key == pattern : key.Contains(pattern);

            // reached[i] means the previous character can end a match of i input characters.
            // Walk backwards so one character consumes just one syllable (or its prefix).
            // This handles mixed input such as 雪feng and xfg without expanding all combinations.
            Array.Clear(reached, 0, reached.Length);
            for (int k = 0; k < key.Length; k++)
            {
                reached[0] = !whole || k == 0;
                Reading reading;
                Table.TryGetValue(key[k], out reading);
                for (int i = pattern.Length - 1; i >= 0; i--)
                {
                    if (!reached[i]) continue;
                    reached[i] = false;
                    char input = pattern[i];
                    if (input == key[k]) reached[i + 1] = true;
                    if (reading == null) continue;

                    if (input >= 'a' && input <= 'z')
                    {
                        foreach (string spelling in reading.Spellings)
                        {
                            for (int j = 0; j < spelling.Length && i + j < pattern.Length; j++)
                            {
                                if (spelling[j] != pattern[i + j]) break;
                                reached[i + j + 1] = true;
                            }
                        }
                    }
                    else
                    {
                        Reading typed;
                        if (Table.TryGetValue(input, out typed) && reading.SoundsLike(typed))
                            reached[i + 1] = true;
                    }
                }
                if (reached[pattern.Length] && (!whole || k == key.Length - 1)) return true;
                reached[pattern.Length] = false;
            }
            return false;
        }
    }
}
