using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Dalamud.Utility;

namespace ScrollableTabs;

public partial class PluginConfig
{
    [JsonIgnore]
    public const int CURRENT_CONFIG_VERSION = 1;

    [JsonIgnore]
    public int LastSavedConfigHash { get; set; }

    [JsonIgnore]
    public static JsonSerializerOptions? SerializerOptions { get; private set; }

    public static PluginConfig Load()
    {
        SerializerOptions = new JsonSerializerOptions()
        {
            IncludeFields = true,
            WriteIndented = true,
        };

        var path = Services.PluginInterface.ConfigFile.FullName;
        if (!File.Exists(path))
            return new();

        string problem;
        try
        {
            var json = File.ReadAllText(path);
            if (json.AsSpan().Trim(" \t\r\n\0").IsEmpty)
                problem = "內容是空的";
            else if (JsonNode.Parse(json) is not JsonObject config)
                problem = "內容不是 JSON 物件";
            else if (config.Deserialize<PluginConfig>(SerializerOptions) is { } loaded)
                return loaded;
            else
                problem = "解析結果是 null";
        }
        catch (Exception e)
        {
            problem = $"{e.GetType().Name}: {e.Message}";
        }

        BackupUnreadable(path, problem);
        return new();
    }

    private static bool backupOwed;

    // 讀壞時選 B（docs/architecture/templates/config-load-safety.md）：原檔逐位元組備份成 <檔名>.bad-<時間>，
    // 同內容只留一份、既有備份不覆寫（CreateNew）；這次用預設值，之後勾任何選項會整份覆寫原檔。永不擲例外；沒備份成就記在 backupOwed，由 Save 補。
    private static void BackupUnreadable(string path, string reason)
    {
        var name = Path.GetFileName(path);
        backupOwed = false;
        try
        {
            var original = File.ReadAllBytes(path);
            var dir = Path.GetDirectoryName(Path.GetFullPath(path))!;
            foreach (var old in new DirectoryInfo(dir).EnumerateFiles(name + ".bad-*"))
            {
                if (old.Length == original.Length && File.ReadAllBytes(old.FullName).AsSpan().SequenceEqual(original))
                {
                    Services.PluginLog.Warning($"[設定] {name} 讀不懂（{reason}），這次全部設定使用預設值；相同內容已備份過（{old.Name}），不再另存。之後改任何設定都會用目前的值整份覆寫 {name}。");
                    return;
                }
            }

            var backup = Path.Combine(dir, $"{name}.bad-{DateTime.Now:yyyyMMdd-HHmmss-fff}");
            using (var fs = new FileStream(backup, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                fs.Write(original);
            Services.PluginLog.Warning($"[設定] {name} 讀不懂（{reason}），這次全部設定使用預設值；原檔已備份為 {Path.GetFileName(backup)}。之後改任何設定都會用目前的值整份覆寫 {name}。");
        }
        catch (Exception e)
        {
            Services.PluginLog.Warning($"[設定] {name} 讀不懂（{reason}），這次全部設定使用預設值；備份原檔失敗（{e.GetType().Name}: {e.Message}）。存檔前會再試一次，備份不成就不覆寫 {name}。");
            backupOwed = true;
        }
    }

    public void Save()
    {
        try
        {
            var serialized = JsonSerializer.Serialize(this, SerializerOptions);
            var hash = StringComparer.Ordinal.GetHashCode(serialized);

            if (LastSavedConfigHash != hash)
            {
                var path = Services.PluginInterface.ConfigFile.FullName;
                if (backupOwed && File.Exists(path))
                {
                    BackupUnreadable(path, "存檔前補備份");
                    if (backupOwed)
                        throw new IOException("原檔還沒能備份，這次不覆寫");
                }

                FilesystemUtil.WriteAllTextSafe(path, serialized);
                LastSavedConfigHash = hash;
                Services.PluginLog.Information("Configuration saved.");
            }
        }
        catch (Exception e)
        {
            Services.PluginLog.Error(e, "Error saving config");
        }
    }
}

public partial class PluginConfig
{
    public int Version { get; set; } = CURRENT_CONFIG_VERSION;

    public bool Invert = false;

    // 台服移植：上游的 SuppressQuickPanelSounds 需要對遊戲程式碼做記憶體修補，整段功能已移除。

    // 🔴 台服未驗證：這一項控制的是「寫死的 addon 命令碼」路徑（HandleCommand 0x407、0x40B）。
    //    命令碼在台服對不對離線證明不了，猜錯的失敗形式是「送出別的指令」而不是報錯 ⇒ 預設關。
    //    實機確認過之後可以自行打開，或改成預設開。
    //    （上游另一條用命令碼 22 的「物品欄↔關鍵物品」互切已整條移除，見 ScrollHandlers。）
    public bool AllowUnverifiedMJIFavoritesSwitch = false;

    public bool HandleAetherCurrent = true;
    public bool HandleArmouryBoard = true;
    public bool HandleAOZNotebook = true;
    public bool HandleCharacter = true;
    public bool HandleCharacterClass = true;
    public bool HandleCharacterRepute = true;
    public bool HandleInventoryBuddy = true;
    public bool HandleBuddy = true;
    public bool HandleCurrency = true;

    // 台服移植：HandleGlassSelect（臉部配件）已移除——我方 CS 沒有 AddonGlassSelect 結構。

    public bool HandleOrnamentNoteBook = true;
    public bool HandleFieldRecord = true;
    public bool HandleFishGuide = true;
    public bool HandleMiragePrismPrismBox = true;
    public bool HandleGoldSaucerCardList = true;
    public bool HandleGoldSaucerCardDeckEdit = true;
    public bool HandleLovmPaletteEdit = true;
    public bool HandleInventory = true;
    public bool HandleMJIMinionNoteBook = true;
    public bool HandleMinionNoteBook = true;
    public bool HandleMountNoteBook = true;
    public bool HandleRetainer = true;
    public bool HandleFateProgress = true;
    public bool HandleAdventureNoteBook = true;
}
