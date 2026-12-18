using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using GeneralQoLModLauncher;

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
        }
        finally { Directory.Delete(root, true); }
        Console.WriteLine("Launcher tests passed.");
    }
}
