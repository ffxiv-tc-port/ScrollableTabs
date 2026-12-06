using System;
using Dalamud.Interface.Windowing;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.System.Input;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace ScrollableTabs;

public unsafe class Plugin : IDalamudPlugin
{
    // 🔴 屬性注入發生在建構子之前（Dalamud/IoC/Internal/ServiceContainer.cs CreateAsync：
    //    先 InjectProperties 再 ctor.Invoke），所以建構子裡直接讀這些欄位是安全的。
    [PluginService] internal static IDalamudPluginInterface DalamudPluginInterface { get; private set; } = null!;
    [PluginService] internal static IPluginLog DalamudPluginLog { get; private set; } = null!;
    [PluginService] internal static IFramework DalamudFramework { get; private set; } = null!;
    [PluginService] internal static IGameConfig DalamudGameConfig { get; private set; } = null!;
    [PluginService] internal static ICommandManager DalamudCommandManager { get; private set; } = null!;

    private PluginWindowSystem? _windowSystem;
    private ConfigWindow? _configWindow;

    public Plugin()
    {
        Services.Initialize(DalamudPluginInterface, DalamudPluginLog, DalamudFramework, DalamudGameConfig, DalamudCommandManager);

        _windowSystem = new PluginWindowSystem();
        _configWindow = new ConfigWindow();
        _windowSystem.AddWindow(_configWindow);

        Services.Framework.Update += OnFrameworkUpdate;
    }

    public void Dispose()
    {
        Services.Framework.Update -= OnFrameworkUpdate;

        if (_configWindow != null)
        {
            _windowSystem?.RemoveWindow(_configWindow);
            _configWindow.Dispose();
            _configWindow = null;
        }

        _windowSystem?.Dispose();
        _windowSystem = null;
    }

    private void OnFrameworkUpdate(IFramework framework)
    {
        var atkModule = RaptureAtkModule.Instance();
        if (atkModule == null || atkModule->UIScene != GameUIScene.GameMain)
            return;

        var hoveredUnitBase = atkModule->AtkCollisionManager.IntersectingAddon;
        if (hoveredUnitBase == null)
            return;

        var inputData = UIInputData.Instance();
        if (inputData == null)
            return;

        // 台服移植：上游讀 UIInputData.CurrentMouseDragButtons（[FieldOffset(0x9AC)]），
        // 我方 API13 釘住的 FFXIVClientStructs 沒有這個欄位。刻意「不」把上游 HEAD 的偏移抄過來
        // ——那份追的是比 7.20 更新的全球版客戶端，偏移錯了是靜默讀到鄰居欄位。
        // 改用同一顆結構裡已經存在、且語意等價的旗標：游標有任何鍵按住＝正在拖曳，不處理滾輪。
        if (inputData->CursorInputs.MouseButtonHeldFlags != MouseButtonFlags.None)
            return;

        var wheelState = inputData->CursorInputs.MouseWheel;
        if (wheelState == 0)
            return;

        if (!IsLoadedAndReady(atkModule, hoveredUnitBase))
            return;

        wheelState = Math.Clamp(wheelState, -1, 1);

        if (!Services.Config.Invert)
            wheelState = -wheelState;

        ScrollHandlers.Handle(hoveredUnitBase, wheelState);
    }

    // IntersectingAddon 是上一個 tick 留下的裸指標（插件 Update 在遊戲 tick 之前跑），視窗可能已在那之後釋放。
    // 解參考前先確認它仍在 AllLoadedUnitsList（只比指標值、不解參考），再判 IsReady。
    private static bool IsLoadedAndReady(RaptureAtkModule* atkModule, AtkUnitBase* unitBase)
    {
        var units = &atkModule->RaptureAtkUnitManager.AtkUnitManager.AllLoadedUnitsList;
        var entries = units->Entries;
        var count = Math.Min((int)units->Count, entries.Length);
        for (var i = 0; i < count; i++)
        {
            if (entries[i].Value == unitBase)
                return unitBase->IsReady;
        }

        return false;
    }

    public class PluginWindowSystem : WindowSystem, IDisposable
    {
        public PluginWindowSystem() : base("ScrollableTabs")
        {
            Services.PluginInterface.UiBuilder.Draw += Draw;
        }

        public void Dispose()
        {
            Services.PluginInterface.UiBuilder.Draw -= Draw;
            RemoveAllWindows();
        }
    }
}
