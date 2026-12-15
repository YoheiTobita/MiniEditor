using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;

namespace MiniEditorApp
{
    // 簡易 Markdown -> HTML 変換 (CommonMark / GitHub 風の主要な書式に対応)
    // 対応: 見出し(# / 下線), 段落, 改行(行末スペース2つ), 強調, 打ち消し線, インラインコード,
    //       コードブロック(``` / ~~~ / インデント), 引用, 箇条書き・番号付きリスト(入れ子), タスクリスト,
    //       表(配置指定), 水平線, リンク, 画像, URLの自動リンク, バックスラッシュエスケープ
    // 生の HTML はすべてエスケープして表示する (安全のため)
    static class MarkdownConverter
    {
        static readonly Regex AtxHeading = new Regex(@"^ {0,3}(#{1,6})(?:[ \t]+(.*?))?(?:[ \t]+#+)?[ \t]*$");
        static readonly Regex SetextLine = new Regex(@"^ {0,3}(=+|-+)[ \t]*$");
        static readonly Regex Hr = new Regex(@"^ {0,3}([-*_])(?:[ \t]*\1){2,}[ \t]*$");
        static readonly Regex ListItem = new Regex(@"^([ \t]*)([-*+]|\d{1,9}[.)])(?:[ \t]+(.*))?$");
        static readonly Regex Fence = new Regex(@"^ {0,3}(`{3,}|~{3,})[ \t]*(.*)$");
        static readonly Regex QuoteLine = new Regex(@"^ {0,3}> ?(.*)$");
        static readonly Regex TableSep = new Regex(@"^[ \t]*\|?[ \t]*:?-+:?[ \t]*(\|[ \t]*:?-+:?[ \t]*)*\|?[ \t]*$");

        // インライン (HTML エスケープ後の文字列に適用する)
        static readonly Regex ImageRe = new Regex(@"!\[([^\]]*)\]\(\s*([^)\s]+)(?:\s+&quot;(.*?)&quot;)?\s*\)");
        static readonly Regex LinkRe = new Regex(@"\[([^\]]+)\]\(\s*([^)\s]+)(?:\s+&quot;(.*?)&quot;)?\s*\)");
        static readonly Regex AutoLinkRe = new Regex(@"&lt;((?:https?|ftp)://[^\s]+?)&gt;");
        static readonly Regex BareUrlRe = new Regex(@"(?<![\w/""=])https?://[A-Za-z0-9\-._~:/?#@!$&'*+,;=%()]*[A-Za-z0-9\-_~/#@$&*+=%]");
        static readonly Regex BoldRe = new Regex(@"(\*\*|__)(?=\S)(.+?)(?<=\S)\1");
        static readonly Regex ItalicStarRe = new Regex(@"(?<!\*)\*(?=[^\s*])(.+?)(?<=[^\s*])\*(?!\*)");
        static readonly Regex ItalicUnderRe = new Regex(@"(?<![A-Za-z0-9_])_(?=\S)(.+?)(?<=\S)_(?![A-Za-z0-9_])");
        static readonly Regex StrikeRe = new Regex(@"~~(?=\S)(.+?)(?<=\S)~~");
        static readonly Regex HardBreakRe = new Regex(@"(?: {2,}|\\)\n");
        static readonly Regex PlaceholderRe = new Regex("(\\d+)");

        const string Escapable = "\\`*_{}[]()#+-.!|~<>";

        public static string ToHtml(string markdown)
        {
            string[] lines = markdown.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            StringBuilder sb = new StringBuilder(markdown.Length * 2);
            RenderBlocks(lines, 0, lines.Length, sb);
            return sb.ToString();
        }

        // 本文 HTML を完全な HTML ページにする
        public static string BuildPage(string bodyHtml, string baseDir, string title)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("<!DOCTYPE html>\n<html><head>\n<meta charset=\"utf-8\">\n");
            sb.Append("<meta http-equiv=\"X-UA-Compatible\" content=\"IE=edge\">\n");
            if (!string.IsNullOrEmpty(baseDir))
            {
                try
                {
                    string href = new Uri(baseDir.TrimEnd('\\') + "\\").AbsoluteUri;
                    sb.Append("<base href=\"").Append(Escape(href)).Append("\">\n");
                }
                catch (UriFormatException) { }
            }
            sb.Append("<title>").Append(Escape(title ?? "")).Append("</title>\n");
            sb.Append("<style>\n").Append(Css).Append("</style>\n</head>\n<body>\n");
            sb.Append(bodyHtml);
            sb.Append("</body></html>\n");
            return sb.ToString();
        }

