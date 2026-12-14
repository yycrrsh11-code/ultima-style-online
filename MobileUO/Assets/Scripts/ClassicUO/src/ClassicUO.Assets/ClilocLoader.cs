// SPDX-License-Identifier: BSD-2-Clause

using ClassicUO.IO;
using ClassicUO.Configuration;
using ClassicUO.Utility;
using ClassicUO.Utility.Logging;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace ClassicUO.Assets
{
    public sealed class ClilocLoader : UOFileLoader
    {
        private static readonly Regex ClilocPlaceholderRegex = new Regex("~[^~]+~", RegexOptions.Compiled);
        private string _cliloc;
        private bool _useKoreanOverrides;
        private readonly Dictionary<int, string> _entries = new Dictionary<int, string>();

        public ClilocLoader(UOFileManager fileManager) : base(fileManager)
        {
        }

        public void Load(string lang)
        {
            if (string.IsNullOrEmpty(lang))
            {
                lang = "enu";
            }

            _useKoreanOverrides = string.Equals(lang, "KOR", StringComparison.OrdinalIgnoreCase)
                || (Settings.GlobalSettings.UiLanguage ?? string.Empty).StartsWith("ko", StringComparison.OrdinalIgnoreCase);
            // The client data files use lowercase language suffixes (Cliloc.kor/enu).
            // Normalize the setting so KOR also resolves on case-sensitive Android storage.
            _cliloc = $"Cliloc.{lang.ToLowerInvariant()}";
            Log.Trace($"searching for: '{_cliloc}'");

            if (!File.Exists(FileManager.GetUOFilePath(_cliloc)))
            {
                Log.Warn($"'{_cliloc}' not found. Rolled back to Cliloc.enu");

                _cliloc = "Cliloc.enu";
            }

            Load();
        }

        public override void Load()
        {
            if (string.IsNullOrEmpty(_cliloc))
            {
                _cliloc = "Cliloc.enu";
            }

            string path = FileManager.GetUOFilePath(_cliloc);

            if (!File.Exists(path))
            {
                Log.Error($"cliloc not found: '{path}'");
                return;
            }

            Dictionary<int, string> englishEntries;
            if (string.Compare(_cliloc, "cliloc.enu", StringComparison.InvariantCultureIgnoreCase) != 0)
            {
                string enupath = FileManager.GetUOFilePath("Cliloc.enu");
                ReadCliloc(enupath);
                englishEntries = new Dictionary<int, string>(_entries);
                ReadCliloc(path);
            }
            else
            {
                ReadCliloc(path);
                englishEntries = new Dictionary<int, string>(_entries);
            }

            if (_useKoreanOverrides)
            {
                ApplyKoreanGlossary();
                ApplyKoreanOverrides();
                ApplyKoreanPlaceholderCorrections(englishEntries);
                ApplyDuplicateKoreanStrings(englishEntries);
                ApplyWordsOfPower(englishEntries);
            }
        }

        private void ApplyWordsOfPower(Dictionary<int, string> englishEntries)
        {
            UnityEngine.TextAsset asset = UnityEngine.Resources.Load<UnityEngine.TextAsset>(
                "Localization/ko-KR/words-of-power"
            );

            if (asset == null || string.IsNullOrWhiteSpace(asset.text))
            {
                return;
            }

            HashSet<string> values = JsonSerializer.Deserialize<HashSet<string>>(asset.text);
            if (values == null || values.Count == 0)
            {
                return;
            }

            HashSet<string> words = new HashSet<string>(values, StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<int, string> entry in englishEntries)
            {
                string power = entry.Value.Trim(' ', '\t', '\r', '\n', '.', ',', '!', '?', ';', ':', '\'', '"', '(', ')', '[', ']', '{', '}');
                if (words.Contains(power))
                {
                    // Words of Power are game audio/animation cues and remain verbatim.
                    _entries[entry.Key] = string.Intern(entry.Value);
                }
            }

            UnityEngine.TextAsset protectedAsset = UnityEngine.Resources.Load<UnityEngine.TextAsset>(
                "Localization/ko-KR/protected-special-phrases"
            );

            if (protectedAsset == null || string.IsNullOrWhiteSpace(protectedAsset.text))
            {
                return;
            }

            HashSet<int> protectedPhrases = JsonSerializer.Deserialize<HashSet<int>>(protectedAsset.text);
            if (protectedPhrases == null)
            {
                return;
            }

            foreach (int id in protectedPhrases)
            {
                if (englishEntries.TryGetValue(id, out string source))
                {
                    _entries[id] = string.Intern(source);
                }
            }
        }

        private void ApplyKoreanPlaceholderCorrections(Dictionary<int, string> englishEntries)
        {
            foreach (KeyValuePair<int, string> entry in englishEntries)
            {
                if (!_entries.TryGetValue(entry.Key, out string translated))
                {
                    continue;
                }

                string corrected = CorrectPlaceholderArguments(entry.Value, translated);
                if (!string.Equals(corrected, translated, StringComparison.Ordinal))
                {
                    _entries[entry.Key] = string.Intern(corrected);
                }
            }
        }

        private static string CorrectPlaceholderArguments(string source, string translated)
        {
            MatchCollection sourceMatches = ClilocPlaceholderRegex.Matches(source);
            MatchCollection translatedMatches = ClilocPlaceholderRegex.Matches(translated);
            if (sourceMatches.Count == 0 || sourceMatches.Count != translatedMatches.Count)
            {
                return translated;
            }

            Dictionary<string, string> sourceByName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match match in sourceMatches)
            {
                string key = GetPlaceholderName(match.Value);
                if (sourceByName.ContainsKey(key))
                {
                    // Repeated argument names are ambiguous when Korean word order changes.
                    return translated;
                }
                sourceByName.Add(key, match.Value);
            }

            var translatedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Match match in translatedMatches)
            {
                if (!translatedNames.Add(GetPlaceholderName(match.Value))
                    || !sourceByName.ContainsKey(GetPlaceholderName(match.Value)))
                {
                    return translated;
                }
            }

            var builder = new StringBuilder(translated.Length + 16);
            int offset = 0;
            foreach (Match match in translatedMatches)
            {
                builder.Append(translated, offset, match.Index - offset);
                builder.Append(sourceByName[GetPlaceholderName(match.Value)]);
                offset = match.Index + match.Length;
            }
            builder.Append(translated, offset, translated.Length - offset);
            return builder.ToString();
        }

        private static string GetPlaceholderName(string placeholder)
        {
            string content = placeholder.Substring(1, placeholder.Length - 2).Trim();
            int separator = content.IndexOf('_');
            return separator >= 0 ? content.Substring(separator + 1).Trim() : content;
        }

        private void ApplyDuplicateKoreanStrings(Dictionary<int, string> englishEntries)
        {
            // Many missing Cliloc IDs repeat the exact same English message as an ID
            // already translated in Cliloc.kor. Reuse that translation in memory so
            // the client does not need to ship a second copy of tens of thousands of
            // Korean strings in an ID overlay.
            Dictionary<string, string> translatedByEnglish = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (KeyValuePair<int, string> entry in englishEntries)
            {
                if (!string.IsNullOrEmpty(entry.Value)
                    && _entries.TryGetValue(entry.Key, out string translated)
                    && ContainsHangul(translated)
                    && !translatedByEnglish.ContainsKey(entry.Value))
                {
                    translatedByEnglish.Add(entry.Value, translated);
                }
            }

            foreach (KeyValuePair<int, string> entry in englishEntries)
            {
                if (string.IsNullOrEmpty(entry.Value))
                {
                    continue;
                }

                if (_entries.TryGetValue(entry.Key, out string current) && ContainsHangul(current))
                {
                    continue;
                }

                if (translatedByEnglish.TryGetValue(entry.Value, out string translated))
                {
                    _entries[entry.Key] = string.Intern(translated);
                }
            }
        }

        private static bool ContainsHangul(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            foreach (char character in text)
            {
                if (character >= '\uAC00' && character <= '\uD7A3')
                {
                    return true;
                }
            }

            return false;
        }

        private void ApplyKoreanGlossary()
        {
            UnityEngine.TextAsset asset = UnityEngine.Resources.Load<UnityEngine.TextAsset>(
                "Localization/ko-KR/glossary"
            );

            if (asset == null || string.IsNullOrWhiteSpace(asset.text))
            {
                return;
            }

            Dictionary<string, string> glossary = JsonSerializer.Deserialize<Dictionary<string, string>>(asset.text);
            if (glossary == null)
            {
                return;
            }

            List<int> ids = new List<int>(_entries.Keys);
            foreach (int id in ids)
            {
                if (glossary.TryGetValue(_entries[id], out string translation) && !string.IsNullOrWhiteSpace(translation))
                {
                    _entries[id] = string.Intern(translation);
                }
            }
        }

        private void ApplyKoreanOverrides()
        {
            // User-owned Cliloc.kor remains the preferred base. This bundled, licensed
            // project overlay fills selected IDs and also works when that file is absent.
            UnityEngine.TextAsset asset = UnityEngine.Resources.Load<UnityEngine.TextAsset>(
                "Localization/ko-KR/cliloc-overrides"
            );

            if (asset == null || string.IsNullOrWhiteSpace(asset.text))
            {
                return;
            }

            Dictionary<int, string> overrides = JsonSerializer.Deserialize<Dictionary<int, string>>(asset.text);

            if (overrides == null)
            {
                return;
            }

            foreach (KeyValuePair<int, string> entry in overrides)
            {
                if (!string.IsNullOrWhiteSpace(entry.Value))
                {
                    _entries[entry.Key] = string.Intern(entry.Value);
                }
            }
        }

        void ReadCliloc(string path)
        {
            using var fileStream = new FileStream(path, FileMode.Open, FileAccess.Read);

            int bytesRead;
            var totalRead = 0;
            var buf = new byte[fileStream.Length];
            while ((bytesRead = fileStream.Read(buf, totalRead, Math.Min(4096, buf.Length - totalRead))) > 0)
                totalRead += bytesRead;

            var output = buf[3] == 0x8E /*|| FileManager.Version >= ClientVersion.CV_7010400*/ ? BwtDecompress.Decompress(buf) : buf;

            var reader = new StackDataReader(output);
            reader.ReadInt32LE();
            reader.ReadInt16LE();

            while (reader.Remaining > 0)
            {
                var number = reader.ReadInt32LE();
                var flag = reader.ReadUInt8();
                var length = reader.ReadInt16LE();
                var text = string.Intern(reader.ReadUTF8(length));

                _entries[number] = text;
            }
        }

        public override void ClearResources()
        {
            _entries.Clear();
        }

        public string GetString(int number)
        {
            _entries.TryGetValue(number, out string text);

            return text;
        }

        public string GetString(int number, string replace)
        {
            string s = GetString(number);

            if (string.IsNullOrEmpty(s))
            {
                s = replace;
            }

            return s;
        }

        public string GetString(int number, bool camelcase, string replace = "")
        {
            string s = GetString(number);

            if (string.IsNullOrEmpty(s) && !string.IsNullOrEmpty(replace))
            {
                s = replace;
            }

            if (camelcase && !string.IsNullOrEmpty(s))
            {
                s = StringHelper.CapitalizeAllWords(s);
            }

            return s;
        }

        public unsafe string Translate(int clilocNum, string arg = "", bool capitalize = false)
        {
            string baseCliloc = GetString(clilocNum);

            if (baseCliloc == null)
            {
                return null;
            }

            if (arg == null)
            {
                arg = "";
            }

            var roChars = arg.AsSpan();


            // get count of valid args
            int i = 0;
            int totalArgs = 0;
            int trueStart = -1;

            for (; i < roChars.Length; ++i)
            {
                if (roChars[i] != '\t')
                {
                    if (trueStart == -1)
                    {
                        trueStart = i;
                    }
                }
                else if (trueStart >= 0)
                {
                    ++totalArgs;
                }
            }

            if (trueStart == -1)
            {
                trueStart = 0;
            }

            // store index locations
            Span<(int, int)> locations = stackalloc (int, int)[++totalArgs];
            i = trueStart;
            for (int j = 0; i < roChars.Length; ++i)
            {
                if (roChars[i] == '\t')
                {
                    locations[j].Item1 = trueStart;
                    locations[j].Item2 = i;

                    trueStart = i + 1;

                    ++j;
                }
            }

            bool has_arguments = totalArgs - 1 > 0;

            locations[totalArgs - 1].Item1 = trueStart;
            locations[totalArgs - 1].Item2 = i;

            ValueStringBuilder sb = new ValueStringBuilder(baseCliloc.AsSpan());
            {
                int index, pos = 0;

                while (pos < sb.Length)
                {
                    int poss = pos;
                    pos = sb.RawChars.Slice(pos, sb.Length - pos).IndexOf('~');

                    if (pos == -1)
                    {
                        break;
                    }

                    pos += poss;

                    int pos2 = sb.RawChars.Slice(pos + 1, sb.Length - (pos + 1)).IndexOf('~');

                    if (pos2 == -1) //non valid arg
                    {
                        break;
                    }

                    pos2 += pos + 1;

                    index = sb.RawChars.Slice(pos + 1, pos2 - (pos + 1)).IndexOf('_');

                    if (index == -1)
                    {
                        //there is no underscore inside the bounds, so we use all the part to get the number of argument
                        index = pos2;
                    }
                    else
                    {
                        index += pos + 1;
                    }

                    int start = pos + 1;
                    int max = index - start;
                    int count = 0;

                    for (; count < max; count++)
                    {
                        if (!char.IsNumber(sb.RawChars[start + count]))
                        {
                            break;
                        }
                    }

                    if (!int.TryParse(sb.RawChars.Slice(start, count).ToString(), out index))
                    {
                        return $"MegaCliloc: error for {clilocNum}";
                    }

                    --index;

                    var a = index < 0 || index >= totalArgs ? string.Empty.AsSpan() : arg.AsSpan().Slice(locations[index].Item1, locations[index].Item2 - locations[index].Item1);

                    if (a.Length > 1)
                    {
                        if (a[0] == '#')
                        {
                            if (int.TryParse(a.Slice(1).ToString(), out int id1))
                            {
                                var ss = GetString(id1);

                                if (string.IsNullOrEmpty(ss))
                                {
                                    a = string.Empty.AsSpan();
                                }
                                else
                                {
                                    a = ss.AsSpan();
                                }
                            }
                        }
                        else if (has_arguments && int.TryParse(a.ToString(), out int clil))
                        {
                            if (_entries.TryGetValue(clil, out string value) && !string.IsNullOrEmpty(value))
                            {
                                a = value.AsSpan();
                            }
                        }
                    }

                    sb.Remove(pos, pos2 - pos + 1);
                    sb.Insert(pos, a);

                    if (index >= 0 && index < totalArgs)
                    {
                        pos += a.Length /*locations[index].Y - locations[index].X*/;
                    }
                }

                baseCliloc = sb.ToString();

                sb.Dispose();

                if (capitalize)
                {
                    baseCliloc = StringHelper.CapitalizeAllWords(baseCliloc);
                }

                return baseCliloc;
            }
        }
    }
}
