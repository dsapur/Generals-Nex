using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace GeneralQoLModLauncher
{
    internal sealed class BigArchiveEntry
    {
        public string ArchivePath { get; set; }
        public string InternalPath { get; set; }
        public uint Offset { get; set; }
        public uint Size { get; set; }
    }

    internal sealed class ModStringEntry
    {
        public string Label { get; set; }
        public string Text { get; set; }
        public string Speech { get; set; }
        public string SourceText { get; set; }
    }

    internal sealed class LoadedModTextSource
    {
        public string SourceDescription { get; set; }
        public string Format { get; set; } // "STR", "CSF", "TXT"
        public string InternalArchivePath { get; set; }
        public string DirectOutputPath { get; set; }
        public string BackupOriginalPath { get; set; }
        public string TargetPatchBigPath { get; set; }
        public uint CsfLanguageId { get; set; }
        public List<ModStringEntry> Entries { get; set; }
    }

    internal static class BigArchiveTool
    {
        public static List<BigArchiveEntry> ReadEntries(string archivePath)
        {
            var result = new List<BigArchiveEntry>();
            using (var fs = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var br = new BinaryReader(fs, Encoding.ASCII))
            {
                if (fs.Length < 16) return result;
                byte[] magic = br.ReadBytes(4);
                if (magic.Length != 4 || magic[0] != (byte)'B' || magic[1] != (byte)'I' || magic[2] != (byte)'G' || magic[3] != (byte)'F')
                    return result;

                br.ReadUInt32(); // archiveFileSize (LE)
                uint numFiles = ReadUInt32BE(br);
                br.ReadUInt32(); // headerSize (BE)

                for (uint i = 0; i < numFiles; i++)
                {
                    if (fs.Position + 8 > fs.Length) break;
                    uint offset = ReadUInt32BE(br);
                    uint size = ReadUInt32BE(br);
                    string name = ReadNullTerminatedAscii(br);
                    result.Add(new BigArchiveEntry
                    {
                        ArchivePath = archivePath,
                        InternalPath = name,
                        Offset = offset,
                        Size = size
                    });
                }
            }
            return result;
        }

        public static byte[] ReadEntryBytes(BigArchiveEntry entry)
        {
            using (var fs = new FileStream(entry.ArchivePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                fs.Seek(entry.Offset, SeekOrigin.Begin);
                var data = new byte[entry.Size];
                int read = 0;
                while (read < data.Length)
                {
                    int n = fs.Read(data, read, data.Length - read);
                    if (n <= 0) break;
                    read += n;
                }
                return data;
            }
        }

        public static void WriteSingleFileBig(string bigOutputPath, string internalPath, byte[] payload)
        {
            var map = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
            map[internalPath] = payload;
            WriteBig(bigOutputPath, map);
        }

        public static void WriteBig(string bigOutputPath, IDictionary<string, byte[]> files)
        {
            string dir = Path.GetDirectoryName(bigOutputPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            var items = files.OrderBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).ToList();
            uint tableSize = 16;
            var encodedNames = new List<byte[]>();
            foreach (var item in items)
            {
                string norm = item.Key.Replace('/', '\\');
                byte[] nameBytes = Encoding.ASCII.GetBytes(norm);
                encodedNames.Add(nameBytes);
                tableSize += (uint)(8 + nameBytes.Length + 1);
            }

            uint headerSize = tableSize;
            uint currentOffset = headerSize;
            var offsets = new uint[items.Count];
            for (int i = 0; i < items.Count; i++)
            {
                offsets[i] = currentOffset;
                currentOffset += (uint)items[i].Value.Length;
            }
            uint totalSize = currentOffset;

            string tempPath = bigOutputPath + ".tmp";
            using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var bw = new BinaryWriter(fs))
            {
                bw.Write(Encoding.ASCII.GetBytes("BIGF"));
                bw.Write(totalSize); // LE per BIGFileSystem::openArchiveFile
                WriteUInt32BE(bw, (uint)items.Count);
                WriteUInt32BE(bw, headerSize);

                for (int i = 0; i < items.Count; i++)
                {
                    WriteUInt32BE(bw, offsets[i]);
                    WriteUInt32BE(bw, (uint)items[i].Value.Length);
                    bw.Write(encodedNames[i]);
                    bw.Write((byte)0);
                }

                for (int i = 0; i < items.Count; i++)
                {
                    bw.Write(items[i].Value);
                }
            }

            if (File.Exists(bigOutputPath)) File.Delete(bigOutputPath);
            File.Move(tempPath, bigOutputPath);
        }

        private static uint ReadUInt32BE(BinaryReader br)
        {
            byte[] b = br.ReadBytes(4);
            if (b.Length < 4) return 0;
            return ((uint)b[0] << 24) | ((uint)b[1] << 16) | ((uint)b[2] << 8) | b[3];
        }

        private static void WriteUInt32BE(BinaryWriter bw, uint val)
        {
            bw.Write((byte)((val >> 24) & 0xFF));
            bw.Write((byte)((val >> 16) & 0xFF));
            bw.Write((byte)((val >> 8) & 0xFF));
            bw.Write((byte)(val & 0xFF));
        }

        private static string ReadNullTerminatedAscii(BinaryReader br)
        {
            var bytes = new List<byte>();
            while (br.BaseStream.Position < br.BaseStream.Length)
            {
                byte c = br.ReadByte();
                if (c == 0) break;
                bytes.Add(c);
            }
            return Encoding.ASCII.GetString(bytes.ToArray());
        }
    }

    internal static class GameTextCodec
    {
        private const uint CSF_ID = 0x43534620;          // " FSC"
        private const uint CSF_LABEL = 0x4C424C20;       // " LBL"
        private const uint CSF_STRING = 0x53545220;      // " RTS"
        private const uint CSF_STRINGWITHWAVE = 0x53545257; // "WRTS"

        public static List<ModStringEntry> ParseCsf(byte[] data, out uint langId)
        {
            langId = 0;
            var entries = new List<ModStringEntry>();
            using (var ms = new MemoryStream(data))
            using (var br = new BinaryReader(ms))
            {
                if (ms.Length < 24) throw new InvalidDataException("CSF 文件头过短。");
                uint id = br.ReadUInt32();
                if (id != CSF_ID) throw new InvalidDataException("不是有效的 Generals CSF 文件。");
                uint version = br.ReadUInt32();
                uint numLabels = br.ReadUInt32();
                br.ReadUInt32(); // numStrings
                br.ReadUInt32(); // skip
                uint headerLanguage = br.ReadUInt32();
                langId = version >= 2 ? headerLanguage : 0;

                for (uint i = 0; i < numLabels; i++)
                {
                    if (ms.Position + 12 > ms.Length) break;
                    uint lblTag = br.ReadUInt32();
                    if (lblTag != CSF_LABEL) break;

                    uint numStr = br.ReadUInt32();
                    int lblLen = br.ReadInt32();
                    string label = Encoding.ASCII.GetString(br.ReadBytes(lblLen));

                    string firstText = "";
                    string firstSpeech = "";
                    for (uint s = 0; s < numStr; s++)
                    {
                        uint strTag = br.ReadUInt32();
                        if (strTag != CSF_STRING && strTag != CSF_STRINGWITHWAVE)
                            throw new InvalidDataException("CSF 条目格式异常: " + label);

                        int charLen = br.ReadInt32();
                        byte[] rawChars = br.ReadBytes(charLen * 2);
                        for (int b = 0; b < rawChars.Length; b++)
                            rawChars[b] = (byte)~rawChars[b];
                        string decoded = Encoding.Unicode.GetString(rawChars);

                        string speech = "";
                        if (strTag == CSF_STRINGWITHWAVE)
                        {
                            int waveLen = br.ReadInt32();
                            if (waveLen > 0)
                                speech = Encoding.ASCII.GetString(br.ReadBytes(waveLen));
                        }

                        if (s == 0)
                        {
                            firstText = decoded;
                            firstSpeech = speech;
                        }
                    }

                    entries.Add(new ModStringEntry
                    {
                        Label = label,
                        Text = firstText,
                        SourceText = firstText,
                        Speech = firstSpeech ?? ""
                    });
                }
            }
            return entries;
        }

        public static byte[] WriteCsf(IList<ModStringEntry> entries, uint langId)
        {
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                uint numLabels = (uint)entries.Count;
                bw.Write(CSF_ID);
                bw.Write((uint)3);
                bw.Write(numLabels);
                bw.Write(numLabels);
                bw.Write((uint)0);
                bw.Write(langId);

                for (int i = 0; i < entries.Count; i++)
                {
                    var e = entries[i];
                    byte[] lblBytes = Encoding.ASCII.GetBytes(e.Label ?? "");
                    bw.Write(CSF_LABEL);
                    bw.Write((uint)1);
                    bw.Write(lblBytes.Length);
                    bw.Write(lblBytes);

                    bool hasSpeech = !string.IsNullOrEmpty(e.Speech);
                    bw.Write(hasSpeech ? CSF_STRINGWITHWAVE : CSF_STRING);

                    string txt = e.Text ?? "";
                    byte[] utf16 = Encoding.Unicode.GetBytes(txt);
                    bw.Write(utf16.Length / 2);
                    for (int b = 0; b < utf16.Length; b++)
                        bw.Write((byte)~utf16[b]);

                    if (hasSpeech)
                    {
                        byte[] sp = Encoding.ASCII.GetBytes(e.Speech);
                        bw.Write(sp.Length);
                        bw.Write(sp);
                    }
                }
                return ms.ToArray();
            }
        }

        public static List<ModStringEntry> ParseStr(byte[] data)
        {
            string content = DecodeTextSmart(data);
            var entries = new List<ModStringEntry>();
            string[] lines = content.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

            int idx = 0;
            while (idx < lines.Length)
            {
                string line = lines[idx++].Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith("//"))
                    continue;

                string label = line;
                string textValue = "";
                string speechValue = "";
                bool readString = false;

                while (idx < lines.Length)
                {
                    string rawInner = lines[idx++];
                    string inner = rawInner.Trim();
                    if (inner.StartsWith("\"") && !readString)
                    {
                        var sb = new StringBuilder();
                        string rest = inner.Substring(1);
                        bool closed = false;
                        string afterQuote = "";
                        while (true)
                        {
                            bool slash = false;
                            for (int c = 0; c < rest.Length; c++)
                            {
                                char ch = rest[c];
                                if (slash)
                                {
                                    slash = false;
                                    if (ch == 'n') sb.Append('\n');
                                    else if (ch == 't') sb.Append('\t');
                                    else sb.Append(ch);
                                }
                                else if (ch == '\\')
                                {
                                    slash = true;
                                }
                                else if (ch == '"')
                                {
                                    closed = true;
                                    afterQuote = rest.Substring(c + 1).Trim();
                                    break;
                                }
                                else
                                {
                                    sb.Append(ch);
                                }
                            }

                            if (closed || idx >= lines.Length) break;
                            sb.Append(' ');
                            rest = lines[idx++];
                        }

                        textValue = sb.ToString();
                        if (!string.IsNullOrEmpty(afterQuote))
                        {
                            if (afterQuote.StartsWith("=")) afterQuote = afterQuote.Substring(1).Trim();
                            int spIdx = afterQuote.IndexOf(' ');
                            speechValue = spIdx > 0 ? afterQuote.Substring(0, spIdx) : afterQuote;
                        }
                        readString = true;
                    }
                    else if (inner.Equals("END", StringComparison.OrdinalIgnoreCase))
                    {
                        break;
                    }
                }

                entries.Add(new ModStringEntry
                {
                    Label = label,
                    Text = textValue,
                    SourceText = textValue,
                    Speech = speechValue ?? ""
                });
            }

            return entries;
        }

        public static byte[] WriteStr(IList<ModStringEntry> entries)
        {
            var sb = new StringBuilder();
            sb.AppendLine("// Generated by General QoL Mod Launcher Translator (UTF-8)");
            sb.AppendLine();

            for (int i = 0; i < entries.Count; i++)
            {
                var e = entries[i];
                if (string.IsNullOrWhiteSpace(e.Label)) continue;
                sb.AppendLine(e.Label.Trim());

                string escaped = EscapeStrValue(e.Text ?? "");
                if (!string.IsNullOrEmpty(e.Speech))
                    sb.AppendLine("\"" + escaped + "\" = " + e.Speech.Trim());
                else
                    sb.AppendLine("\"" + escaped + "\"");

                sb.AppendLine("END");
                sb.AppendLine();
            }

            return new UTF8Encoding(false).GetBytes(sb.ToString());
        }

        private static string EscapeStrValue(string value)
        {
            var sb = new StringBuilder(value.Length + 8);
            for (int i = 0; i < value.Length; i++)
            {
                char ch = value[i];
                if (ch == '\\') sb.Append("\\\\");
                else if (ch == '"') sb.Append("\\\"");
                else if (ch == '\r') continue;
                else if (ch == '\n') sb.Append("\\n");
                else if (ch == '\t') sb.Append("\\t");
                else sb.Append(ch);
            }
            return sb.ToString();
        }

        public static string DecodeTextSmart(byte[] data)
        {
            if (data == null || data.Length == 0) return "";
            if (data.Length >= 3 && data[0] == 0xEF && data[1] == 0xBB && data[2] == 0xBF)
                return Encoding.UTF8.GetString(data, 3, data.Length - 3);
            try
            {
                var strictUtf8 = new UTF8Encoding(false, true);
                return strictUtf8.GetString(data);
            }
            catch
            {
                return Encoding.GetEncoding(1252).GetString(data);
            }
        }

        public static bool IsChinesePatch(string path)
        {
            string name = Path.GetFileName(path);
            if (string.IsNullOrEmpty(name)) return false;
            int bangs = CountLeadingBangs(name);
            if (bangs < 1) return false;
            string rest = name.Substring(bangs);
            return rest.Equals("Z_ChinesePatch.big", StringComparison.OrdinalIgnoreCase) ||
                   rest.Equals("Z_ChinesePatch.gib", StringComparison.OrdinalIgnoreCase);
        }

        private static int CountLeadingBangs(string fileName)
        {
            int count = 0;
            while (count < fileName.Length && fileName[count] == '!') count++;
            return count;
        }

        public static string[] FindExistingChinesePatches(string directory)
        {
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
                return new string[0];
            return Directory.GetFiles(directory, "*Z_ChinesePatch.*", SearchOption.TopDirectoryOnly)
                .Where(IsChinesePatch)
                .OrderByDescending(f => Path.GetFileName(f).EndsWith(".gib", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                .ThenByDescending(f => CountLeadingBangs(Path.GetFileName(f)))
                .ToArray();
        }

        internal static string CsfPathForLanguage(string language)
        {
            if (string.IsNullOrWhiteSpace(language) || language.Any(c => c < 'A' || c > 'z' || (c > 'Z' && c < 'a')))
                language = "English";
            return "Data\\" + language + "\\generals.csf";
        }

        private static string ActiveCsfPath()
        {
            try
            {
                using (var hive = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry32))
                using (var key = hive.OpenSubKey(@"SOFTWARE\Electronic Arts\EA Games\Command and Conquer Generals Zero Hour"))
                    return CsfPathForLanguage(key == null ? null : key.GetValue("language") as string);
            }
            catch (System.Security.SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
            return CsfPathForLanguage(null);
        }

        private static string GetPatchPath(string directory, IEnumerable<string> sourceArchives)
        {
            // Directory mods load .gib after .big, and within the same extension
            // earlier alphabetical prefixes (more leading '!') win. Ensure the
            // generated patch has strictly more leading '!' than any source archive.
            var list = sourceArchives != null ? sourceArchives.Where(a => !IsChinesePatch(a)).ToList() : new List<string>();
            bool hasGib = list.Any(a => a.EndsWith(".gib", StringComparison.OrdinalIgnoreCase));
            bool hasExistingGib = FindExistingChinesePatches(directory)
                .Any(p => p.EndsWith(".gib", StringComparison.OrdinalIgnoreCase));
            bool useGib = hasGib || hasExistingGib;

            int maxBangs = 0;
            foreach (string arch in list)
            {
                bool sameExt = useGib
                    ? arch.EndsWith(".gib", StringComparison.OrdinalIgnoreCase)
                    : arch.EndsWith(".big", StringComparison.OrdinalIgnoreCase);
                if (!sameExt) continue;
                int bangs = CountLeadingBangs(Path.GetFileName(arch));
                if (bangs > maxBangs) maxBangs = bangs;
            }
            int requiredBangs = Math.Min(60, Math.Max(3, maxBangs + 1));
            string ext = useGib ? ".gib" : ".big";
            return Path.Combine(directory, new string('!', requiredBangs) + "Z_ChinesePatch" + ext);
        }

        public static void ApplyLooseStrPatch(string looseStrPath, string backupPath, byte[] payload)
        {
            if (string.IsNullOrEmpty(looseStrPath) || string.IsNullOrEmpty(backupPath))
                throw new ArgumentException("路径为空。");
            if (!File.Exists(backupPath) && File.Exists(looseStrPath))
            {
                string backupTemp = backupPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try
                {
                    File.Copy(looseStrPath, backupTemp, true);
                    File.Move(backupTemp, backupPath);
                }
                finally { if (File.Exists(backupTemp)) File.Delete(backupTemp); }
            }
            string temp = looseStrPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temp, payload);
                if (File.Exists(looseStrPath)) File.Replace(temp, looseStrPath, null);
                else File.Move(temp, looseStrPath);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        public static bool RestoreLooseStrPatch(string looseStrPath, string backupPath)
        {
            if (string.IsNullOrEmpty(looseStrPath) || string.IsNullOrEmpty(backupPath) || !File.Exists(backupPath))
                return false;
            string temp = looseStrPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.Copy(backupPath, temp, true);
                if (File.Exists(looseStrPath)) File.Replace(temp, looseStrPath, null);
                else File.Move(temp, looseStrPath);
                File.Delete(backupPath);
                return true;
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        public static LoadedModTextSource LoadFromModPath(string modPath)
        {
            if (string.IsNullOrEmpty(modPath))
                throw new ArgumentException("路径为空。");

            if (File.Exists(modPath))
            {
                string ext = Path.GetExtension(modPath).ToLowerInvariant();
                if (ext == ".csf")
                {
                    uint lang;
                    var list = ParseCsf(File.ReadAllBytes(modPath), out lang);
                    return new LoadedModTextSource
                    {
                        SourceDescription = Path.GetFileName(modPath),
                        Format = "CSF",
                        CsfLanguageId = lang,
                        DirectOutputPath = modPath + ".zh_CN.csf",
                        Entries = list
                    };
                }
                if (ext == ".str")
                {
                    var list = ParseStr(File.ReadAllBytes(modPath));
                    return new LoadedModTextSource
                    {
                        SourceDescription = Path.GetFileName(modPath),
                        Format = "STR",
                        DirectOutputPath = modPath + ".zh_CN.str",
                        Entries = list
                    };
                }
                if (ext == ".txt" || ext == ".ini" || ext == ".md")
                {
                    string txt = DecodeTextSmart(File.ReadAllBytes(modPath));
                    string[] lines = txt.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
                    var list = new List<ModStringEntry>();
                    for (int i = 0; i < lines.Length; i++)
                    {
                        list.Add(new ModStringEntry
                        {
                            Label = "LINE_" + (i + 1).ToString("D5"),
                            Text = lines[i],
                            SourceText = lines[i],
                            Speech = ""
                        });
                    }
                    return new LoadedModTextSource
                    {
                        SourceDescription = Path.GetFileName(modPath),
                        Format = "TXT",
                        DirectOutputPath = Path.ChangeExtension(modPath, null) + ".zh_CN" + ext,
                        Entries = list
                    };
                }
                if (ext == ".big" || ext == ".gib")
                {
                    return LoadFromArchives(new[] { modPath }, Path.GetDirectoryName(modPath), modPath);
                }

                throw new NotSupportedException("不支持的文件类型: " + ext);
            }

            if (Directory.Exists(modPath))
            {
                // Check loose Data\generals.str or Data\English\generals.csf or archives sorted like BIGFileSystem
                var archives = Directory.GetFiles(modPath, "*.*", SearchOption.AllDirectories)
                    .Where(f => (f.EndsWith(".big", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".gib", StringComparison.OrdinalIgnoreCase))
                             && !IsChinesePatch(f))
                    .OrderBy(f => f, StringComparer.OrdinalIgnoreCase)
                    .ToList();

                string looseStr = Path.Combine(modPath, "Data\\generals.str");
                if (File.Exists(looseStr))
                {
                    string backupPath = looseStr + ".orig.bak";
                    string readPath = File.Exists(backupPath) ? backupPath : looseStr;
                    return new LoadedModTextSource
                    {
                        SourceDescription = File.Exists(backupPath) ? "松散 Data\\generals.str（已启用汉化，读取原备份）" : "松散 Data\\generals.str",
                        Format = "STR",
                        InternalArchivePath = "Data\\generals.str",
                        DirectOutputPath = looseStr,
                        BackupOriginalPath = backupPath,
                        Entries = ParseStr(File.ReadAllBytes(readPath))
                    };
                }

                string looseCsf = Path.Combine(modPath, "Data\\English\\generals.csf");
                if (File.Exists(looseCsf))
                {
                    bool hasArchiveStr = false;
                    foreach (string archive in archives)
                    {
                        try
                        {
                            if (BigArchiveTool.ReadEntries(archive).Any(e =>
                                e.InternalPath.Replace('/', '\\').Equals("Data\\generals.str", StringComparison.OrdinalIgnoreCase)))
                            {
                                hasArchiveStr = true;
                                break;
                            }
                        }
                        catch (IOException) { }
                    }
                    if (!hasArchiveStr)
                    {
                        uint lang;
                        var parsedEntries = ParseCsf(File.ReadAllBytes(looseCsf), out lang);
                        return new LoadedModTextSource
                        {
                            SourceDescription = "松散 Data\\English\\generals.csf",
                            Format = "CSF",
                            InternalArchivePath = ActiveCsfPath(),
                            CsfLanguageId = lang,
                            TargetPatchBigPath = GetPatchPath(modPath, archives),
                            Entries = parsedEntries
                        };
                    }
                }

                if (archives.Count > 0)
                    return LoadFromArchives(archives, modPath, modPath);
            }

            throw new FileNotFoundException("未在该 Mod 中找到 generals.str 或 generals.csf 文本表。");
        }

        private static LoadedModTextSource LoadFromArchives(IEnumerable<string> sortedArchives, string outputDir, string sourceLabel)
        {
            var allEntries = new List<BigArchiveEntry>();
            foreach (var arch in sortedArchives.OrderBy(a => a.EndsWith(".gib", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(a => a, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    allEntries.AddRange(BigArchiveTool.ReadEntries(arch));
                }
                catch { }
            }

            // Priority matches GameTextManager::init(): Data\generals.str first, then Data\*\generals.csf
            BigArchiveEntry strEntry = allEntries.FirstOrDefault(e =>
                e.InternalPath.Replace('/', '\\').Equals("Data\\generals.str", StringComparison.OrdinalIgnoreCase));
            if (strEntry != null)
            {
                byte[] bytes = BigArchiveTool.ReadEntryBytes(strEntry);
                return new LoadedModTextSource
                {
                    SourceDescription = Path.GetFileName(strEntry.ArchivePath) + " -> " + strEntry.InternalPath,
                    Format = "STR",
                    InternalArchivePath = strEntry.InternalPath.Replace('/', '\\'),
                    TargetPatchBigPath = GetPatchPath(outputDir, sortedArchives),
                    Entries = ParseStr(bytes)
                };
            }

            BigArchiveEntry csfEntry = allEntries.FirstOrDefault(e =>
                e.InternalPath.Replace('/', '\\').Equals("Data\\English\\generals.csf", StringComparison.OrdinalIgnoreCase))
                ?? allEntries.FirstOrDefault(e =>
                {
                    string norm = e.InternalPath.Replace('/', '\\');
                    return norm.StartsWith("Data\\", StringComparison.OrdinalIgnoreCase) &&
                           norm.EndsWith("\\generals.csf", StringComparison.OrdinalIgnoreCase);
                });

            if (csfEntry != null)
            {
                byte[] bytes = BigArchiveTool.ReadEntryBytes(csfEntry);
                uint lang;
                var parsedEntries = ParseCsf(bytes, out lang);
                return new LoadedModTextSource
                {
                    SourceDescription = Path.GetFileName(csfEntry.ArchivePath) + " -> " + csfEntry.InternalPath,
                    Format = "CSF",
                    InternalArchivePath = csfEntry.InternalPath.Replace('/', '\\'),
                    CsfLanguageId = lang,
                    TargetPatchBigPath = GetPatchPath(outputDir, sortedArchives),
                    Entries = parsedEntries
                };
            }

            throw new FileNotFoundException("在选定的 .big/.gib 中未找到 Data\\generals.str 或 generals.csf。");
        }
    }
}
