using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;

namespace ByeByeMercenary.Windows.Config;

/// <summary>
/// ブラックリスト管理と設定を行う設定ウィンドウ。
/// /bbm コマンドで開く。PF の追従とは独立して自由に移動できる。
/// </summary>
internal sealed class ConfigWindow : Window
{
    private readonly Configuration config;
    private readonly Filter filter;

    /// <summary>新規エントリ追加用のパターン入力バッファ。</summary>
    private string newEntryBuffer = string.Empty;

    /// <summary>新規エントリ追加時の「正規表現として扱う」フラグ。</summary>
    private bool newEntryIsRegex = false;

    /// <summary>
    /// ConfigWindow のインスタンスを生成する。
    /// </summary>
    /// <param name="config">プラグイン設定。</param>
    /// <param name="filter">フィルタインスタンス（キャッシュ無効化・不正チェックに使用）。</param>
    public ConfigWindow(Configuration config, Filter filter)
        : base("Bye Bye Mercenary Settings###ByeByeMercenaryConfig")
    {
        this.config = config;
        this.filter = filter;

        // ウィンドウサイズの制約を設定する
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(480, 360),
            MaximumSize = new Vector2(900, float.MaxValue)
        };
    }

    /// <summary>
    /// ウィンドウの中身を描画する。
    /// フィルタ ON/OFF、自動表示設定、ブラックリストテーブル、エントリ追加行を表示する。
    /// </summary>
    public override void Draw()
    {
        DrawFilterToggle();
        DrawShowWhenPfOpenToggle();
        DrawMainWindowSideSelector();

        ImGui.Separator();

        DrawAddEntryRow();
        DrawBlacklistTable();
    }

    /// <summary>フィルタ全体（プラグイン本体）の ON/OFF チェックボックスを描画する。</summary>
    private void DrawFilterToggle()
    {
        var filterEnabled = config.FilterEnabled;
        if (ImGui.Checkbox("Enable plugin", ref filterEnabled))
        {
            config.FilterEnabled = filterEnabled;
            config.Save();
        }
    }

    /// <summary>「PF を開いたときに自動表示する」チェックボックスを描画する。</summary>
    private void DrawShowWhenPfOpenToggle()
    {
        var showWhenPfOpen = config.ShowWhenPfOpen;
        if (ImGui.Checkbox("Show this window when Party Finder is open", ref showWhenPfOpen))
        {
            config.ShowWhenPfOpen = showWhenPfOpen;
            config.Save();
        }
    }

    /// <summary>
    /// メインウィンドウを PF の上に重ねる際の横方向揃え位置（左端／右端）を選ぶラジオボタンを描画する。
    /// </summary>
    private void DrawMainWindowSideSelector()
    {
        ImGui.TextUnformatted("Main window alignment (above Party Finder):");

        // ラジオボタンは int 参照で値を比較するため、enum を int 経由で扱う
        var alignment = (int)config.MainWindowAlignment;

        if (ImGui.RadioButton("Align to left edge", ref alignment, (int)MainWindowAlignment.Left))
        {
            config.MainWindowAlignment = MainWindowAlignment.Left;
            config.Save();
        }

        ImGui.SameLine();

        if (ImGui.RadioButton("Align to right edge", ref alignment, (int)MainWindowAlignment.Right))
        {
            config.MainWindowAlignment = MainWindowAlignment.Right;
            config.Save();
        }
    }

    /// <summary>
    /// ブラックリストのエントリ一覧テーブルを描画する。
    /// 各行に有効フラグ・パターン・正規表現フラグ・削除ボタンを表示する。
    /// </summary>
    private void DrawBlacklistTable()
    {
        var entries = config.BlacklistEntries;

        // エントリが空のときはメッセージを表示する
        if (entries.Count == 0)
        {
            ImGui.TextDisabled("No entries yet. Add a word or pattern to hide matching listings.");
            return;
        }

        // テーブルを描画する。スクロール領域の高さは 220px に固定する
        var tableFlags = ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInner | ImGuiTableFlags.ScrollY;
        using var table = ImRaii.Table("##bbm-blacklist", 4, tableFlags, new Vector2(0, 220));
        if (!table.Success)
            return;

        // 列ヘッダを設定する
        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn("Enabled", ImGuiTableColumnFlags.WidthFixed, 55f);
        ImGui.TableSetupColumn("Pattern", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("Regex", ImGuiTableColumnFlags.WidthFixed, 45f);
        ImGui.TableSetupColumn("##action", ImGuiTableColumnFlags.WidthFixed, 60f);
        ImGui.TableHeadersRow();

        // 削除対象のインデックスを収集する（ループ中に削除すると index がずれるため後でまとめて処理）
        var toRemove = new List<int>();

        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];

            // ImGui の ID スタックに行 index を積む（各行の Widget ID を一意にするため）
            using var id = ImRaii.PushId(i);

            ImGui.TableNextRow();

            // --- 有効フラグ列 ---
            ImGui.TableSetColumnIndex(0);
            var enabled = entry.Enabled;
            if (ImGui.Checkbox("##en", ref enabled))
            {
                entry.Enabled = enabled;
                config.Save();
                filter.InvalidateCache(entry);
            }

            // --- パターン列 ---
            ImGui.TableSetColumnIndex(1);
            var isInvalid = filter.IsEntryInvalid(entry);

            // 不正な正規表現のときはテキスト色を赤にする
            if (isInvalid)
                ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(1f, 0.3f, 0.3f, 1f));

            var pattern = entry.Pattern;
            ImGui.SetNextItemWidth(-1f);
            if (ImGui.InputText("##pat", ref pattern, 256))
            {
                entry.Pattern = pattern;
            }

            // 編集が確定したとき（フォーカスを外したとき）に保存してキャッシュを無効化する
            if (ImGui.IsItemDeactivatedAfterEdit())
            {
                config.Save();
                filter.InvalidateCache(entry);
            }

            if (isInvalid)
            {
                ImGui.PopStyleColor();

                // ホバー時にツールチップで不正であることを示す（FR-6.3）
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip("Invalid regular expression");
            }

            // --- 正規表現フラグ列 ---
            ImGui.TableSetColumnIndex(2);
            var isRegex = entry.IsRegex;
            if (ImGui.Checkbox("##rx", ref isRegex))
            {
                entry.IsRegex = isRegex;
                config.Save();
                filter.InvalidateCache(entry);
            }

            // --- 削除ボタン列（ゴミ箱アイコン） ---
            ImGui.TableSetColumnIndex(3);
            if (ImGuiComponents.IconButton(FontAwesomeIcon.TrashAlt))
            {
                toRemove.Add(i);
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Remove");
        }

        // ループ後にまとめて削除する（後ろから削除して index のずれを防ぐ）
        for (var i = toRemove.Count - 1; i >= 0; i--)
        {
            var idx = toRemove[i];
            var entry = entries[idx];
            filter.InvalidateCache(entry);
            entries.RemoveAt(idx);
        }

        if (toRemove.Count > 0)
            config.Save();
    }

    /// <summary>
    /// 新規エントリ追加行を描画する。
    /// パターン入力・正規表現フラグ・Add ボタンを横並びに表示する。
    /// </summary>
    private void DrawAddEntryRow()
    {
        ImGui.Spacing();

        // パターン入力フィールド（プレースホルダあり）
        ImGui.SetNextItemWidth(ImGui.GetContentRegionAvail().X - 120f);
        ImGui.InputTextWithHint("##new", "Enter text or regex pattern", ref newEntryBuffer, 256);

        ImGui.SameLine();

        // 正規表現フラグチェックボックス
        ImGui.Checkbox("Regex##newrx", ref newEntryIsRegex);

        ImGui.SameLine();

        // Add ボタン（パターンが空のときは無効化する）
        var canAdd = !string.IsNullOrWhiteSpace(newEntryBuffer);
        if (!canAdd)
            ImGui.BeginDisabled();

        if (ImGui.Button("Add"))
        {
            // 新規エントリをブラックリストに追加する（FR-2.1）
            config.BlacklistEntries.Add(new BlacklistEntry
            {
                Pattern = newEntryBuffer.Trim(),
                IsRegex = newEntryIsRegex,
                Enabled = true
            });
            config.Save();

            // 入力バッファをクリアする
            newEntryBuffer = string.Empty;
        }

        if (!canAdd)
            ImGui.EndDisabled();
    }
}
