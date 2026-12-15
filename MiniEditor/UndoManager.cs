using System;
using System.Collections.Generic;

namespace MiniEditorApp
{
    // 複数段の元に戻す / やり直し
    // 1回の変更を「位置・削除された文字列・挿入された文字列」の差分として記録する
    class UndoManager
    {
        public class Edit
        {
            public int Pos;
            public string Removed;
            public string Inserted;
            public DateTime Time;
        }

        readonly List<Edit> undo = new List<Edit>();
        readonly List<Edit> redo = new List<Edit>();
        Edit savedTop;          // 保存した時点のスタック先頭
        bool breakNext = true;  // true の間は直前の変更とまとめない

        public int MaxSteps = 1000;

        public bool CanUndo { get { return undo.Count > 0; } }
        public bool CanRedo { get { return redo.Count > 0; } }

        Edit Top { get { return undo.Count > 0 ? undo[undo.Count - 1] : null; } }

        public bool IsAtSavePoint { get { return Top == savedTop; } }

        public void Clear()
        {
            undo.Clear();
            redo.Clear();
            savedTop = null;
            breakNext = true;
        }

        public void MarkSaved()
        {
            savedTop = Top;
            breakNext = true;
        }

        public void BreakMerge()
        {
            breakNext = true;
        }

        public void Record(int pos, string removed, string inserted)
        {
            if (removed.Length == 0 && inserted.Length == 0) return;
            redo.Clear();

            DateTime now = DateTime.Now;
            Edit last = Top;
            if (!breakNext && last != null && last != savedTop &&
                (now - last.Time).TotalMilliseconds < 2000 &&
                TryMerge(last, pos, removed, inserted))
            {
                last.Time = now;
                return;
            }

            breakNext = false;
            Edit e = new Edit();
            e.Pos = pos;
            e.Removed = removed;
            e.Inserted = inserted;
            e.Time = now;
            undo.Add(e);
            if (undo.Count > MaxSteps) undo.RemoveAt(0);
        }

        static bool TryMerge(Edit last, int pos, string removed, string inserted)
        {
            // 連続した文字入力
            if (removed.Length == 0 && last.Removed.Length == 0 &&
                pos == last.Pos + last.Inserted.Length &&
                !HasNewline(inserted) && !HasNewline(last.Inserted))
            {
                last.Inserted += inserted;
                return true;
            }
            // 連続した削除
            if (inserted.Length == 0 && last.Inserted.Length == 0 && !HasNewline(removed) && !HasNewline(last.Removed))
            {
                if (pos + removed.Length == last.Pos)   // Backspace
                {
                    last.Pos = pos;
                    last.Removed = removed + last.Removed;
                    return true;
                }
                if (pos == last.Pos)                    // Delete
                {
                    last.Removed = last.Removed + removed;
                    return true;
                }
            }
            return false;
        }

        static bool HasNewline(string s)
        {
            return s.IndexOf('\n') >= 0 || s.IndexOf('\r') >= 0;
        }

        public Edit PopUndo()
        {
            if (!CanUndo) return null;
            Edit e = undo[undo.Count - 1];
            undo.RemoveAt(undo.Count - 1);
            redo.Add(e);
            breakNext = true;
            return e;
        }

        public Edit PopRedo()
        {
            if (!CanRedo) return null;
            Edit e = redo[redo.Count - 1];
            redo.RemoveAt(redo.Count - 1);
            undo.Add(e);
            breakNext = true;
            return e;
        }
    }
}
