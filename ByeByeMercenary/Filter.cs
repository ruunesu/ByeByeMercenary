using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Dalamud.Game.Gui.PartyFinder.Types;
using Dalamud.Plugin.Services;

namespace ByeByeMercenary;

/// <summary>
/// <see cref="IPartyFinderGui.ReceiveListing"/> を購読し、
/// ブラックリストに基づいて募集コメントを照合するフィルタクラス。
/// </summary>
internal sealed class Filter : IDisposable
{
    /// <summary>正規表現のタイムアウト。暴走（catastrophic backtracking）を防ぐ。</summary>
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(250);

    /// <summary>正規表現コンパイルオプション。大文字小文字を区別しない。</summary>
    private const RegexOptions CompiledRegexOptions =
        RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

    private readonly Configuration config;
    private readonly IPartyFinderGui partyFinderGui;
    private readonly IPluginLog log;

    /// <summary>
    /// 正規表現のコンパイル結果キャッシュ。
    /// キー: <see cref="BlacklistEntry"/> のインスタンス（参照同一性）。
    /// </summary>
    private readonly Dictionary<BlacklistEntry, CachedRegex> regexCache = new();

    /// <summary>
    /// コンパイルに失敗した不正な正規表現エントリの集合。
    /// UI での視覚フィードバックに使用する。
    /// </summary>
    private readonly HashSet<BlacklistEntry> invalidEntries = new();

    /// <summary>
    /// Filter のインスタンスを生成し、<see cref="IPartyFinderGui.ReceiveListing"/> を購読する。
    /// </summary>
    /// <param name="config">プラグイン設定。</param>
    /// <param name="partyFinderGui">パーティ募集 GUI サービス。</param>
    /// <param name="log">ログサービス。</param>
    public Filter(Configuration config, IPartyFinderGui partyFinderGui, IPluginLog log)
    {
        this.config = config;
        this.partyFinderGui = partyFinderGui;
        this.log = log;

        // ReceiveListing イベントを購読する
        this.partyFinderGui.ReceiveListing += OnReceiveListing;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        // 必ず購読解除する（NFR-3）
        partyFinderGui.ReceiveListing -= OnReceiveListing;
    }

    /// <summary>
    /// 指定エントリが不正な正規表現かどうかを返す。
    /// UI での視覚フィードバックに使用する。
    /// </summary>
    /// <param name="entry">確認するエントリ。</param>
    /// <returns>不正な正規表現の場合 true。</returns>
    public bool IsEntryInvalid(BlacklistEntry entry)
    {
        return invalidEntries.Contains(entry);
    }

    /// <summary>
    /// 指定エントリのキャッシュと不正フラグを削除する。
    /// UI でパターンや IsRegex フラグを編集した後に呼ぶ。
    /// </summary>
    /// <param name="entry">キャッシュを無効化するエントリ。</param>
    public void InvalidateCache(BlacklistEntry entry)
    {
        regexCache.Remove(entry);
        invalidEntries.Remove(entry);
    }

    /// <summary>
    /// PF が各募集を読み込むたびに発火するハンドラ。
    /// CLAUDE.md §4.1 に従い、既存の可視状態と AND を取って「隠す方向」にのみ作用する。
    /// </summary>
    /// <param name="listing">パーティ募集の情報。</param>
    /// <param name="args">イベント引数。<see cref="IPartyFinderListingEventArgs.Visible"/> で表示/非表示を制御する。</param>
    private void OnReceiveListing(IPartyFinderListing listing, IPartyFinderListingEventArgs args)
    {
        // フィルタが OFF のときは何もしない（既存の可視状態を変えない）
        if (!config.FilterEnabled)
            return;

        var comment = listing.Description.TextValue;

        // FR-3.6: 募集コメントが空のときはマッチ判定をスキップして表示する
        if (string.IsNullOrEmpty(comment))
            return;

        // FR-3.7: 他プラグインの判定を尊重し、AND で合成する
        args.Visible = args.Visible && IsListingVisible(comment);
    }

