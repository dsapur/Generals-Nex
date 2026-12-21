using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using GeneralQoLModLauncher;

namespace GeneralQoLModLauncher { internal sealed class ModEntry { public string Name, Path, Source; } }
internal static class LauncherTests
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static void Reject(Action action, string message)
    {
        try { action(); } catch (Exception) { return; }
        throw new Exception(message);
    }

    private static ArrayList Parse(string json)
    {
        return new JavaScriptSerializer().Deserialize<ArrayList>(json);
    }

    private static void Main()
    {
        var translated = TranslatorService.ParseLlmResults(Parse("[{\"id\":1,\"text\":\"乙\"},{\"id\":0,\"text\":\"甲\"}]"), 2);
        Check(TranslatorService.ParseLlmContent("[{\"id\":0,\"text\":\"甲\"}]", 1)[0] == "甲", "JSON response parsing");
        Check(translated[0] == "甲" && translated[1] == "乙", "Reordered results must match IDs");
        Reject(() => TranslatorService.ParseLlmResults(Parse("[{\"id\":0,\"text\":\"甲\"},{\"id\":0,\"text\":\"乙\"}]"), 2), "Duplicate ID accepted");
        Reject(() => TranslatorService.ParseLlmResults(Parse("[\"甲\",\"乙\"]"), 2), "Unlabelled results accepted");
        Reject(() => TranslatorService.ParseLlmResults(Parse("[{\"id\":2,\"text\":\"甲\"}]"), 1), "Out-of-range ID accepted");
        Check(TranslatorService.NeedsTranslation("中文 The game will start in five minutes"), "Mixed English skipped");
        Check(!TranslatorService.NeedsTranslation("中国 USA"), "Short mixed name marked for translation");

        string root = Path.Combine(Path.GetTempPath(), "GeneralQoLTests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string mods = Path.Combine(root, "Mods");
            string rotr = Path.Combine(mods, "ROTR");
            string han = Path.Combine(mods, "hanpatch");
            Directory.CreateDirectory(rotr);
            Directory.CreateDirectory(han);
            File.WriteAllText(Path.Combine(rotr, "base.gib"), "base");
            File.WriteAllText(Path.Combine(rotr, "!!Rotr_Intrnl_INI.gib"), "old");
            File.WriteAllText(Path.Combine(rotr, "!!Rotr_Intrnl_Eng.gib"), "old");
            File.WriteAllText(Path.Combine(rotr, "shared.big"), "original");
            File.WriteAllText(Path.Combine(han, "shared.big"), "overlay");
            var selected = new List<ModEntry> { new ModEntry { Path = han }, new ModEntry { Path = rotr } };
            var merged = RotrHanpatchMerge.Prepare(mods, selected)[0].Path;
            Check(File.ReadAllText(Path.Combine(merged, "shared.big")) == "overlay", "Overlay priority");
            Check(File.ReadAllText(Path.Combine(rotr, "shared.big")) == "original", "Source preserved");
            Check(!File.Exists(Path.Combine(merged, "!!Rotr_Intrnl_INI.gib")), "Conflicting archive removed from cache");
            Check(File.Exists(Path.Combine(rotr, "!!Rotr_Intrnl_INI.gib")), "Original archive preserved");
            Check(RotrHanpatchMerge.Prepare(mods, selected)[0].Path == merged, "Cache reused");
            File.WriteAllText(Path.Combine(han, "new.txt"), "changed");
            Check(RotrHanpatchMerge.Prepare(mods, selected)[0].Path != merged, "Cache invalidated");
            string epa = Path.Combine(mods, "Pacific Alliance");
            Directory.CreateDirectory(epa);
            File.WriteAllText(Path.Combine(epa, "epa.big"), "epa");
            var epaMerged = RotrHanpatchMerge.Prepare(mods, new List<ModEntry> {
                new ModEntry { Path = rotr }, new ModEntry { Path = epa }
            })[0].Path;
            string epaArchive = Directory.GetFiles(epaMerged, "*EPA-epa.big.gib").Single();
            Check(File.ReadAllText(epaArchive) == "epa", "EPA archive present");
            Check(File.Exists(Path.Combine(rotr, "base.gib")), "EPA leaves base unchanged");
            string atp = Path.Combine(mods, "rotr atp");
            Directory.CreateDirectory(atp);
            BigArchiveTool.WriteSingleFileBig(Path.Combine(rotr, "!!Rotr_0_Chinese.gib"), @"Data\Generals.str",
                new UTF8Encoding(false).GetBytes("KEY:Same\r\n\"中文\"\r\nEND\r\nKEY:Changed\r\n\"旧中文\"\r\nEND\r\n"));
            BigArchiveTool.WriteSingleFileBig(Path.Combine(rotr, "!Rotr_English.gib"), @"Data\Generals.str",
                new UTF8Encoding(false).GetBytes("KEY:Same\r\n\"Hello\"\r\nEND\r\nKEY:Changed\r\n\"Old\"\r\nEND\r\n"));
            byte[] atpStr = Encoding.GetEncoding(1252).GetBytes("KEY:Same\r\n\"Hello\"\r\nEND\r\nKEY:Changed\r\n\"Caf\u00e9\"\r\nEND\r\n");
            BigArchiveTool.WriteSingleFileBig(Path.Combine(atp, "!!!!!!!!!!!!ATP_PR_Data_Test.big"), @"Data\Generals.str", atpStr);
            var atpMerged = RotrHanpatchMerge.Prepare(mods, new List<ModEntry> {
                new ModEntry { Path = rotr }, new ModEntry { Path = atp }
            })[0].Path;
            string atpOverlay = Directory.GetFiles(atpMerged, "*ROTR-ATP-Chinese.gib").Single();
            var atpEntry = BigArchiveTool.ReadEntries(atpOverlay).Single();
            string atpResult = Encoding.UTF8.GetString(BigArchiveTool.ReadEntryBytes(atpEntry));
            Check(atpResult.Contains("\"中文\""), "ATP keeps ROTR Chinese for unchanged key");
            Check(atpResult.Contains("\"Café\""), "ATP preserves Windows-1252 text for changed key");
            Check(!atpResult.Contains("\uFFFD"), "ATP must not corrupt non-UTF-8 characters");
            Check(RotrHanpatchMerge.Prepare(mods, new List<ModEntry> {
                new ModEntry { Path = rotr }, new ModEntry { Path = atp }
            })[0].Path == atpMerged, "ATP cache reused");
            string sw = Path.Combine(mods, "Shockwave");
            string swSub = Path.Combine(mods, "SW_Submod");
            Directory.CreateDirectory(sw);
            Directory.CreateDirectory(swSub);
            File.WriteAllText(Path.Combine(sw, "old_conflict.gib"), "conflict");
            File.WriteAllText(Path.Combine(sw, "keep.gib"), "keep");
            File.WriteAllText(Path.Combine(swSub, "patch.big"), "submod");
            File.WriteAllText(Path.Combine(mods, RotrHanpatchMerge.RulesFileName),
                "[{\"Name\":\"SW + Sub\",\"BaseFolder\":\"Shockwave\",\"SubmodFolder\":\"SW_Submod\",\"Mode\":\"promoteGib\",\"PromotePrefix\":\"SW-\",\"RemoveBaseFiles\":[\"old_conflict.gib\"]}]");
            var customMerged = RotrHanpatchMerge.Prepare(mods, new List<ModEntry> {
                new ModEntry { Path = sw }, new ModEntry { Path = swSub }
            })[0].Path;
            Check(!File.Exists(Path.Combine(customMerged, "old_conflict.gib")), "Custom rule removes conflicting base file");
            Check(File.Exists(Path.Combine(sw, "old_conflict.gib")), "Custom rule preserves source base file");
            Check(File.Exists(Path.Combine(customMerged, "keep.gib")), "Custom rule keeps non-conflicting base file");
            Check(Directory.GetFiles(customMerged, "*SW-patch.big.gib").Length == 1, "Custom rule promotes archive to .gib");
            Check(RotrHanpatchMerge.GetCacheSizeBytes(mods) > 0, "Cache size reported");
            Check(RotrHanpatchMerge.ClearCache(mods), "ClearCache removes cache directory");
            Check(RotrHanpatchMerge.GetCacheSizeBytes(mods) == 0, "Cache empty after ClearCache");
            // Standalone merged folder survives deleting the submod directory (hard-link mode).
            string exportedHard = RotrHanpatchMerge.ExportMergedFolder(mods, new List<ModEntry> {
                new ModEntry { Path = sw }, new ModEntry { Path = swSub }
            }, "SW_Standalone_Hard", false);
            string exportedCopy = RotrHanpatchMerge.ExportMergedFolder(mods, new List<ModEntry> {
                new ModEntry { Path = sw }, new ModEntry { Path = swSub }
            }, "SW_Standalone_Copy", true);
            Directory.Delete(swSub, true);
            Check(File.ReadAllText(Directory.GetFiles(exportedHard, "*SW-patch.big.gib").Single()) == "submod",
                "Hard-linked standalone folder survives deleting submod");
            Check(File.ReadAllText(Directory.GetFiles(exportedCopy, "*SW-patch.big.gib").Single()) == "submod",
                "Copied standalone folder survives deleting submod");
            Check(!File.Exists(Path.Combine(exportedHard, ".merge-complete")), "Standalone folder has no cache marker");
            string looseMod = Path.Combine(root, "LooseMod");
            Directory.CreateDirectory(Path.Combine(looseMod, "Data", "English"));
            var entries = new List<ModStringEntry> { new ModStringEntry { Label = "GUI:Test", Text = "Hello" } };
            string csf = Path.Combine(looseMod, "Data", "English", "generals.csf");
            byte[] versionZero = GameTextCodec.WriteCsf(entries, 0);
            Array.Clear(versionZero, 4, 4);
            File.WriteAllBytes(csf, versionZero);
            BigArchiveTool.WriteSingleFileBig(Path.Combine(looseMod, "assets.big"), "Data\\INI\\test.ini", Encoding.UTF8.GetBytes("test"));
            var looseSource = GameTextCodec.LoadFromModPath(looseMod);
            Check(looseSource.Format == "CSF" && looseSource.Entries[0].Text == "Hello", "Loose CSF with archives");
            Check(!string.IsNullOrEmpty(looseSource.TargetPatchBigPath) && looseSource.InternalArchivePath.EndsWith("generals.csf"), "Loose CSF patch target");
            Check(GameTextCodec.CsfPathForLanguage("chinese") == @"Data\chinese\generals.csf", "Chinese target");
            Check(GameTextCodec.CsfPathForLanguage("../bad") == @"Data\English\generals.csf", "Invalid language fallback");
            string cache = Path.Combine(root, "cache.json");
            var values = new Dictionary<string, string> { { "first", "甲" } };
            TranslatorService.SaveCache(cache, values);
            values["second"] = "乙";
            TranslatorService.SaveCache(cache, values);
            Check(TranslatorService.LoadCache(cache)["second"] == "乙", "Cache replacement");
            Reject(() => TranslatorService.SaveCache(root, values), "Save failures must be reported");
            BigArchiveTool.WriteSingleFileBig(Path.Combine(root, "!base.big"), "Data\\generals.str", Encoding.UTF8.GetBytes("BIG\n\"big\"\nEND\n"));
            BigArchiveTool.WriteSingleFileBig(Path.Combine(root, "!source.gib"), "Data\\Generals.str", Encoding.UTF8.GetBytes("GIB\n\"gib\"\nEND\n"));
            var source = GameTextCodec.LoadFromModPath(root);
            Check(source.TargetPatchBigPath.EndsWith(".gib") && source.Entries[0].Label == "GIB", "GIB priority");
            Check(source.InternalArchivePath == "Data\\Generals.str", "Original path preserved");
            BigArchiveTool.WriteSingleFileBig(source.TargetPatchBigPath, source.InternalArchivePath, Encoding.UTF8.GetBytes("PATCH\n\"patch\"\nEND\n"));
            Check(GameTextCodec.LoadFromModPath(root).Entries[0].Label == "GIB", "Patch excluded from source");
            string looseStrMod = Path.Combine(root, "LooseStrMod");
            string looseStrDir = Path.Combine(looseStrMod, "Data");
            Directory.CreateDirectory(looseStrDir);
            string looseStrPath = Path.Combine(looseStrDir, "generals.str");
            File.WriteAllText(looseStrPath, "GUI:Play\r\n\"Play\"\r\nEND\r\n", new UTF8Encoding(false));
            var strSource = GameTextCodec.LoadFromModPath(looseStrMod);
            Check(!string.IsNullOrEmpty(strSource.BackupOriginalPath) && strSource.DirectOutputPath == looseStrPath, "Loose STR backup target");
            GameTextCodec.ApplyLooseStrPatch(strSource.DirectOutputPath, strSource.BackupOriginalPath,
                new UTF8Encoding(false).GetBytes("GUI:Play\r\n\"开始\"\r\nEND\r\n"));
            Check(File.Exists(strSource.BackupOriginalPath), "Loose STR backup created");
            Check(File.ReadAllText(looseStrPath, Encoding.UTF8).Contains("\"开始\""), "Loose STR patched in place");
            // Re-applying must preserve the original backup.
            GameTextCodec.ApplyLooseStrPatch(strSource.DirectOutputPath, strSource.BackupOriginalPath,
                new UTF8Encoding(false).GetBytes("GUI:Play\r\n\"开始游戏\"\r\nEND\r\n"));
            Check(GameTextCodec.LoadFromModPath(looseStrMod).Entries[0].Text == "Play", "Loose STR reload reads original backup");
            Check(GameTextCodec.RestoreLooseStrPatch(strSource.DirectOutputPath, strSource.BackupOriginalPath), "Loose STR restore succeeds");
            Check(!File.Exists(strSource.BackupOriginalPath) && File.ReadAllText(looseStrPath, Encoding.UTF8).Contains("\"Play\""), "Loose STR restored to original");
            // Ensure patch filename always gets more leading '!' than any source archive (e.g. ROTR-ATP 40x '!').
            string highBangMod = Path.Combine(root, "HighBangMod");
            Directory.CreateDirectory(highBangMod);
            string fortyBangs = new string('!', 40) + "ROTR-ATP-Chinese.gib";
            BigArchiveTool.WriteSingleFileBig(Path.Combine(highBangMod, fortyBangs), "Data\\Generals.str",
                Encoding.UTF8.GetBytes("KEY:New\n\"English\"\nEND\n"));
            var highBangSource = GameTextCodec.LoadFromModPath(highBangMod);
            string patchFileName = Path.GetFileName(highBangSource.TargetPatchBigPath);
            Check(patchFileName == new string('!', 41) + "Z_ChinesePatch.gib", "Patch must outrank 40-bang archive: " + patchFileName);
            Check(GameTextCodec.IsChinesePatch(highBangSource.TargetPatchBigPath), "High-bang patch recognized as Chinese patch");
            BigArchiveTool.WriteSingleFileBig(highBangSource.TargetPatchBigPath, highBangSource.InternalArchivePath,
                Encoding.UTF8.GetBytes("KEY:New\n\"中文\"\nEND\n"));
            Check(GameTextCodec.LoadFromModPath(highBangMod).Entries[0].Text == "English", "High-bang patch excluded from source scan");
            Check(GameTextCodec.FindExistingChinesePatches(highBangMod).Length == 1, "FindExistingChinesePatches locates high-bang patch");
        }
        finally { Directory.Delete(root, true); }
        Console.WriteLine("Launcher tests passed.");
    }
}
