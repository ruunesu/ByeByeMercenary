using Dalamud.Game.Addon.Lifecycle;
using Dalamud.Game.Addon.Lifecycle.AddonArgTypes;
using Dalamud.Game.Command;
using Dalamud.IoC;
using Dalamud.Plugin;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using ByeByeMercenary.Windows.Main;
using ByeByeMercenary.Windows.Config;

namespace ByeByeMercenary;

/// <summary>
/// プラグインのエントリポイント。
/// サービス注入・初期化・イベント登録・Dispose を担当する。
/// </summary>
public sealed class Plugin : IDalamudPlugin
{
    // --- Dalamud サービス（CLAUDE.md §4.3 の 6 種のみ） ---

    /// <summary>プラグインインターフェース。設定の読み書きと UiBuilder イベントに使用する。</summary>
    [PluginService] internal static IDalamudPluginInterface PluginInterface { get; private set; } = null!;

    /// <summary>パーティ募集 GUI サービス。ReceiveListing による募集フィルタに使用する。</summary>
    [PluginService] internal static IPartyFinderGui PartyFinderGui { get; private set; } = null!;

    /// <summary>アドオンライフサイクルサービス。PF アドオンの開閉検知に使用する。</summary>
    [PluginService] internal static IAddonLifecycle AddonLifecycle { get; private set; } = null!;

    /// <summary>ゲーム GUI サービス。PF アドオンのアドレス取得（座標追従）に使用する。</summary>
    [PluginService] internal static IGameGui GameGui { get; private set; } = null!;

    /// <summary>コマンド管理サービス。/bbm コマンド登録に使用する。</summary>
    [PluginService] internal static ICommandManager CommandManager { get; private set; } = null!;

    /// <summary>ログサービス。</summary>
    [PluginService] internal static IPluginLog Log { get; private set; } = null!;

    // --- プラグイン構成要素 ---

    /// <summary>プラグイン設定。</summary>
    public Configuration Configuration { get; init; }

    /// <summary>ウィンドウシステム。全ウィンドウの描画を管理する。</summary>
    public readonly WindowSystem WindowSystem = new("ByeByeMercenary");

    /// <summary>フィルタ。ReceiveListing 購読とブラックリスト照合を担当する。</summary>
    private readonly Filter filter;

    /// <summary>PF 追従の小型メインウィンドウ。</summary>
    private readonly MainWindow mainWindow;

    /// <summary>設定・ブラックリスト管理ウィンドウ。</summary>
    private readonly ConfigWindow configWindow;

    /// <summary>コマンド登録・ハンドラ管理。</summary>
    private readonly Commands commands;

    /// <summary>
    /// PF が開かれたときのハンドラデリゲート。
    /// Unregister 時に参照同一性が必要なためフィールドとして保持する。
    /// </summary>
    private readonly IAddonLifecycle.AddonEventDelegate onPfOpen;

    /// <summary>
    /// PF が閉じられたときのハンドラデリゲート。
    /// Unregister 時に参照同一性が必要なためフィールドとして保持する。
    /// </summary>
    private readonly IAddonLifecycle.AddonEventDelegate onPfClose;

    /// <summary>
    /// Plugin のインスタンスを生成し、全コンポーネントを初期化する。
    /// </summary>
    public Plugin()
    {
        // 設定を読み込む。存在しない場合は既定値で初期化する（FR-4.2）
        Configuration = PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();

        // フィルタを初期化する（ReceiveListing 購読はここで開始される）
        filter = new Filter(Configuration, PartyFinderGui, Log);

        // ウィンドウを初期化する
        configWindow = new ConfigWindow(Configuration, filter);
        mainWindow = new MainWindow(Configuration, GameGui, ToggleConfigUi);

        // ウィンドウシステムに登録する
        WindowSystem.AddWindow(configWindow);
        WindowSystem.AddWindow(mainWindow);

        // コマンドを初期化する（/bbm 登録はここで行われる）
        commands = new Commands(CommandManager, Configuration, Log, ToggleConfigUi);

        // アドオンライフサイクルリスナーをデリゲートフィールドとして保持する（Unregister のため）
        onPfOpen = OnPartyFinderOpen;
        onPfClose = OnPartyFinderClose;

        // PF アドオンの開閉を検知するリスナーを登録する（CLAUDE.md §4.2）
        AddonLifecycle.RegisterListener(AddonEvent.PostSetup, "LookingForGroup", onPfOpen);
        AddonLifecycle.RegisterListener(AddonEvent.PreFinalize, "LookingForGroup", onPfClose);

        // UiBuilder イベントを登録する
        PluginInterface.UiBuilder.Draw += WindowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi += ToggleConfigUi;
        PluginInterface.UiBuilder.OpenConfigUi += ToggleConfigUi;

        Log.Information("Bye Bye Mercenary loaded.");
    }

    /// <summary>
    /// プラグイン破棄時に全リソースを解放する。
    /// すべてのイベント購読・リスナー・コマンド登録を対称に解除する（NFR-3）。
    /// </summary>
    public void Dispose()
    {
        // UiBuilder イベントを解除する
        PluginInterface.UiBuilder.Draw -= WindowSystem.Draw;
        PluginInterface.UiBuilder.OpenMainUi -= ToggleConfigUi;
        PluginInterface.UiBuilder.OpenConfigUi -= ToggleConfigUi;

        // アドオンライフサイクルリスナーを解除する
        AddonLifecycle.UnregisterListener(AddonEvent.PostSetup, "LookingForGroup", onPfOpen);
        AddonLifecycle.UnregisterListener(AddonEvent.PreFinalize, "LookingForGroup", onPfClose);

        // コマンドを解除する
        commands.Dispose();

        // フィルタを破棄する（ReceiveListing 購読解除はここで行われる）
        filter.Dispose();

        // ウィンドウシステムからすべてのウィンドウを削除する
        WindowSystem.RemoveAllWindows();
    }

    /// <summary>
    /// PF が開かれたときのハンドラ。
    /// ShowWhenPfOpen が true のとき MainWindow を表示する（FR-1.1 / FR-1.5）。
    /// </summary>
    /// <param name="type">アドオンイベント種別。</param>
    /// <param name="args">アドオンイベント引数。</param>
    private void OnPartyFinderOpen(AddonEvent type, AddonArgs args)
    {
        if (Configuration.ShowWhenPfOpen)
            mainWindow.IsOpen = true;
    }

    /// <summary>
    /// PF が閉じられたときのハンドラ。
    /// MainWindow を非表示にする（FR-1.1）。
    /// </summary>
    /// <param name="type">アドオンイベント種別。</param>
    /// <param name="args">アドオンイベント引数。</param>
    private void OnPartyFinderClose(AddonEvent type, AddonArgs args)
    {
        mainWindow.IsOpen = false;
    }

    /// <summary>
    /// 設定ウィンドウの表示/非表示をトグルする。
    /// /bbm コマンドおよび UiBuilder のボタンから呼ばれる。
    /// </summary>
    public void ToggleConfigUi() => configWindow.Toggle();
}