        const string Css =
            "body{font-family:'Yu Gothic UI','Meiryo UI',Meiryo,sans-serif;font-size:15px;line-height:1.7;" +
            "color:#24292f;background:#fff;margin:0;padding:16px 24px;word-wrap:break-word}\n" +
            "h1,h2,h3,h4,h5,h6{font-weight:600;margin:1.2em 0 .6em;line-height:1.3}\n" +
            "h1{font-size:1.8em;border-bottom:1px solid #d8dee4;padding-bottom:.3em}\n" +
            "h2{font-size:1.45em;border-bottom:1px solid #d8dee4;padding-bottom:.3em}\n" +
            "h3{font-size:1.2em}h4{font-size:1em}h5{font-size:.9em}h6{font-size:.85em;color:#57606a}\n" +
            "p{margin:0 0 1em}\n" +
            "a{color:#0969da;text-decoration:none}a:hover{text-decoration:underline}\n" +
            "code{font-family:Consolas,'MS Gothic',monospace;font-size:90%;background:#eff1f3;padding:.1em .35em;border-radius:4px}\n" +
            "pre{background:#f6f8fa;padding:12px 14px;border-radius:6px;overflow:auto;line-height:1.45;margin:0 0 1em}\n" +
            "pre code{background:none;padding:0;font-size:90%}\n" +
            "blockquote{margin:0 0 1em;padding:0 1em;color:#57606a;border-left:4px solid #d0d7de}\n" +
            "ul,ol{padding-left:2em;margin:0 0 1em}li ul,li ol{margin:0}\n" +
            "table{border-collapse:collapse;margin:0 0 1em}\n" +
            "th,td{border:1px solid #d0d7de;padding:6px 12px}th{background:#f6f8fa;font-weight:600}\n" +
            "hr{border:0;border-top:2px solid #d8dee4;margin:1.5em 0}\n" +
            "img{max-width:100%}del{color:#57606a}\n";

        // =========================================================
        //  ブロック要素
        // =========================================================
        static void RenderBlocks(string[] lines, int start, int end, StringBuilder sb)
        {
            int i = start;
            while (i < end)
            {
                string line = lines[i];
                if (IsBlank(line)) { i++; continue; }

                Match m = Fence.Match(line);
                if (m.Success)
                {
                    i = RenderFence(lines, i, end, m, sb);
                    continue;
                }

                m = AtxHeading.Match(line);
                if (m.Success)
                {
                    int level = m.Groups[1].Length;
                    sb.AppendFormat("<h{0}>{1}</h{0}>\n", level, Inline(m.Groups[2].Value));
                    i++;
                    continue;
                }

                if (Hr.IsMatch(line))
                {
                    sb.Append("<hr>\n");
                    i++;
                    continue;
                }

                if (QuoteLine.IsMatch(line))
                {
                    List<string> q = new List<string>();
                    while (i < end && !IsBlank(lines[i]))
                    {
                        Match qm = QuoteLine.Match(lines[i]);
                        if (qm.Success) q.Add(qm.Groups[1].Value);
                        else if (!IsBlockStart(lines, i, end)) q.Add(lines[i]);   // 継続行
                        else break;
                        i++;
                    }
                    sb.Append("<blockquote>\n");
                    RenderBlocks(q.ToArray(), 0, q.Count, sb);
                    sb.Append("</blockquote>\n");
                    continue;
                }

                if (IsTableStart(lines, i, end))
                {
                    i = RenderTable(lines, i, end, sb);
                    continue;
                }

                m = ListItem.Match(line);
                if (m.Success)
                {
                    i = RenderList(lines, i, end, Indent(m.Groups[1].Value), sb);
                    continue;
                }

                if (IndentOf(line) >= 4)
                {
                    StringBuilder code = new StringBuilder();
                    while (i < end && (IsBlank(lines[i]) || IndentOf(lines[i]) >= 4))
                    {
                        code.Append(RemoveIndent(lines[i], 4)).Append('\n');
                        i++;
                    }
                    sb.Append("<pre><code>").Append(Escape(code.ToString().TrimEnd('\n') + "\n")).Append("</code></pre>\n");
                    continue;
                }

                // 段落 (下線が続けば見出し)
                List<string> para = new List<string>();
                para.Add(line.TrimStart());
                i++;
                int setext = 0;
                while (i < end)
                {
                    string l = lines[i];
                    if (IsBlank(l)) break;
                    Match sm = SetextLine.Match(l);
                    if (sm.Success)
                    {
                        setext = sm.Groups[1].Value[0] == '=' ? 1 : 2;
                        i++;
                        break;
                    }
                    if (IsBlockStart(lines, i, end)) break;
                    para.Add(l.TrimStart());
                    i++;
                }
                string text = Inline(string.Join("\n", para.ToArray()).TrimEnd());
                if (setext > 0) sb.AppendFormat("<h{0}>{1}</h{0}>\n", setext, text);
                else sb.Append("<p>").Append(text).Append("</p>\n");
            }
        }

