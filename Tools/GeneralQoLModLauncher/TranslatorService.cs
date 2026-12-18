using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace GeneralQoLModLauncher
{
    internal sealed class TranslatorConfig
    {
        public string ProviderMode = "hybrid"; // "hybrid", "free", "llm"
        public string FreeEngineOrder = "auto"; // "auto", "google", "edge", "mymemory"
        public string LlmBaseUrl = "https://api.deepseek.com/v1";
        public string LlmApiKey = "";
        public string LlmModel = "deepseek-chat";
        public string TargetLang = "zh-CN";
        public bool PreserveHotkeys = true;
    }

    internal static class TranslatorService
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        private static readonly Regex PrintfRegex = new Regex(@"%(?:\d+\$)?[+\-#0 ]*(?:\d+)?(?:\.\d+)?(?:hl|ll|[hlLqjzt])?[diuoxXfFeEgGaAcspn%]", RegexOptions.Compiled);
        private static readonly Regex HotkeyRegex = new Regex(@"(?<![A-Za-z0-9\\])&([A-Za-z])", RegexOptions.Compiled);
        private static readonly Regex FormatTagRegex = new Regex(@"\\n|\\t|<[^>]+>|\{[0-9]+\}", RegexOptions.Compiled);

        private static readonly Dictionary<string, string> BuiltInGlossary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "Skirmish", "遭遇战" },
            { "Multiplayer", "多人游戏" },
            { "Campaign", "战役" },
            { "General's Powers", "将军技能" },
            { "Generals Powers", "将军技能" },
            { "Command Center", "指挥中心" },
            { "Supply Center", "补给中心" },
            { "Supply Drop Zone", "空投补给区" },
            { "Power Plant", "发电厂" },
            { "Cold Fusion Reactor", "冷聚变反应堆" },
            { "Nuclear Reactor", "核反应堆" },
            { "Black Market", "黑市" },
            { "War Factory", "战车工厂" },
            { "Arms Dealer", "军火商" },
            { "Barracks", "兵营" },
            { "Airfield", "机场" },
            { "Strategy Center", "战略中心" },
            { "Propaganda Center", "宣传中心" },
            { "Palace", "宫殿" },
            { "Particle Cannon", "粒子炮" },
            { "Nuclear Missile", "核导弹" },
            { "SCUD Storm", "飞毛腿风暴" },
            { "Construction Dozer", "工程推土机" },
            { "Worker", "工人" },
            { "Ranger", "游骑兵" },
            { "Missile Defender", "导弹防御兵" },
            { "Pathfinder", "探路者" },
            { "Colonel Burton", "伯顿上校" },
            { "Black Lotus", "黑莲花" },
            { "Jarmen Kell", "贾曼·卡尔" },
            { "Crusader Tank", "十字军坦克" },
            { "Paladin Tank", "圣骑士坦克" },
            { "Overlord Tank", "炎黄坦克" },
            { "Battlemaster Tank", "战神坦克" },
            { "Scorpion Tank", "蝎式坦克" },
            { "Marauder Tank", "掠夺者坦克" },
            { "Humvee", "悍马战车" },
            { "Comanche", "科曼奇直升机" },
            { "Aurora", "曙光轰炸机" },
            { "Raptor", "猛禽战斗机" },
            { "Patriot", "爱国者防空导弹" },
            { "Gattling Cannon", "加特林机炮" },
            { "Stinger Site", "毒刺导弹阵地" },
            { "Tech", "中立科技" },
            { "Observer", "观战者" },
            { "Random", "随机" }
        };

        private static string _cachedEdgeToken = "";
        private static DateTime _edgeTokenExpiry = DateTime.MinValue;
        private static string _stickyFreeEngine = "";

        static TranslatorService()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
            }
            catch { }
        }

        public static Dictionary<string, string> LoadCache(string cachePath)
        {
            var dict = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                if (!File.Exists(cachePath)) return dict;
                string raw = File.ReadAllText(cachePath, Encoding.UTF8);
                var parsed = Json.Deserialize<Dictionary<string, string>>(raw);
                if (parsed != null)
                {
                    foreach (var kv in parsed)
                    {
                        if (!string.IsNullOrEmpty(kv.Key) && !string.IsNullOrEmpty(kv.Value))
                            dict[kv.Key] = kv.Value;
                    }
                }
            }
            catch { }
            return dict;
        }

        private static void WriteProgressFile(string path, string content)
        {
            if (string.IsNullOrEmpty(path)) return;
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, content, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }

        public static void SaveCache(string cachePath, Dictionary<string, string> cache)
        {
            WriteProgressFile(cachePath, Json.Serialize(cache));
        }

        public static HashSet<string> LoadStringSet(string path)
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return set;
                string raw = File.ReadAllText(path, Encoding.UTF8);
                var parsed = Json.Deserialize<List<string>>(raw);
                if (parsed != null)
                {
                    for (int i = 0; i < parsed.Count; i++)
                    {
                        if (!string.IsNullOrEmpty(parsed[i]))
                            set.Add(parsed[i]);
                    }
                }
            }
            catch { }
            return set;
        }

        public static void SaveStringSet(string path, HashSet<string> set)
        {
            if (set != null) WriteProgressFile(path, Json.Serialize(set.ToList()));
        }

        public static bool NeedsTranslation(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            string t = text.Trim();
            if (t.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                t.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                return false;

            bool hasLatin = false;
            bool hasCjk = false;
            for (int i = 0; i < t.Length; i++)
            {
                char c = t[i];
                if ((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z')) hasLatin = true;
                if (c >= 0x4E00 && c <= 0x9FFF) hasCjk = true;
            }
            if (!hasLatin) return false;
            if (hasCjk)
            {
                int cjkCount = t.Count(ch => ch >= 0x4E00 && ch <= 0x9FFF);
                int latinCount = t.Count(ch => (ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z'));
                // A long English sentence mixed with a few Chinese characters
                // still needs translation. Keep short names and acronyms intact.
                if (cjkCount >= 2 && !(latinCount >= 20 && latinCount > cjkCount * 2 &&
                    Regex.Matches(t, @"[A-Za-z]{2,}").Count >= 3)) return false;
            }
            return true;
        }

        public static string TranslateBatch(
            IList<string> inputs,
            TranslatorConfig cfg,
            CancellationToken token,
            out string usedEngine,
            out string errorMessage)
        {
            usedEngine = "";
            errorMessage = "";
            throw new NotSupportedException("Use TranslateBatchList instead.");
        }

        public static List<string> TranslateBatchList(
            IList<string> inputs,
            TranslatorConfig cfg,
            CancellationToken token,
            out string usedEngine,
            out string warningMessage)
        {
            usedEngine = "";
            warningMessage = "";
            if (inputs == null || inputs.Count == 0)
                return new List<string>();

            var maskedPerOrig = new MaskedText[inputs.Count];
            var outputs = new string[inputs.Count];
            var toTranslateIndices = new List<int>();

            for (int i = 0; i < inputs.Count; i++)
            {
                string src = inputs[i] ?? "";
                string exactGlossary;
                if (BuiltInGlossary.TryGetValue(src.Trim(), out exactGlossary))
                {
                    outputs[i] = exactGlossary;
                    continue;
                }

                var masked = MaskText(src, cfg.PreserveHotkeys);
                maskedPerOrig[i] = masked;
                if (string.IsNullOrWhiteSpace(masked.CleanForApi))
                {
                    outputs[i] = src;
                }
                else
                {
                    toTranslateIndices.Add(i);
                }
            }

            if (toTranslateIndices.Count == 0)
            {
                usedEngine = "内置术语表";
                return outputs.ToList();
            }

            // Build mapping for items that need API call
            var apiTexts = new List<string>(toTranslateIndices.Count);
            var maskedByOrigIdx = new Dictionary<int, MaskedText>(toTranslateIndices.Count);
            for (int k = 0; k < toTranslateIndices.Count; k++)
            {
                int origIdx = toTranslateIndices[k];
                var m = maskedPerOrig[origIdx];
                maskedByOrigIdx[origIdx] = m;
                apiTexts.Add(m.CleanForApi);
            }

            List<string> apiResults = null;
            bool useLlm = !string.IsNullOrWhiteSpace(cfg.LlmApiKey) &&
                          (cfg.ProviderMode == "llm" || cfg.ProviderMode == "hybrid");

            if (useLlm)
            {
                try
                {
                    token.ThrowIfCancellationRequested();
                    apiResults = CallLlmBatch(apiTexts, cfg);
                    usedEngine = "LLM (" + cfg.LlmModel + ")";
                }
                catch (Exception ex)
                {
                    if (cfg.ProviderMode == "llm")
                        throw new Exception("大模型 API 翻译失败: " + ex.Message, ex);
                    warningMessage = "大模型 API 失败，已自动降级到免费接口 (" + ex.Message + ")";
                }
            }

            if (apiResults == null)
            {
                token.ThrowIfCancellationRequested();
                apiResults = CallFreeEnginesBatch(apiTexts, cfg, token, out usedEngine);
            }

            for (int k = 0; k < toTranslateIndices.Count; k++)
            {
                int origIdx = toTranslateIndices[k];
                string rawTranslated = k < apiResults.Count ? apiResults[k] : inputs[origIdx];
                outputs[origIdx] = UnmaskText(rawTranslated, maskedByOrigIdx[origIdx], cfg.PreserveHotkeys);
            }

            return outputs.ToList();
        }

        private sealed class MaskedText
        {
            public string CleanForApi;
            public List<string> Tokens = new List<string>();
            public List<string> Hotkeys = new List<string>();
        }

        private static MaskedText MaskText(string input, bool preserveHotkeys)
        {
            var m = new MaskedText();
            string work = input ?? "";

            if (preserveHotkeys)
            {
                work = HotkeyRegex.Replace(work, delegate(Match match)
                {
                    m.Hotkeys.Add(match.Groups[1].Value);
                    return match.Groups[1].Value;
                });
            }

            work = PrintfRegex.Replace(work, delegate(Match match)
            {
                int idx = m.Tokens.Count;
                m.Tokens.Add(match.Value);
                return " [[T" + idx + "]] ";
            });

            work = FormatTagRegex.Replace(work, delegate(Match match)
            {
                int idx = m.Tokens.Count;
                m.Tokens.Add(match.Value);
                return " [[T" + idx + "]] ";
            });

            m.CleanForApi = work.Trim();
            return m;
        }

        private static string UnmaskText(string translated, MaskedText m, bool preserveHotkeys)
        {
            if (string.IsNullOrWhiteSpace(translated)) return m.CleanForApi;
            string s = translated;

            for (int i = 0; i < m.Tokens.Count; i++)
            {
                string pat = @"\s*\[\[\s*[Tt]\s*" + i + @"\s*\]\]\s*";
                string tok = m.Tokens[i];
                s = Regex.Replace(s, pat, delegate(Match unused) { return tok; });
            }

            s = s.Trim();
            if (preserveHotkeys && m.Hotkeys.Count > 0)
            {
                string hk = m.Hotkeys[0].ToUpperInvariant();
                if (!HotkeyRegex.IsMatch(s))
                {
                    s = s + "(&" + hk + ")";
                }
            }
            return s;
        }

        private static List<string> CallLlmBatch(IList<string> texts, TranslatorConfig cfg)
        {
            string baseUrl = (cfg.LlmBaseUrl ?? "https://api.deepseek.com/v1").TrimEnd('/');
            string endpoint = baseUrl.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
                ? baseUrl
                : baseUrl + "/chat/completions";

            var numberedInput = new List<object>(texts.Count);
            for (int i = 0; i < texts.Count; i++)
                numberedInput.Add(new { id = i, text = texts[i] });

            string sysPrompt =
                "You are an expert C&C Generals: Zero Hour (命令与征服：绝命时刻) military RTS localization translator.\n" +
                "Translate every item's 'text' into natural, concise Simplified Chinese (简体中文).\n" +
                "Rules:\n" +
                "1. Keep ALL placeholder markers like [[T0]], [[T1]] completely unchanged.\n" +
                "2. Preserve game faction/unit accuracy (USA=美国, NATO=北约, China=中国, GLA=全球解放军, GIN=全球起义军, Dozer=推土机, Skirmish=遭遇战).\n" +
                "3. Return ONLY a valid JSON array of objects, each with the original numeric id and translated text, with exactly (" + texts.Count + ") items. Preserve each id. No markdown fences, no commentary.";

            string userPrompt = "Translate this JSON list of " + texts.Count + " game strings to Simplified Chinese:\n" +
                                Json.Serialize(numberedInput);

            var payloadObj = new Dictionary<string, object>
            {
                { "model", string.IsNullOrWhiteSpace(cfg.LlmModel) ? "deepseek-chat" : cfg.LlmModel.Trim() },
                { "temperature", 0.2 },
                { "messages", new object[]
                    {
                        new { role = "system", content = sysPrompt },
                        new { role = "user", content = userPrompt }
                    }
                }
            };

            string respJson = HttpPostJson(endpoint, Json.Serialize(payloadObj), cfg.LlmApiKey.Trim());
            var root = Json.Deserialize<Dictionary<string, object>>(respJson);
            var choices = root["choices"] as System.Collections.ArrayList;
            if (choices == null || choices.Count == 0)
                throw new Exception("API 返回空的 choices。");

            var choice0 = choices[0] as Dictionary<string, object>;
            var msg = choice0["message"] as Dictionary<string, object>;
            string content = (msg["content"] ?? "").ToString().Trim();

            if (content.StartsWith("```"))
            {
                int firstNl = content.IndexOf('\n');
                if (firstNl > 0) content = content.Substring(firstNl + 1);
                if (content.EndsWith("```")) content = content.Substring(0, content.Length - 3);
                content = content.Trim();
            }

            return ParseLlmContent(content, texts.Count);
        }

        internal static List<string> ParseLlmContent(string content, int expectedCount)
        {
            System.Collections.ArrayList arr = null;
            try
            {
                object parsed = Json.DeserializeObject(content);
                var sequence = parsed as System.Collections.IList;
                if (sequence != null) arr = new System.Collections.ArrayList(sequence);
                var wrap = parsed as Dictionary<string, object>;
                if (arr == null && wrap != null)
                {
                    foreach (var kv in wrap)
                    {
                        var list = kv.Value as System.Collections.IList;
                        if (list != null)
                        {
                            arr = new System.Collections.ArrayList(list);
                            break;
                        }
                    }
                }
            }
            catch { }
            if (arr == null)
            {
                int openBracket = content.IndexOf('[');
                int closeBracket = content.LastIndexOf(']');
                if (openBracket >= 0 && closeBracket > openBracket)
                    arr = Json.Deserialize<System.Collections.ArrayList>(content.Substring(openBracket, closeBracket - openBracket + 1));
            }
            return ParseLlmResults(arr, expectedCount);
        }

        internal static List<string> ParseLlmResults(System.Collections.ArrayList items, int expectedCount)
        {
            if (items == null || items.Count != expectedCount)
                throw new Exception("大模型返回条目数量不一致。");

            var results = new string[expectedCount];
            foreach (object item in items)
            {
                var entry = item as Dictionary<string, object>;
                object idValue;
                object textValue;
                if (entry == null || !entry.TryGetValue("id", out idValue) ||
                    !entry.TryGetValue("text", out textValue) || !(textValue is string))
                    throw new Exception("大模型返回的条目缺少 id 或 text。");

                int id;
                if (!int.TryParse(Convert.ToString(idValue, System.Globalization.CultureInfo.InvariantCulture),
                    System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out id) ||
                    id < 0 || id >= expectedCount || results[id] != null || string.IsNullOrWhiteSpace((string)textValue))
                    throw new Exception("大模型返回的条目 id 重复、越界或译文为空。");
                results[id] = (string)textValue;
            }
            return results.ToList();
        }

        private static List<string> CallFreeEnginesBatch(
            IList<string> texts,
            TranslatorConfig cfg,
            CancellationToken token,
            out string usedEngine)
        {
            var errors = new List<string>();
            string order = (cfg.FreeEngineOrder ?? "auto").ToLowerInvariant();
            var candidates = new List<string>();
            if (order == "google") candidates.AddRange(new[] { "google", "edge", "mymemory" });
            else if (order == "edge") candidates.AddRange(new[] { "edge", "google", "mymemory" });
            else if (order == "mymemory") candidates.AddRange(new[] { "mymemory", "edge", "google" });
            else
            {
                if (!string.IsNullOrEmpty(_stickyFreeEngine))
                    candidates.Add(_stickyFreeEngine);
                foreach (var d in new[] { "edge", "google", "mymemory" })
                {
                    if (!candidates.Contains(d)) candidates.Add(d);
                }
            }

            foreach (var eng in candidates)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    if (eng == "edge")
                    {
                        var res = TranslateBatchViaEdge(texts);
                        _stickyFreeEngine = "edge";
                        usedEngine = "Microsoft Edge 免费翻译";
                        return res;
                    }
                    if (eng == "google")
                    {
                        var res = TranslateBatchViaGoogle(texts);
                        _stickyFreeEngine = "google";
                        usedEngine = "Google 免费翻译";
                        return res;
                    }
                    if (eng == "mymemory")
                    {
                        var res = TranslateViaMyMemory(texts, token);
                        _stickyFreeEngine = "mymemory";
                        usedEngine = "MyMemory 免费翻译";
                        return res;
                    }
                }
                catch (Exception ex)
                {
                    errors.Add(eng + ": " + ex.Message);
                }
            }

            throw new Exception("所有联网翻译接口均失败：\n" + string.Join("\n", errors));
        }

        private static string GetEdgeAuthToken()
        {
            if (!string.IsNullOrEmpty(_cachedEdgeToken) && DateTime.UtcNow < _edgeTokenExpiry)
                return _cachedEdgeToken;

            string tok = HttpGetString("https://edge.microsoft.com/translate/auth", null);
            if (string.IsNullOrWhiteSpace(tok) || tok.Length < 20)
                throw new Exception("无法获取 Edge 翻译令牌。");
            _cachedEdgeToken = tok.Trim();
            _edgeTokenExpiry = DateTime.UtcNow.AddMinutes(8);
            return _cachedEdgeToken;
        }

        private static List<string> TranslateBatchViaEdge(IList<string> texts)
        {
            string jwt = GetEdgeAuthToken();
            var bodyItems = new List<object>(texts.Count);
            for (int i = 0; i < texts.Count; i++)
                bodyItems.Add(new { Text = texts[i] });

            string url = "https://api-edge.cognitive.microsofttranslator.com/translate?from=en&to=zh-Hans&api-version=3.0";
            string resp = HttpPostJson(url, Json.Serialize(bodyItems), jwt);
            var arr = Json.Deserialize<System.Collections.ArrayList>(resp);
            if (arr == null || arr.Count != texts.Count)
                throw new Exception("Edge 返回条数不匹配。");

            var results = new List<string>(texts.Count);
            for (int i = 0; i < arr.Count; i++)
            {
                var item = arr[i] as Dictionary<string, object>;
                var transList = item != null ? item["translations"] as System.Collections.ArrayList : null;
                var first = (transList != null && transList.Count > 0) ? transList[0] as Dictionary<string, object> : null;
                results.Add(first != null && first.ContainsKey("text") ? (first["text"] ?? "").ToString() : texts[i]);
            }
            return results;
        }

        private static List<string> TranslateBatchViaGoogle(IList<string> texts)
        {
            const string sep = "\n@@@7791@@@\n";
            if (texts.Count == 1)
            {
                return new List<string> { TranslateSingleGoogle(texts[0]) };
            }

            string joined = string.Join(sep, texts);
            if (joined.Length <= 2600)
            {
                string translated = TranslateSingleGoogle(joined);
                string[] parts = Regex.Split(translated, @"\s*@@@\s*7791\s*@@@\s*");
                if (parts.Length == texts.Count)
                {
                    return parts.Select(p => p.Trim()).ToList();
                }
            }

            // Fallback per-item if delimiter got altered or too long
            var singleResults = new List<string>(texts.Count);
            for (int i = 0; i < texts.Count; i++)
                singleResults.Add(TranslateSingleGoogle(texts[i]));
            return singleResults;
        }

        private static string TranslateSingleGoogle(string text)
        {
            string url = "https://translate.googleapis.com/translate_a/single?client=gtx&sl=en&tl=zh-CN&dt=t&q=" +
                         Uri.EscapeDataString(text);
            string resp = HttpGetString(url, null);
            var root = Json.Deserialize<System.Collections.ArrayList>(resp);
            var segs = root != null && root.Count > 0 ? root[0] as System.Collections.ArrayList : null;
            if (segs == null) return text;
            var sb = new StringBuilder();
            for (int i = 0; i < segs.Count; i++)
            {
                var pair = segs[i] as System.Collections.ArrayList;
                if (pair != null && pair.Count > 0 && pair[0] != null)
                    sb.Append(pair[0].ToString());
            }
            return sb.ToString();
        }

        private static List<string> TranslateViaMyMemory(IList<string> texts, CancellationToken token)
        {
            var results = new List<string>(texts.Count);
            for (int i = 0; i < texts.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                string url = "https://api.mymemory.translated.net/get?q=" +
                             Uri.EscapeDataString(texts[i]) + "&langpair=en|zh-CN";
                string resp = HttpGetString(url, null);
                var root = Json.Deserialize<Dictionary<string, object>>(resp);
                var respData = root != null && root.ContainsKey("responseData")
                    ? root["responseData"] as Dictionary<string, object>
                    : null;
                string tr = respData != null && respData.ContainsKey("translatedText")
                    ? (respData["translatedText"] ?? "").ToString()
                    : texts[i];
                results.Add(tr);
            }
            return results;
        }

        private static string HttpGetString(string url, string bearerToken)
        {
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.Timeout = 15000;
            req.ReadWriteTimeout = 15000;
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36";
            if (!string.IsNullOrEmpty(bearerToken))
                req.Headers["Authorization"] = "Bearer " + bearerToken;

            using (var resp = (HttpWebResponse)req.GetResponse())
            using (var stream = resp.GetResponseStream())
            using (var reader = new StreamReader(stream, Encoding.UTF8))
            {
                return reader.ReadToEnd();
            }
        }

        private static string HttpPostJson(string url, string jsonBody, string bearerToken)
        {
            byte[] data = Encoding.UTF8.GetBytes(jsonBody);
            var req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "application/json; charset=utf-8";
            req.ContentLength = data.Length;
            req.Timeout = 45000;
            req.ReadWriteTimeout = 45000;
            req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36";
            if (!string.IsNullOrEmpty(bearerToken))
                req.Headers["Authorization"] = "Bearer " + bearerToken;

            using (var reqStream = req.GetRequestStream())
                reqStream.Write(data, 0, data.Length);

            try
            {
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var stream = resp.GetResponseStream())
                using (var reader = new StreamReader(stream, Encoding.UTF8))
                {
                    return reader.ReadToEnd();
                }
            }
            catch (WebException wex)
            {
                string detail = wex.Message;
                if (wex.Response != null)
                {
                    try
                    {
                        using (var errStream = wex.Response.GetResponseStream())
                        using (var er = new StreamReader(errStream, Encoding.UTF8))
                            detail = er.ReadToEnd();
                    }
                    catch { }
                }
                throw new Exception(detail, wex);
            }
        }
    }
}
