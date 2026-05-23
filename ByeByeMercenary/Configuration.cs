using System;
using System.Collections.Generic;
using Dalamud.Configuration;

namespace ByeByeMercenary;

/// <summary>
/// PF（LookingForGroup）の上に重ねて表示するメインウィンドウの横方向の揃え位置。
/// PF の上に置いたうえで、PF の左端／右端のどちらに揃えるかを選ぶ。
/// </summary>
public enum MainWindowAlignment
{
    /// <summary>PF の左端に揃えて配置する（PF の真上、左寄せ）。</summary>
    Left = 0,

    /// <summary>PF の右端に揃えて配置する（PF の真上、右寄せ）。</summary>
    Right = 1
}

/// <summary>
/// プラグイン全体の設定。Dalamud の設定ストレージに保存される。
/// </summary>
[Serializable]
public class Configuration : IPluginConfiguration
{
    /// <summary>設定スキーマのバージョン。将来のマイグレーションに使用する。</summary>
    public int Version { get; set; } = 1;

    /// <summary>フィルタ全体の ON/OFF。true のときブラックリストに基づく非表示が有効になる。</summary>
    public bool FilterEnabled { get; set; } = true;

    /// <summary>PF を開いたときにウィンドウを自動表示するか。既定は true。</summary>
    public bool ShowWhenPfOpen { get; set; } = true;

    /// <summary>メインウィンドウを PF の上に重ねる際、横方向にどちら端へ揃えるか。既定は左端。</summary>
    public MainWindowAlignment MainWindowAlignment { get; set; } = MainWindowAlignment.Left;

    /// <summary>ブラックリストのエントリ一覧。</summary>
    public List<BlacklistEntry> BlacklistEntries { get; set; } = new();

    /// <summary>
    /// 現在の設定を Dalamud のプラグイン設定ストレージに保存する。
    /// </summary>
    public void Save()
    {
        Plugin.PluginInterface.SavePluginConfig(this);
    }
}

/// <summary>
/// ブラックリストの 1 エントリを表すクラス。
/// パターン文字列・正規表現フラグ・有効フラグを持つ。
/// 参照型クラスとして定義し、UI とフィルタが同一インスタンスを参照できるようにする。
/// </summary>
[Serializable]
public class BlacklistEntry
{
    /// <summary>マッチ対象のパターン文字列。通常文字列または正規表現。</summary>
    public string Pattern { get; set; } = string.Empty;

    /// <summary>true のとき、パターンを正規表現として解釈する。</summary>
    public bool IsRegex { get; set; } = false;

    /// <summary>false のとき、このエントリはフィルタ判定から除外される（削除せず一時無効化）。</summary>
    public bool Enabled { get; set; } = true;
}