    /// <summary>
    /// 募集コメントがブラックリストのいずれにもマッチしなければ true を返す。
    /// マッチしたエントリがあれば false を返す（非表示にする）。
    /// ホットパスのためアロケーションを抑える。
    /// </summary>
    /// <param name="comment">照合する募集コメント。</param>
    /// <returns>表示する場合 true、非表示にする場合 false。</returns>
    private bool IsListingVisible(string comment)
    {
        var entries = config.BlacklistEntries;
        // foreach + 直接アクセスでアロケーションを抑える
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];

            // 無効なエントリ、または空パターンはスキップ
            if (!entry.Enabled || string.IsNullOrEmpty(entry.Pattern))
                continue;

            if (entry.IsRegex)
            {
                // 正規表現モード
                var regex = GetOrCompileRegex(entry);
                if (regex == null)
                    continue; // 不正な正規表現はマッチ失敗扱い

                try
                {
                    if (regex.IsMatch(comment))
                        return false; // マッチ → 非表示
                }
                catch (RegexMatchTimeoutException)
                {
                    // タイムアウトは非マッチ扱いとしてログに記録する（FR-6.5）
                    log.Verbose($"[ByeByeMercenary] Regex match timed out for pattern: {entry.Pattern}");
                }
                catch (Exception ex)
                {
                    // その他の例外も安全に処理する（NFR-2）
                    log.Error(ex, $"[ByeByeMercenary] Unexpected error during regex match for pattern: {entry.Pattern}");
                    invalidEntries.Add(entry);
                }
            }
            else
            {
                // 通常文字列モード: 大文字小文字を区別しない部分一致（FR-6.2 / FR-6.4）
                if (comment.IndexOf(entry.Pattern, StringComparison.OrdinalIgnoreCase) >= 0)
                    return false; // マッチ → 非表示
            }
        }

        // どのエントリにもマッチしなかった → 表示
        return true;
    }

    /// <summary>
    /// 指定エントリの正規表現をキャッシュから取得する。
    /// キャッシュミスまたはパターン変化時は再コンパイルする。
    /// コンパイルに失敗した場合は null を返し、エントリを invalidEntries に登録する。
    /// </summary>
    /// <param name="entry">正規表現を取得するエントリ。</param>
    /// <returns>コンパイル済み <see cref="Regex"/>。不正な場合は null。</returns>
    private Regex? GetOrCompileRegex(BlacklistEntry entry)
    {
        // キャッシュヒット かつ パターン不変の場合はキャッシュを返す
        if (regexCache.TryGetValue(entry, out var cached) && cached.Pattern == entry.Pattern)
            return cached.Regex;

        // キャッシュミスまたはパターン変化 → 再コンパイル
        var newCached = new CachedRegex { Pattern = entry.Pattern };

        try
        {
            newCached.Regex = new Regex(entry.Pattern, CompiledRegexOptions, RegexTimeout);
            // コンパイル成功 → 不正リストから除去
            invalidEntries.Remove(entry);
        }
        catch (ArgumentException ex)
        {
            // 不正な正規表現 → null を入れて不正リストに登録（FR-6.3）
            log.Error(ex, $"[ByeByeMercenary] Invalid regex pattern: {entry.Pattern}");
            newCached.Regex = null;
            invalidEntries.Add(entry);
        }

        regexCache[entry] = newCached;
        return newCached.Regex;
    }

    /// <summary>
    /// 正規表現のコンパイル結果キャッシュエントリ。
    /// </summary>
    private sealed class CachedRegex
    {
        /// <summary>キャッシュ時のパターン文字列。パターン変化の検出に使用する。</summary>
        public string Pattern = string.Empty;

        /// <summary>コンパイル済み正規表現。null の場合は不正なパターン。</summary>
        public Regex? Regex;
    }
}
