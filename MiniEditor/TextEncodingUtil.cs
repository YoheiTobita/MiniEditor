using System;
using System.Text;

namespace MiniEditorApp
{
    static class TextEncodingUtil
    {
        public static readonly Encoding Utf8NoBom = new UTF8Encoding(false);
        public static readonly Encoding Utf8Bom = new UTF8Encoding(true);
        public static readonly Encoding ShiftJis = Encoding.GetEncoding(932);
        public static readonly Encoding Utf16LE = new UnicodeEncoding(false, true);
        public static readonly Encoding Utf16BE = new UnicodeEncoding(true, true);
        public static readonly Encoding EucJp = Encoding.GetEncoding(51932);

        // 1) BOM があればそれに従う
        // 2) UTF-8 として厳密にデコードできれば UTF-8
        // 3) それ以外は Shift_JIS
        public static Encoding Detect(byte[] b)
        {
            if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF) return Utf8Bom;
            if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return Utf16LE;
            if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF) return Utf16BE;
            try
            {
                new UTF8Encoding(false, true).GetString(b);
                return Utf8NoBom;
            }
            catch (DecoderFallbackException)
            {
                return ShiftJis;
            }
        }

        // BOM を本文に含めずにデコードする
        public static string Decode(byte[] b, Encoding enc)
        {
            byte[] pre = enc.GetPreamble();
            int skip = 0;
            if (pre.Length > 0 && b.Length >= pre.Length)
            {
                skip = pre.Length;
                for (int i = 0; i < pre.Length; i++)
                    if (b[i] != pre[i]) { skip = 0; break; }
            }
            if (skip == 0 && enc.CodePage == 65001 && b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF)
                skip = 3;
            return enc.GetString(b, skip, b.Length - skip);
        }

        public static bool CanEncodeLossless(string text, Encoding enc)
        {
            Encoding strict = Encoding.GetEncoding(enc.CodePage,
                EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
            try { strict.GetBytes(text); return true; }
            catch (EncoderFallbackException) { return false; }
        }

        public static bool Same(Encoding a, Encoding b)
        {
            return a.CodePage == b.CodePage && a.GetPreamble().Length == b.GetPreamble().Length;
        }

        public static string DisplayName(Encoding e)
        {
            switch (e.CodePage)
            {
                case 65001: return e.GetPreamble().Length > 0 ? "UTF-8 (BOM付き)" : "UTF-8";
                case 932: return "Shift_JIS";
                case 1200: return "UTF-16 LE";
                case 1201: return "UTF-16 BE";
                case 51932: return "EUC-JP";
                default: return e.WebName;
            }
        }

        // 多数派の改行コードを返す (同数なら CRLF)
        public static string DetectNewline(string t)
        {
            int crlf = 0, lf = 0, cr = 0;
            for (int i = 0; i < t.Length; i++)
            {
                char c = t[i];
                if (c == '\r')
                {
                    if (i + 1 < t.Length && t[i + 1] == '\n') { crlf++; i++; }
                    else cr++;
                }
                else if (c == '\n') lf++;
            }
            if (lf > crlf && lf >= cr) return "\n";
            if (cr > crlf && cr > lf) return "\r";
            return "\r\n";
        }

        public static string NewlineName(string nl)
        {
            if (nl == "\n") return "LF";
            if (nl == "\r") return "CR";
            return "CRLF";
        }

        // 改行をすべて CRLF にそろえる (TextBox は CRLF 前提)
        public static string ToCrLf(string s)
        {
            if (s.IndexOf('\r') < 0 && s.IndexOf('\n') < 0) return s;
            return s.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");
        }
    }
}
