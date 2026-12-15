using System;
using System.Text;
using System.Text.RegularExpressions;

namespace MiniEditorApp
{
    class SearchOptions
    {
        public string Pattern = "";
        public string Replacement = "";
        public bool MatchCase;
        public bool UseRegex;
    }

    // 検索・置換 (通常 / 正規表現)
    // 正規表現は改行を LF に正規化した文字列に対して実行し、位置を元の CRLF テキストに対応付ける。
    // これにより ^ $ . などが行単位で自然に動作する。
    static class Searcher
    {
        static readonly TimeSpan RegexTimeout = TimeSpan.FromSeconds(5);

        public static Regex BuildRegex(SearchOptions o, bool rightToLeft)
        {
            RegexOptions ro = RegexOptions.Multiline | RegexOptions.CultureInvariant;
            if (!o.MatchCase) ro |= RegexOptions.IgnoreCase;
            if (rightToLeft) ro |= RegexOptions.RightToLeft;
            return new Regex(o.Pattern, ro, RegexTimeout);
        }

        // 問題があればエラーメッセージ、なければ null
        public static string Validate(SearchOptions o)
        {
            if (o.Pattern.Length == 0) return "検索する文字列を入力してください。";
            if (o.UseRegex)
            {
                try { BuildRegex(o, false); }
                catch (ArgumentException ex) { return "正規表現が正しくありません。\n" + ex.Message; }
            }
            return null;
        }

        class NormText
        {
            public string Norm;
            public int[] N2O;   // 正規化後の位置 -> 元の位置
            public int[] O2N;   // 元の位置 -> 正規化後の位置
        }

        static NormText Normalize(string t)
        {
            StringBuilder sb = new StringBuilder(t.Length);
            int[] n2o = new int[t.Length + 1];
            int[] o2n = new int[t.Length + 1];
            int k = 0;
            for (int i = 0; i < t.Length; i++)
            {
                if (t[i] == '\r' && i + 1 < t.Length && t[i + 1] == '\n')
                {
                    o2n[i] = k; o2n[i + 1] = k; n2o[k] = i;
                    sb.Append('\n');
                    k++; i++;
                }
                else
                {
                    o2n[i] = k; n2o[k] = i;
                    sb.Append(t[i]);
                    k++;
                }
            }
            o2n[t.Length] = k;
            n2o[k] = t.Length;
            NormText r = new NormText();
            r.Norm = sb.ToString(); r.N2O = n2o; r.O2N = o2n;
            return r;
        }

        // start から forward/backward に検索。wrap=true なら端で折り返す。
        public static bool Find(string text, SearchOptions o, int start, bool forward, bool wrap, out int idx, out int len)
        {
            idx = -1; len = 0;
            if (o.Pattern.Length == 0 || text.Length == 0) return false;
            if (start < 0) start = 0;
            if (start > text.Length) start = text.Length;

            if (o.UseRegex) return FindRegex(text, o, start, forward, wrap, out idx, out len);

            StringComparison cmp = o.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            int i;
            if (forward)
            {
                i = text.IndexOf(o.Pattern, start, cmp);
                if (i < 0 && wrap) i = text.IndexOf(o.Pattern, 0, cmp);
            }
            else
            {
                i = start > 0 ? text.LastIndexOf(o.Pattern, start - 1, cmp) : -1;
                if (i < 0 && wrap) i = text.LastIndexOf(o.Pattern, text.Length - 1, cmp);
            }
            if (i < 0) return false;
            idx = i; len = o.Pattern.Length;
            return true;
        }

        static bool FindRegex(string text, SearchOptions o, int start, bool forward, bool wrap, out int idx, out int len)
        {
            idx = -1; len = 0;
            NormText n = Normalize(text);
            Regex re = BuildRegex(o, !forward);
            Match m = NonEmpty(re.Match(n.Norm, n.O2N[start]));
            if (m == null && wrap) m = NonEmpty(re.Match(n.Norm, forward ? 0 : n.Norm.Length));
            if (m == null) return false;
            idx = n.N2O[m.Index];
            len = n.N2O[m.Index + m.Length] - idx;
            return true;
        }

        // 長さ 0 のマッチ (^ や $ 単独など) は選択できないので飛ばす
        static Match NonEmpty(Match m)
        {
            while (m.Success && m.Length == 0) m = m.NextMatch();
            return m.Success ? m : null;
        }

        // idx/len の範囲を置換するときの置換後文字列。範囲がマッチでなければ null。
        public static string GetReplacement(string text, SearchOptions o, int idx, int len)
        {
            if (!o.UseRegex) return o.Replacement;
            NormText n = Normalize(text);
            int ns = n.O2N[idx];
            int nl = n.O2N[idx + len] - ns;
            Regex re = BuildRegex(o, false);
            Match m = re.Match(n.Norm, ns);
            if (!m.Success || m.Index != ns || m.Length != nl) return null;
            return TextEncodingUtil.ToCrLf(m.Result(Unescape(o.Replacement)));
        }

        public static string ReplaceAll(string text, SearchOptions o, out int count)
        {
            if (o.UseRegex)
            {
                string norm = text.Replace("\r\n", "\n");
                Regex re = BuildRegex(o, false);
                string repl = Unescape(o.Replacement);
                int c = 0;
                string r = re.Replace(norm, delegate(Match m) { c++; return m.Result(repl); });
                count = c;
                return c == 0 ? text : r.Replace("\r\n", "\n").Replace("\n", "\r\n");
            }

            StringComparison cmp = o.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
            StringBuilder sb = new StringBuilder(text.Length);
            int pos = 0, n = 0;
            while (true)
            {
                int i = text.IndexOf(o.Pattern, pos, cmp);
                if (i < 0) break;
                sb.Append(text, pos, i - pos);
                sb.Append(o.Replacement);
                pos = i + o.Pattern.Length;
                n++;
            }
            sb.Append(text, pos, text.Length - pos);
            count = n;
            return n == 0 ? text : sb.ToString();
        }

        // 置換文字列中の \n \t \\ を実際の文字にする (正規表現モードのみ)
        static string Unescape(string s)
        {
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char c = s[i + 1];
                    if (c == 'n') { sb.Append('\n'); i++; continue; }
                    if (c == 't') { sb.Append('\t'); i++; continue; }
                    if (c == '\\') { sb.Append('\\'); i++; continue; }
                }
                sb.Append(s[i]);
            }
            return sb.ToString();
        }
    }
}
