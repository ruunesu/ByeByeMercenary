using System;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Game.NativeWrapper;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;

namespace ByeByeMercenary.Windows.Main;

/// <summary>
/// PF（LookingForGroup）に追従して自動表示される小型ウィンドウ。
/// フィルタの ON/OFF チェックと設定ウィンドウを開くボタンを持つ。
/// PF 追従中は NoMove フラグで移動不可にする。
/// </summary>
internal sealed class MainWindow : Window
{
    private readonly Configuration config;
    private readonly IGameGui gameGui;
    private readonly Action openConfigWindow;

    /// <summary>
    /// MainWindow のインスタンスを生成する。
    /// </summary>
    /// <param name="config">プラグイン設定。</param>
    /// <param name="gameGui">ゲーム GUI サービス（PF アドオンのアドレス取得に使用）。</param>
    /// <param name="openConfigWindow">設定ウィンドウを開くアクション。</param>
    public MainWindow(Configuration config, IGameGui gameGui, Action openConfigWindow)
        : base(
            "Bye Bye Mercenary##ByeByeMercenaryMain",
            ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoTitleBar)
    {
        this.config = config;
        this.gameGui = gameGui;
        this.openConfigWindow = openConfigWindow;

        // 初期状態では非表示（PF を開いたときに自動表示される）
        IsOpen = false;
    }

    /// <summary>
    /// Draw() の前に呼ばれる。PF アドオンの座標を読み取ってウィンドウ位置を追従させる。
    /// アドオンが存在するときのみ NoMove を適用する。
    /// </summary>
    public override void PreDraw()
    {
        // PF アドオンのラッパーを取得する（CLAUDE.md §4.2）
        var addon = gameGui.GetAddonByName("LookingForGroup");

        // アドオンが存在しないか未初期化の場合は追従処理をスキップし、NoMove を外して
        // ウィンドウが移動不可のまま残らないようにする
        if (addon.IsNull || !addon.IsReady)
        {
            Flags &= ~ImGuiWindowFlags.NoMove;
            return;
        }

        // PF ウィンドウの座標とスケール済み幅を取得する
        var x = (float)addon.X;
        var y = (float)addon.Y;
        var scaledWidth = (float)addon.ScaledWidth;

        // PF の真上に重ねて配置する。設定に応じて PF の左端または右端に揃える。
        // pivot は SetNextWindowPos に対し、どの角を pos に合わせるかを指定する：
        // (0, 1) ならウィンドウの左下が pos、(1, 1) なら右下が pos に揃う。
        // どちらの場合も自ウィンドウの下辺が PF の上辺と一致するため、PF のすぐ上に貼り付く。
        Vector2 pos;
        Vector2 pivot;
        if (config.MainWindowAlignment == MainWindowAlignment.Right)
        {
            // PF の右端に揃える（自ウィンドウの右下が PF の右上に張り付く）
            pos = new Vector2(x + scaledWidth, y);
            pivot = new Vector2(1f, 1f);
        }
        else
        {
            // PF の左端に揃える（自ウィンドウの左下が PF の左上に張り付く）
            pos = new Vector2(x, y);
            pivot = new Vector2(0f, 1f);
        }
        ImGui.SetNextWindowPos(pos, ImGuiCond.Always, pivot);

        // PF 追従中はウィンドウを移動不可にする
        Flags |= ImGuiWindowFlags.NoMove;
    }

    /// <summary>
    /// ウィンドウの中身を描画する。
    /// フィルタの ON/OFF チェックボックスと、設定ウィンドウを開く歯車アイコンボタンを横並びで表示する。
    /// </summary>
    public override void Draw()
    {
        // フィルタ ON/OFF チェックボックス
        var filterEnabled = config.FilterEnabled;
        if (ImGui.Checkbox("Enable ByeByeMerc", ref filterEnabled))
        {
            config.FilterEnabled = filterEnabled;
            config.Save();
        }

        // 同じ行に歯車アイコンボタンを並べる
        ImGui.SameLine();

        // 設定ウィンドウを開く歯車アイコンボタン
        if (ImGuiComponents.IconButton(FontAwesomeIcon.Cog))
        {
            openConfigWindow();
        }

        // ホバー時のツールチップで用途を示す
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Open settings");
    }
}