        static int RenderFence(string[] lines, int i, int end, Match m, StringBuilder sb)
        {
            string marker = m.Groups[1].Value;
            string lang = m.Groups[2].Value.Trim();
            int fenceIndent = LeadingSpaces(lines[i]);
            StringBuilder code = new StringBuilder();
            i++;
            while (i < end)
            {
                string l = lines[i];
                if (IsClosingFence(l, marker)) { i++; break; }
                code.Append(RemoveIndent(l, fenceIndent)).Append('\n');
                i++;
            }
            sb.Append("<pre><code");
            if (lang.Length > 0)
                sb.Append(" class=\"language-").Append(Escape(lang.Split(' ', '\t')[0])).Append('"');
            sb.Append('>').Append(Escape(code.ToString())).Append("</code></pre>\n");
            return i;
        }

        static bool IsClosingFence(string line, string marker)
        {
            string t = line.Trim();
            if (t.Length < marker.Length) return false;
            for (int k = 0; k < t.Length; k++)
                if (t[k] != marker[0]) return false;
            return true;
        }

        static int RenderList(string[] lines, int i, int end, int baseIndent, StringBuilder sb)
        {
            Match first = ListItem.Match(lines[i]);
            bool ordered = char.IsDigit(first.Groups[2].Value[0]);
            if (ordered)
            {
                int startNum;
                int.TryParse(first.Groups[2].Value.TrimEnd('.', ')'), out startNum);
                sb.Append(startNum != 1 ? "<ol start=\"" + startNum + "\">\n" : "<ol>\n");
            }
            else
            {
                sb.Append("<ul>\n");
            }

            while (i < end)
            {
                // 項目間の空行 (次も同じ階層・種類の項目なら続ける)
                if (IsBlank(lines[i]))
                {
                    int k = NextNonBlank(lines, i, end);
                    Match nm = k < end ? ListItem.Match(lines[k]) : Match.Empty;
                    if (nm.Success && Indent(nm.Groups[1].Value) == baseIndent &&
                        char.IsDigit(nm.Groups[2].Value[0]) == ordered)
                    {
                        i = k;
                        continue;
                    }
                    break;
                }

                Match m = ListItem.Match(lines[i]);
                if (!m.Success) break;
                if (Indent(m.Groups[1].Value) != baseIndent) break;
                if (char.IsDigit(m.Groups[2].Value[0]) != ordered) break;

                StringBuilder text = new StringBuilder(m.Groups[3].Value);
                StringBuilder children = new StringBuilder();
                i++;

                while (i < end)
                {
                    string l = lines[i];
                    if (IsBlank(l))
                    {
                        int k = NextNonBlank(lines, i, end);
                        if (k < end && IndentOf(lines[k]) > baseIndent) { i = k; continue; }
                        break;
                    }
                    Match cm = ListItem.Match(l);
                    if (cm.Success)
                    {
                        int ci = Indent(cm.Groups[1].Value);
                        if (ci <= baseIndent) break;
                        i = RenderList(lines, i, end, ci, children);   // 入れ子のリスト
                        continue;
                    }
                    if (IndentOf(l) > baseIndent || !IsBlockStart(lines, i, end))
                    {
                        text.Append('\n').Append(l.Trim());
                        i++;
                        continue;
                    }
                    break;
                }

                string itemText = text.ToString().TrimEnd();
                string prefix = "";
                if (itemText.StartsWith("[ ]") && (itemText.Length == 3 || itemText[3] == ' '))
                {
                    prefix = "<input type=\"checkbox\" disabled> ";
                    itemText = itemText.Substring(3).TrimStart();
                }
                else if ((itemText.StartsWith("[x]") || itemText.StartsWith("[X]")) && (itemText.Length == 3 || itemText[3] == ' '))
                {
                    prefix = "<input type=\"checkbox\" checked disabled> ";
                    itemText = itemText.Substring(3).TrimStart();
                }
                sb.Append("<li>").Append(prefix).Append(Inline(itemText)).Append(children).Append("</li>\n");
            }

            sb.Append(ordered ? "</ol>\n" : "</ul>\n");
            return i;
        }

