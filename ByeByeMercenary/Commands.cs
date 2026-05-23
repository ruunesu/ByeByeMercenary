using System;
using Dalamud.Game.Command;
using Dalamud.Plugin.Services;

namespace ByeByeMercenary;

/// <summary>
/// /bbm コマンドの登録とハンドラを管理するクラス。
/// </summary>
internal sealed class Commands : IDisposable
{
    /// <summary>/bbm コマンド文字列。</summary>
    private const string CommandName = "/bbm";

    private readonly ICommandManager commandManager;
    private readonly Configuration config;
    private readonly IPluginLog log;
    private readonly Action openConfigWindow;

    /// <summary>
    /// Commands のインスタンスを生成し、/bbm コマンドを登録する。
    /// </summary>
    /// <param name="commandManager">コマンド管理サービス。</param>
    /// <param name="config">プラグイン設定。</param>
    /// <param name="log">ログサービス。</param>
    /// <param name="openConfigWindow">設定ウィンドウを開くアクション。</param>
    public Commands(ICommandManager commandManager, Configuration config, IPluginLog log, Action openConfigWindow)
    {
        this.commandManager = commandManager;
        this.config = config;
        this.log = log;
        this.openConfigWindow = openConfigWindow;

        // /bbm コマンドを登録する（NFR-3: Dispose で解除する）
        commandManager.AddHandler(CommandName, new CommandInfo(OnCommand)
        {
            HelpMessage = "Open Bye Bye Mercenary settings. Use '/bbm on' or '/bbm off' to toggle filtering."
        });
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        // 必ずコマンドを解除する（NFR-3）
        commandManager.RemoveHandler(CommandName);
    }

    /// <summary>
    /// /bbm コマンドのハンドラ。引数に応じて動作を分岐する。
    /// </summary>
    /// <param name="command">コマンド文字列（"/bbm"）。</param>
    /// <param name="args">コマンド引数。</param>
    private void OnCommand(string command, string args)
    {
        var trimmed = args.Trim();

        if (trimmed.Length == 0)
        {
            // 引数なし → 設定ウィンドウをトグル（FR-5.1）
            openConfigWindow();
            return;
        }

        // 大文字小文字を無視して比較する
        if (trimmed.Equals("on", StringComparison.OrdinalIgnoreCase))
        {
            // フィルタを有効化（FR-5.2）
            config.FilterEnabled = true;
            config.Save();
            log.Information("Bye Bye Mercenary: filter enabled.");
        }
        else if (trimmed.Equals("off", StringComparison.OrdinalIgnoreCase))
        {
            // フィルタを無効化（FR-5.2）
            config.FilterEnabled = false;
            config.Save();
            log.Information("Bye Bye Mercenary: filter disabled.");
        }
        else
        {
            // 不明な引数
            log.Information("Bye Bye Mercenary: unknown argument. Usage: /bbm [on|off]");
        }
    }
}
