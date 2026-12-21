using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using System.Text;

namespace GeneralQoLModLauncher
{
    internal static class RotrHanpatchMerge
    {
        private const string CacheDirectory = ".GeneralQoLCache";

        public static bool IsCacheDirectory(string path)
        {
            return string.Equals(Path.GetFileName(path.TrimEnd('\\', '/')), CacheDirectory, StringComparison.OrdinalIgnoreCase);
        }

        public static List<ModEntry> Prepare(string modsDirectory, List<ModEntry> mods)
        {
            var rotr = mods.FirstOrDefault(m => IsFolder(m.Path, "ROTR"));
            var patch = mods.FirstOrDefault(m => IsFolder(m.Path, "hanpatch"));
            var epa = mods.FirstOrDefault(m => IsFolder(m.Path, "Pacific Alliance"));
            if (rotr != null && epa != null && patch != null)
                throw new IOException("请分别启动 Hanpatch 和 Pacific Alliance，当前不支持同时叠加两个子 MOD。");
            var atp = mods.FirstOrDefault(m => IsFolder(m.Path, "rotr atp"));
            if (rotr != null && atp != null && (patch != null || epa != null))
                throw new IOException("请分别启动 ATP 和其他 ROTR 子 MOD。");
            if (rotr != null && atp != null)
                return PrepareAtp(modsDirectory, mods, rotr, atp);
            if (rotr != null && epa != null)
                return PrepareEpa(modsDirectory, mods, rotr, epa);
            if (rotr == null || patch == null) return mods;

            string basePath = Path.GetFullPath(rotr.Path);
            string patchPath = Path.GetFullPath(patch.Path);
            string cacheRoot = Path.GetFullPath(Path.Combine(modsDirectory, CacheDirectory));
            if (IsInside(cacheRoot, basePath) || IsInside(cacheRoot, patchPath))
                throw new IOException("缓存目录不能位于源 MOD 内。");

            var baseFiles = GetFiles(basePath);
            var patchFiles = GetFiles(patchPath);
            string fingerprint = Fingerprint(basePath, baseFiles, patchPath, patchFiles);
            string destination = Path.Combine(cacheRoot, "ROTR-Hanpatch-" + fingerprint);
            string marker = Path.Combine(destination, ".merge-complete");
            if (!File.Exists(marker))
            {
                Directory.CreateDirectory(cacheRoot);
                string staging = Path.Combine(cacheRoot, ".staging-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(staging);
                try
                {
                    CopyFiles(basePath, baseFiles, staging);
                    // Hanpatch v32 requires these two ROTR archives to be replaced.
                    DeleteCopiedFile(staging, "!!Rotr_Intrnl_INI.gib");
                    DeleteCopiedFile(staging, "!!Rotr_Intrnl_Eng.gib");
                    CopyFiles(patchPath, patchFiles, staging);
                    if (Fingerprint(basePath, GetFiles(basePath), patchPath, GetFiles(patchPath)) != fingerprint)
                        throw new IOException("合并期间源 MOD 已变化，请重试。");
                    File.WriteAllText(Path.Combine(staging, ".merge-complete"), fingerprint);
                    if (Directory.Exists(destination))
                        throw new IOException("合并缓存目录已存在但不完整，请检查缓存目录后重试。");
                    Directory.Move(staging, destination);
                }
                finally
                {
                    if (Directory.Exists(staging)) Directory.Delete(staging, true);
                }
            }

            var result = mods.Where(m => m != rotr && m != patch).ToList();
            result.Insert(0, new ModEntry { Name = "ROTR + Hanpatch", Path = destination, Source = "合并缓存" });
            return result;
        }

        private static List<ModEntry> PrepareAtp(string modsDirectory, List<ModEntry> mods, ModEntry rotr, ModEntry atp)
        {
            string basePath = Path.GetFullPath(rotr.Path);
            string patchPath = Path.GetFullPath(atp.Path);
            string cacheRoot = Path.GetFullPath(Path.Combine(modsDirectory, CacheDirectory));
            if (IsInside(cacheRoot, basePath) || IsInside(cacheRoot, patchPath))
                throw new IOException("缓存目录不能位于源 MOD 内。");
            var baseFiles = GetFiles(basePath);
            var patchFiles = GetFiles(patchPath);
            string fingerprint = Fingerprint(basePath, baseFiles, patchPath, patchFiles);
            string destination = Path.Combine(cacheRoot, "ROTR-ATP-v1-" + fingerprint);
            if (!File.Exists(Path.Combine(destination, ".merge-complete")))
            {
                string chinese = baseFiles.FirstOrDefault(f => Path.GetFileName(f).Equals("!!Rotr_0_Chinese.gib", StringComparison.OrdinalIgnoreCase));
                string english = baseFiles.FirstOrDefault(f => Path.GetFileName(f).Equals("!Rotr_English.gib", StringComparison.OrdinalIgnoreCase));
                string data = patchFiles.FirstOrDefault(f => Path.GetFileName(f).StartsWith("!!!!!!!!!!!!ATP_PR_Data_", StringComparison.OrdinalIgnoreCase));
                var archives = patchFiles.Where(IsArchive).ToList();
                if (chinese == null || english == null || data == null || archives.Any(f => !string.Equals(Path.GetDirectoryName(f), patchPath, StringComparison.OrdinalIgnoreCase)))
                    throw new IOException("未找到预期的 ROTR 中文、英文或 ATP 数据包。");
                var zh = ReadBlocks(chinese);
                var en = ReadBlocks(english);
                var source = ReadBlocks(data);
                if (zh.Count == 0 || en.Count == 0 || source.Count == 0)
                    throw new IOException("无法读取 MOD 文本。");
                var resultText = new StringBuilder();
                foreach (var pair in source)
                {
                    string translated, baseline;
                    string value = zh.TryGetValue(pair.Key, out translated) &&
                        (!en.TryGetValue(pair.Key, out baseline) || baseline == pair.Value) ? translated : pair.Value;
                    resultText.Append(pair.Key).Append("\r\n").Append(value).Append("\r\nEND\r\n\r\n");
                }
                Directory.CreateDirectory(cacheRoot);
                string staging = Path.Combine(cacheRoot, ".staging-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(staging);
                try
                {
                    CopyFiles(basePath, baseFiles, staging);
                    foreach (string file in archives)
                    {
                        string target = Path.Combine(staging, new string('!', 24) + "ATP-" + Path.GetFileName(file) + ".gib");
                        if (!CreateHardLink(target, file, IntPtr.Zero))
                            throw new IOException("无法创建 ATP 资源硬链接。", new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
                    }
                    string overlay = Path.Combine(staging, new string('!', 40) + "ROTR-ATP-Chinese.gib");
                    BigArchiveTool.WriteSingleFileBig(overlay, @"Data\Generals.str", new UTF8Encoding(false).GetBytes(resultText.ToString()));
                    if (Fingerprint(basePath, GetFiles(basePath), patchPath, GetFiles(patchPath)) != fingerprint)
                        throw new IOException("合并期间源 MOD 已变化，请重试。");
                    File.WriteAllText(Path.Combine(staging, ".merge-complete"), fingerprint);
                    if (Directory.Exists(destination)) throw new IOException("合并缓存不完整，请检查缓存目录。");
                    Directory.Move(staging, destination);
                }
                finally { if (Directory.Exists(staging)) Directory.Delete(staging, true); }
            }
            var result = mods.Where(m => m != rotr && m != atp).ToList();
            result.Insert(0, new ModEntry { Name = "ROTR + ATP 中文", Path = destination, Source = "合并缓存" });
            return result;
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

        private static List<ModEntry> PrepareEpa(string modsDirectory, List<ModEntry> mods, ModEntry rotr, ModEntry epa)
        {
            string basePath = Path.GetFullPath(rotr.Path);
            string patchPath = Path.GetFullPath(epa.Path);
            string cacheRoot = Path.GetFullPath(Path.Combine(modsDirectory, CacheDirectory));
            if (IsInside(cacheRoot, basePath) || IsInside(cacheRoot, patchPath))
                throw new IOException("缓存目录不能位于源 MOD 内。");

            var baseFiles = GetFiles(basePath);
            var patchFiles = GetFiles(patchPath);
            var archives = patchFiles.Where(f => IsArchive(f)).ToList();
            if (archives.Count == 0 || archives.Any(f => !string.Equals(Path.GetDirectoryName(f), patchPath, StringComparison.OrdinalIgnoreCase)))
                throw new IOException("EPA 需要位于目录顶层的资源包。");
            string fingerprint = Fingerprint(basePath, baseFiles, patchPath, patchFiles);
            string destination = Path.Combine(cacheRoot, "ROTR-EPA-v1-" + fingerprint);
            if (!File.Exists(Path.Combine(destination, ".merge-complete")))
            {
                Directory.CreateDirectory(cacheRoot);
                string staging = Path.Combine(cacheRoot, ".staging-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(staging);
                try
                {
                    CopyFiles(basePath, baseFiles, staging);
                    // BIG and GIB use the same archive format. Give EPA archives
                    // GIB names with higher priority than the base archives.
                    foreach (string file in archives)
                    {
                        string name = new string('!', 24) + "EPA-" + Path.GetFileName(file) + ".gib";
                        string target = Path.Combine(staging, name);
                        if (File.Exists(target)) File.Delete(target);
                        if (!CreateHardLink(target, file, IntPtr.Zero))
                            throw new IOException("无法创建 EPA 资源硬链接。", new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
                    }
                    if (Fingerprint(basePath, GetFiles(basePath), patchPath, GetFiles(patchPath)) != fingerprint)
                        throw new IOException("合并期间源 MOD 已变化，请重试。");
                    File.WriteAllText(Path.Combine(staging, ".merge-complete"), fingerprint);
                    if (Directory.Exists(destination))
                        throw new IOException("合并缓存目录已存在但不完整，请检查缓存目录后重试。");
                    Directory.Move(staging, destination);
                }
                finally
                {
                    if (Directory.Exists(staging)) Directory.Delete(staging, true);
                }
            }
            var result = mods.Where(m => m != rotr && m != epa).ToList();
            result.Insert(0, new ModEntry { Name = "ROTR + EPA", Path = destination, Source = "合并缓存" });
            return result;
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
            return !string.IsNullOrEmpty(path) && Directory.Exists(path) &&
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

        private static string Fingerprint(string basePath, List<string> baseFiles, string patchPath, List<string> patchFiles)
        {
            var text = new StringBuilder("rotr-hanpatch-v1\n");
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

        private static void CopyFiles(string root, List<string> files, string destination)
        {
            foreach (string file in files)
            {
                string target = Path.Combine(destination, file.Substring(root.Length).TrimStart('\\', '/'));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                // Remove an existing cache link before replacing it. Writing through
                // a hard link would also modify the source archive.
                if (File.Exists(target)) File.Delete(target);
                string ext = Path.GetExtension(file);
                bool archive = ext.Equals(".big", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".gib", StringComparison.OrdinalIgnoreCase) ||
                    ext.Equals(".zhe", StringComparison.OrdinalIgnoreCase);
                if (archive)
                {
                    if (!CreateHardLink(target, file, IntPtr.Zero))
                        throw new IOException("无法为资源包创建硬链接，请将 MOD 和缓存放在同一 NTFS 卷上。", new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()));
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