        static bool IsTableStart(string[] lines, int i, int end)
        {
            return lines[i].IndexOf('|') >= 0 && i + 1 < end &&
                   lines[i + 1].IndexOf('|') >= 0 && TableSep.IsMatch(lines[i + 1]);
        }

        static int RenderTable(string[] lines, int i, int end, StringBuilder sb)
        {
            List<string> header = SplitRow(lines[i]);
            List<string> seps = SplitRow(lines[i + 1]);
            string[] align = new string[header.Count];
            for (int c = 0; c < header.Count; c++)
            {
                if (c >= seps.Count) continue;
                string s = seps[c].Trim();
                bool l = s.StartsWith(":"), r = s.EndsWith(":");
                align[c] = l && r ? "center" : (r ? "right" : (l ? "left" : null));
            }

            sb.Append("<table>\n<thead><tr>");
            for (int c = 0; c < header.Count; c++) Cell(sb, "th", header[c], align[c]);
            sb.Append("</tr></thead>\n<tbody>\n");
            i += 2;
            while (i < end && !IsBlank(lines[i]) && lines[i].IndexOf('|') >= 0)
            {
                List<string> row = SplitRow(lines[i]);
                sb.Append("<tr>");
                for (int c = 0; c < header.Count; c++) Cell(sb, "td", c < row.Count ? row[c] : "", align[c]);
                sb.Append("</tr>\n");
                i++;
            }
            sb.Append("</tbody></table>\n");
            return i;
        }

        static void Cell(StringBuilder sb, string tag, string content, string align)
        {
            sb.Append('<').Append(tag);
            if (align != null) sb.Append(" style=\"text-align:").Append(align).Append('"');
            sb.Append('>').Append(Inline(content)).Append("</").Append(tag).Append('>');
        }

        static List<string> SplitRow(string line)
        {
            string s = line.Trim();
            if (s.StartsWith("|")) s = s.Substring(1);
            if (s.EndsWith("|") && !s.EndsWith("\\|")) s = s.Substring(0, s.Length - 1);
            List<string> cells = new List<string>();
            StringBuilder cur = new StringBuilder();
            for (int k = 0; k < s.Length; k++)
            {
                if (s[k] == '\\' && k + 1 < s.Length && s[k + 1] == '|') { cur.Append('|'); k++; }
                else if (s[k] == '|') { cells.Add(cur.ToString().Trim()); cur.Length = 0; }
                else cur.Append(s[k]);
            }
            cells.Add(cur.ToString().Trim());
            return cells;
        }

        static bool IsBlockStart(string[] lines, int i, int end)
        {
            string l = lines[i];
            return Fence.IsMatch(l) || AtxHeading.IsMatch(l) || Hr.IsMatch(l) ||
                   QuoteLine.IsMatch(l) || ListItem.IsMatch(l) || IsTableStart(lines, i, end);
        }

