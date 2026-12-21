using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace GeneralQoLModLauncher
{
    internal sealed class SubmodMergeRule
    {
        public string Name { get; set; }
        public string BaseFolder { get; set; }
        public string SubmodFolder { get; set; }
        public string CachePrefix { get; set; }
        public string Mode { get; set; } // "replace", "promoteGib", "atpTextMerge"
        public string[] RemoveBaseFiles { get; set; }
        public string PromotePrefix { get; set; }
        public string BaseChineseArchive { get; set; }
        public string BaseEnglishArchive { get; set; }
        public string SubmodDataPrefix { get; set; }
        public string OutputArchiveName { get; set; }
    }

    internal static class RotrHanpatchMerge
    {
        private const string CacheDirectory = ".GeneralQoLCache";
        public const string RulesFileName = "submod_rules.json";

        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        public static bool IsCacheDirectory(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            return string.Equals(Path.GetFileName(path.TrimEnd('\\', '/')), CacheDirectory, StringComparison.OrdinalIgnoreCase);
        }

        public static long GetCacheSizeBytes(string modsDirectory)
        {
            if (string.IsNullOrEmpty(modsDirectory)) return 0;
            string cacheRoot = Path.Combine(modsDirectory, CacheDirectory);
            if (!Directory.Exists(cacheRoot)) return 0;
            long total = 0;
            foreach (string file in Directory.GetFiles(cacheRoot, "*", SearchOption.AllDirectories))
            {
                try { total += new FileInfo(file).Length; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            return total;
        }

        public static bool ClearCache(string modsDirectory)
        {
            if (string.IsNullOrEmpty(modsDirectory)) return false;
            string cacheRoot = Path.Combine(modsDirectory, CacheDirectory);
            if (!Directory.Exists(cacheRoot)) return false;
            Directory.Delete(cacheRoot, true);
            return true;
        }

        private static List<SubmodMergeRule> GetDefaultRules()
        {
            return new List<SubmodMergeRule>
            {
                new SubmodMergeRule
                {
                    Name = "ROTR + Hanpatch",
                    BaseFolder = "ROTR",
                    SubmodFolder = "hanpatch",
                    CachePrefix = "ROTR-Hanpatch-",
                    Mode = "replace",
                    RemoveBaseFiles = new[] { "!!Rotr_Intrnl_INI.gib", "!!Rotr_Intrnl_Eng.gib" }
                },
                new SubmodMergeRule
                {
                    Name = "ROTR + EPA",
                    BaseFolder = "ROTR",
                    SubmodFolder = "Pacific Alliance",
                    CachePrefix = "ROTR-EPA-v1-",
                    Mode = "promoteGib",
                    PromotePrefix = "EPA-"
                },
                new SubmodMergeRule
                {
                    Name = "ROTR + ATP 中文",
                    BaseFolder = "ROTR",
                    SubmodFolder = "rotr atp",
                    CachePrefix = "ROTR-ATP-v1-",
                    Mode = "atpTextMerge",
                    PromotePrefix = "ATP-",
                    BaseChineseArchive = "!!Rotr_0_Chinese.gib",
                    BaseEnglishArchive = "!Rotr_English.gib",
                    SubmodDataPrefix = "!!!!!!!!!!!!ATP_PR_Data_",
                    OutputArchiveName = "ROTR-ATP-Chinese.gib"
                }
            };
        }

        internal static List<SubmodMergeRule> LoadRules(string modsDirectory)
        {
            var rules = new List<SubmodMergeRule>();
            if (!string.IsNullOrEmpty(modsDirectory))
            {
                string rulesPath = Path.Combine(modsDirectory, RulesFileName);
                if (File.Exists(rulesPath))
                {
                    try
                    {
                        var custom = Json.Deserialize<List<SubmodMergeRule>>(File.ReadAllText(rulesPath, Encoding.UTF8));
                        if (custom != null)
                        {
                            foreach (var r in custom)
                            {
                                if (r != null && !string.IsNullOrWhiteSpace(r.BaseFolder) &&
                                    !string.IsNullOrWhiteSpace(r.SubmodFolder) && !string.IsNullOrWhiteSpace(r.Mode))
                                    rules.Add(r);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        throw new IOException("读取 " + RulesFileName + " 失败：" + ex.Message, ex);
                    }
                }
            }
            rules.AddRange(GetDefaultRules());
            return rules;
        }

        public static List<ModEntry> Prepare(string modsDirectory, List<ModEntry> mods)
        {
            if (mods == null || mods.Count < 2) return mods;

            SubmodMergeRule activeRule;
            ModEntry activeBase;
            ModEntry activeSub;
            string displayName;
            if (!MatchSingleRule(modsDirectory, mods, out activeRule, out activeBase, out activeSub, out displayName))
                return mods;

            string destination = BuildCachedMerge(modsDirectory, activeBase.Path, activeSub.Path, activeRule, displayName);
            var result = mods.Where(m => m != activeBase && m != activeSub).ToList();
            result.Insert(0, new ModEntry { Name = displayName, Path = destination, Source = "合并缓存" });
            return result;
        }

        public static string GetMatchedDisplayName(string modsDirectory, List<ModEntry> mods)
        {
            SubmodMergeRule activeRule;
            ModEntry activeBase;
            ModEntry activeSub;
            string displayName;
            return MatchSingleRule(modsDirectory, mods, out activeRule, out activeBase, out activeSub, out displayName)
                ? displayName : null;
        }

        public static string ExportMergedFolder(string modsDirectory, List<ModEntry> mods, string targetFolderName, bool fullCopy)
        {
            if (string.IsNullOrEmpty(modsDirectory))
                throw new IOException("Mods 目录无效。");
            SubmodMergeRule activeRule;
            ModEntry activeBase;
            ModEntry activeSub;
            string displayName;
            if (!MatchSingleRule(modsDirectory, mods, out activeRule, out activeBase, out activeSub, out displayName))
                throw new IOException("当前勾选的 MOD 未匹配到任何合并规则（请同时勾选原 MOD 与对应的子 MOD）。");

            string folderName = string.IsNullOrWhiteSpace(targetFolderName) ? displayName : targetFolderName.Trim();
            folderName = SanitizeFileName(folderName).Trim('.', ' ');
            if (string.IsNullOrEmpty(folderName) || folderName.Contains("\\") || folderName.Contains("/") || IsCacheDirectory(folderName))
                throw new IOException("目标文件夹名称无效：" + targetFolderName);

            string destination = Path.GetFullPath(Path.Combine(modsDirectory, folderName));
            string basePath = Path.GetFullPath(activeBase.Path);
            string patchPath = Path.GetFullPath(activeSub.Path);
            if (Directory.Exists(destination) || File.Exists(destination))
                throw new IOException("目标文件夹已存在，请更换名称或先删除旧目录：\n" + destination);
            if (IsInside(destination, basePath) || IsInside(destination, patchPath))
                throw new IOException("目标文件夹不能位于源 MOD 目录内。");

            BuildMergeIntoDirectory(modsDirectory, basePath, patchPath, activeRule, displayName, destination, false, fullCopy);
            return destination;
        }

        private static bool MatchSingleRule(string modsDirectory, List<ModEntry> mods,
            out SubmodMergeRule activeRule, out ModEntry activeBase, out ModEntry activeSub, out string displayName)
        {
            activeRule = null;
            activeBase = null;
            activeSub = null;
            displayName = null;
            if (mods == null || mods.Count < 2) return false;

            var rules = LoadRules(modsDirectory);
            var matched = new List<Tuple<SubmodMergeRule, ModEntry, ModEntry>>();
            var matchedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var rule in rules)
            {
                var baseMod = mods.FirstOrDefault(m => IsFolder(m.Path, rule.BaseFolder));
                var subMod = mods.FirstOrDefault(m => IsFolder(m.Path, rule.SubmodFolder));
                if (baseMod == null || subMod == null) continue;

                string key = rule.BaseFolder + "|" + rule.SubmodFolder;
                if (!matchedKeys.Add(key)) continue;
                matched.Add(Tuple.Create(rule, baseMod, subMod));
            }

            if (matched.Count == 0) return false;

            if (matched.Count > 1)
            {
                string names = string.Join(" / ", matched.Select(t => string.IsNullOrWhiteSpace(t.Item1.Name)
                    ? t.Item1.BaseFolder + " + " + t.Item1.SubmodFolder
                    : t.Item1.Name));
                throw new IOException("暂不支持同时叠加多个子 MOD 规则（" + names + "），请分别启动。");
            }

            var chosen = matched[0];
            activeRule = chosen.Item1;
            activeBase = chosen.Item2;
            activeSub = chosen.Item3;
            displayName = string.IsNullOrWhiteSpace(activeRule.Name)
                ? activeRule.BaseFolder + " + " + activeRule.SubmodFolder
                : activeRule.Name;
            return true;
        }

        private static string BuildCachedMerge(string modsDirectory, string rawBasePath, string rawPatchPath, SubmodMergeRule rule, string displayName)
        {
            string basePath = Path.GetFullPath(rawBasePath);
            string patchPath = Path.GetFullPath(rawPatchPath);
            string cacheRoot = Path.GetFullPath(Path.Combine(modsDirectory, CacheDirectory));
            if (IsInside(cacheRoot, basePath) || IsInside(cacheRoot, patchPath))
                throw new IOException(displayName + "：缓存目录不能位于源 MOD 内。");

            var baseFiles = GetFiles(basePath);
            var patchFiles = GetFiles(patchPath);
            string mode = (rule.Mode ?? "replace").Trim();
            string cachePrefix = string.IsNullOrWhiteSpace(rule.CachePrefix)
                ? SanitizeFileName(rule.BaseFolder + "-" + rule.SubmodFolder) + "-"
                : rule.CachePrefix;
            string fingerprint = Fingerprint(mode, rule, basePath, baseFiles, patchPath, patchFiles);
            string destination = Path.Combine(cacheRoot, cachePrefix + fingerprint);
            string marker = Path.Combine(destination, ".merge-complete");
            if (File.Exists(marker)) return destination;

            BuildMergeIntoDirectory(cacheRoot, basePath, patchPath, rule, displayName, destination, true, false);
            return destination;
        }

        private static void BuildMergeIntoDirectory(string stagingParent, string basePath, string patchPath,
            SubmodMergeRule rule, string displayName, string destination, bool writeMarker, bool fullCopy)
        {
            var baseFiles = GetFiles(basePath);
            var patchFiles = GetFiles(patchPath);
            string mode = (rule.Mode ?? "replace").Trim();
            string fingerprint = Fingerprint(mode, rule, basePath, baseFiles, patchPath, patchFiles);

            // Pre-validate mode-specific requirements before creating staging directory.
            string atpMergedText = null;
            List<string> promotedArchives = null;
            if (mode.Equals("promoteGib", StringComparison.OrdinalIgnoreCase))
            {
                promotedArchives = patchFiles.Where(IsArchive).ToList();
                if (promotedArchives.Count == 0 || promotedArchives.Any(f => !string.Equals(Path.GetDirectoryName(f), patchPath, StringComparison.OrdinalIgnoreCase)))
                    throw new IOException(displayName + "：需要位于子 MOD 目录顶层的资源包。");
            }
            else if (mode.Equals("atpTextMerge", StringComparison.OrdinalIgnoreCase))
            {
                promotedArchives = patchFiles.Where(IsArchive).ToList();
                if (promotedArchives.Any(f => !string.Equals(Path.GetDirectoryName(f), patchPath, StringComparison.OrdinalIgnoreCase)))
                    throw new IOException(displayName + "：子 MOD 资源包需要位于目录顶层。");
                atpMergedText = BuildAtpMergedText(baseFiles, patchFiles, rule, displayName);
            }
            else if (!mode.Equals("replace", StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException(displayName + "：不支持的合并模式 \"" + mode + "\"。");
            }

            Directory.CreateDirectory(stagingParent);
            string staging = Path.Combine(stagingParent, ".staging-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(staging);
            try
            {
                CopyFiles(basePath, baseFiles, staging, displayName, fullCopy);
                if (rule.RemoveBaseFiles != null)
                {
                    foreach (string name in rule.RemoveBaseFiles)
                    {
                        if (!string.IsNullOrWhiteSpace(name))
                            DeleteCopiedFile(staging, name);
                    }
                }

                if (mode.Equals("replace", StringComparison.OrdinalIgnoreCase))
                {
                    CopyFiles(patchPath, patchFiles, staging, displayName, fullCopy);
                }
                else
                {
                    string prefix = string.IsNullOrWhiteSpace(rule.PromotePrefix) ? "SUB-" : rule.PromotePrefix;
                    foreach (string file in promotedArchives)
                    {
                        string target = Path.Combine(staging, new string('!', 24) + prefix + Path.GetFileName(file) + ".gib");
                        if (File.Exists(target)) File.Delete(target);
                        if (fullCopy)
                            File.Copy(file, target, true);
                        else if (!CreateHardLink(target, file, IntPtr.Zero))
                            throw new IOException(displayName + "：无法创建资源硬链接（请确保 MOD 与目标目录位于同一 NTFS 分区，或改用完整复制模式）。",
                                new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
                    }
                    if (atpMergedText != null)
                    {
                        string overlayName = string.IsNullOrWhiteSpace(rule.OutputArchiveName) ? "Merged-Chinese.gib" : rule.OutputArchiveName;
                        string overlay = Path.Combine(staging, new string('!', 40) + overlayName);
                        BigArchiveTool.WriteSingleFileBig(overlay, @"Data\Generals.str", new UTF8Encoding(false).GetBytes(atpMergedText));
                    }
                }

                if (Fingerprint(mode, rule, basePath, GetFiles(basePath), patchPath, GetFiles(patchPath)) != fingerprint)
                    throw new IOException(displayName + "：合并期间源 MOD 已变化，请重试。");
                if (writeMarker)
                    File.WriteAllText(Path.Combine(staging, ".merge-complete"), fingerprint);
                if (Directory.Exists(destination))
                    throw new IOException(displayName + "：目标目录已存在，请更换名称或清理缓存后重试。");
                Directory.Move(staging, destination);
            }
            finally
            {
                if (Directory.Exists(staging)) Directory.Delete(staging, true);
            }
        }

        private static string BuildAtpMergedText(List<string> baseFiles, List<string> patchFiles, SubmodMergeRule rule, string displayName)
        {
            string zhName = string.IsNullOrWhiteSpace(rule.BaseChineseArchive) ? "!!Rotr_0_Chinese.gib" : rule.BaseChineseArchive;
            string enName = string.IsNullOrWhiteSpace(rule.BaseEnglishArchive) ? "!Rotr_English.gib" : rule.BaseEnglishArchive;
            string dataPrefix = string.IsNullOrWhiteSpace(rule.SubmodDataPrefix) ? "!!!!!!!!!!!!ATP_PR_Data_" : rule.SubmodDataPrefix;

            string chinese = baseFiles.FirstOrDefault(f => Path.GetFileName(f).Equals(zhName, StringComparison.OrdinalIgnoreCase));
            string english = baseFiles.FirstOrDefault(f => Path.GetFileName(f).Equals(enName, StringComparison.OrdinalIgnoreCase));
            string data = patchFiles.FirstOrDefault(f => Path.GetFileName(f).StartsWith(dataPrefix, StringComparison.OrdinalIgnoreCase));
            if (chinese == null || english == null || data == null)
                throw new IOException(displayName + "：未找到预期数据包（需要 " + zhName + "、" + enName + " 及 " + dataPrefix + "*）。");

            var zh = ReadBlocks(chinese);
            var en = ReadBlocks(english);
            var source = ReadBlocks(data);
            if (zh.Count == 0 || en.Count == 0 || source.Count == 0)
                throw new IOException(displayName + "：无法读取 MOD 文本。");

            var resultText = new StringBuilder();
            foreach (var pair in source)
            {
                string translated, baseline;
                string value = zh.TryGetValue(pair.Key, out translated) &&
                    (!en.TryGetValue(pair.Key, out baseline) || baseline == pair.Value) ? translated : pair.Value;
                resultText.Append(pair.Key).Append("\r\n").Append(value).Append("\r\nEND\r\n\r\n");
            }
            return resultText.ToString();
        }

        private static Dictionary<string, string> ReadBlocks(string archive)
        {
            var entry = BigArchiveTool.ReadEntries(archive).FirstOrDefault(e =>
                string.Equals(e.InternalPath.Replace('/', '\\'), @"Data\Generals.str", StringComparison.OrdinalIgnoreCase));
            if (entry == null) throw new IOException("资源包缺少 Generals.str: " + archive);
            string text = GameTextCodec.DecodeTextSmart(BigArchiveTool.ReadEntryBytes(entry)).TrimStart('\uFEFF');
            var blocks = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string key = null;
            var lines = new List<string>();
            foreach (string line in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            {
                if (key == null)
                {
                    if (string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith("//")) continue;
                    key = line.Trim();
                    lines.Clear();
                }
                else if (line.Trim().Equals("END", StringComparison.OrdinalIgnoreCase))
                {
                    blocks[key] = string.Join("\n", lines);
                    key = null;
                }
                else lines.Add(line);
            }
            if (key != null) throw new IOException("文本条目未结束: " + key);
            return blocks.ToDictionary(p => p.Key, p => p.Value.Replace("\n", "\r\n"), StringComparer.OrdinalIgnoreCase);
        }

        private static string SanitizeFileName(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            return new string((name ?? "merge").Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        }

        private static bool IsArchive(string file)
        {
            string ext = Path.GetExtension(file);
            return ext.Equals(".big", StringComparison.OrdinalIgnoreCase) ||
                ext.Equals(".gib", StringComparison.OrdinalIgnoreCase) ||
                ext.Equals(".zhe", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsFolder(string path, string name)
        {
            return !string.IsNullOrEmpty(path) && !string.IsNullOrEmpty(name) && Directory.Exists(path) &&
                string.Equals(Path.GetFileName(path.TrimEnd('\\', '/')), name, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsInside(string path, string parent)
        {
            return path.StartsWith(parent.TrimEnd('\\', '/') + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(path, parent, StringComparison.OrdinalIgnoreCase);
        }

        private static List<string> GetFiles(string root)
        {
            var files = new List<string>();
            var dirs = new Stack<string>();
            dirs.Push(root);
            while (dirs.Count > 0)
            {
                string dir = dirs.Pop();
                if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("不支持包含链接的 MOD 目录：" + dir);
                foreach (string child in Directory.GetDirectories(dir)) dirs.Push(child);
                foreach (string file in Directory.GetFiles(dir))
                {
                    if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
                        throw new IOException("不支持链接文件：" + file);
                    files.Add(file);
                }
            }
            return files.OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static string Fingerprint(string mode, SubmodMergeRule rule, string basePath, List<string> baseFiles, string patchPath, List<string> patchFiles)
        {
            var text = new StringBuilder("merge-v2|").Append(mode).Append('\n');
            if (rule.RemoveBaseFiles != null)
                text.Append("rm:").Append(string.Join(",", rule.RemoveBaseFiles.OrderBy(s => s, StringComparer.OrdinalIgnoreCase))).Append('\n');
            if (!string.IsNullOrEmpty(rule.PromotePrefix))
                text.Append("pfx:").Append(rule.PromotePrefix).Append('\n');
            foreach (var group in new[] { new { Root = basePath, Files = baseFiles }, new { Root = patchPath, Files = patchFiles } })
            {
                text.AppendLine(group.Root);
                foreach (string file in group.Files)
                {
                    var info = new FileInfo(file);
                    text.Append(file.Substring(group.Root.Length)).Append('|').Append(info.Length)
                        .Append('|').Append(info.LastWriteTimeUtc.Ticks).AppendLine();
                }
            }
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()))).Replace("-", "").Substring(0, 24);
        }

        private static void CopyFiles(string root, List<string> files, string destination, string displayName, bool fullCopy)
        {
            foreach (string file in files)
            {
                string target = Path.Combine(destination, file.Substring(root.Length).TrimStart('\\', '/'));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                // Remove an existing cache link before replacing it. Writing through
                // a hard link would also modify the source archive.
                if (File.Exists(target)) File.Delete(target);
                if (!fullCopy && IsArchive(file))
                {
                    if (!CreateHardLink(target, file, IntPtr.Zero))
                        throw new IOException(displayName + "：无法为资源包创建硬链接，请将 MOD 和目标目录放在同一 NTFS 卷上，或改用完整复制模式。",
                            new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
                }
                else File.Copy(file, target);
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool CreateHardLink(string newFile, string existingFile, IntPtr reserved);

        private static void DeleteCopiedFile(string root, string name)
        {
            string path = Path.Combine(root, name);
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