        // =========================================================
        //  インライン要素
        // =========================================================
        static string Inline(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            List<string> store = new List<string>();

            // 1) コードスパンとバックスラッシュエスケープを退避
            StringBuilder sb = new StringBuilder(text.Length);
            int i = 0;
            while (i < text.Length)
            {
                char c = text[i];
                if (c == '\\' && i + 1 < text.Length && Escapable.IndexOf(text[i + 1]) >= 0)
                {
                    sb.Append(Hold(store, Escape(text[i + 1].ToString())));
                    i += 2;
                    continue;
                }
                if (c == '`')
                {
                    int run = 0;
                    while (i + run < text.Length && text[i + run] == '`') run++;
                    string fence = new string('`', run);
                    int close = text.IndexOf(fence, i + run, StringComparison.Ordinal);
                    if (close >= 0)
                    {
                        string code = text.Substring(i + run, close - (i + run)).Replace('\n', ' ');
                        if (code.Length >= 2 && code[0] == ' ' && code[code.Length - 1] == ' ' && code.Trim().Length > 0)
                            code = code.Substring(1, code.Length - 2);
                        sb.Append(Hold(store, "<code>" + Escape(code) + "</code>"));
                        i = close + run;
                        continue;
                    }
                    sb.Append(fence);
                    i += run;
                    continue;
                }
                sb.Append(c);
                i++;
            }

            string s = Escape(sb.ToString());

            // 2) 画像・リンク (URL 部分は強調処理の対象外にするため退避)
            s = ImageRe.Replace(s, delegate(Match m)
            {
                string title = m.Groups[3].Success ? " title=\"" + m.Groups[3].Value + "\"" : "";
                return Hold(store, "<img src=\"" + SafeUrl(m.Groups[2].Value) + "\" alt=\"" + m.Groups[1].Value + "\"" + title + ">");
            });
            s = LinkRe.Replace(s, delegate(Match m)
            {
                string title = m.Groups[3].Success ? " title=\"" + m.Groups[3].Value + "\"" : "";
                return Hold(store, "<a href=\"" + SafeUrl(m.Groups[2].Value) + "\"" + title + ">") + m.Groups[1].Value + "</a>";
            });
            s = AutoLinkRe.Replace(s, delegate(Match m)
            {
                return Hold(store, "<a href=\"" + SafeUrl(m.Groups[1].Value) + "\">" + m.Groups[1].Value + "</a>");
            });
            s = BareUrlRe.Replace(s, delegate(Match m)
            {
                return Hold(store, "<a href=\"" + m.Value + "\">" + m.Value + "</a>");
            });

            // 3) 強調
            s = BoldRe.Replace(s, "<strong>$2</strong>");
            s = ItalicStarRe.Replace(s, "<em>$1</em>");
            s = ItalicUnderRe.Replace(s, "<em>$1</em>");
            s = StrikeRe.Replace(s, "<del>$1</del>");

            // 4) 改行
            s = HardBreakRe.Replace(s, "<br>\n");

            // 5) 退避した部分を戻す (入れ子に備えて繰り返す)
            for (int pass = 0; pass < 5 && s.IndexOf('') >= 0; pass++)
                s = PlaceholderRe.Replace(s, delegate(Match m) { return store[int.Parse(m.Groups[1].Value)]; });
            return s;
        }

        static string Hold(List<string> store, string html)
        {
            store.Add(html);
            return "" + (store.Count - 1) + "";
        }

        // javascript: などの危険なスキームを無効化する (url はエスケープ済み)
        static string SafeUrl(string url)
        {
            string u = url.Trim().ToLowerInvariant();
            if (u.StartsWith("javascript:") || u.StartsWith("vbscript:") || u.StartsWith("data:"))
                return "#";
            return url;
        }

        // =========================================================
        //  ユーティリティ
        // =========================================================
        public static string Escape(string s)
        {
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");
        }

        static bool IsBlank(string s)
        {
            for (int k = 0; k < s.Length; k++)
                if (s[k] != ' ' && s[k] != '\t') return false;
            return true;
        }

        static int NextNonBlank(string[] lines, int i, int end)
        {
            while (i < end && IsBlank(lines[i])) i++;
            return i;
        }

        // 空白の幅 (タブは4桁区切り)
        static int Indent(string ws)
        {
            int n = 0;
            foreach (char c in ws)
            {
                if (c == '\t') n += 4 - (n % 4);
                else if (c == ' ') n++;
                else break;
            }
            return n;
        }

        static int IndentOf(string line)
        {
            return Indent(line);
        }

        static int LeadingSpaces(string line)
        {
            int n = 0;
            while (n < line.Length && line[n] == ' ') n++;
            return n;
        }

        // 先頭から最大 cols 桁ぶんの空白を取り除く
        static string RemoveIndent(string line, int cols)
        {
            int n = 0, k = 0;
            while (k < line.Length && n < cols)
            {
                if (line[k] == ' ') n++;
                else if (line[k] == '\t') n += 4 - (n % 4);
                else break;
                k++;
            }
            return line.Substring(k);
        }
    }
}
