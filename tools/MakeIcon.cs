// MakeIcon - PNG 等の画像を Windows アイコン (.ico) に変換する
// 使い方: MakeIcon.exe 出力.ico [入力画像]
//   入力画像を省略した場合は「ピクチャ」フォルダーの icon3.png を使う。
// 横長・縦長の画像は、画像の背景色 (右上の色) で余白を付けて正方形にする。
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

static class MakeIcon
{
    static readonly int[] Sizes = { 16, 20, 24, 32, 40, 48, 64, 128, 256 };

    static int Main(string[] args)
    {
        if (args.Length < 1)
        {
            Console.Error.WriteLine("usage: MakeIcon.exe output.ico [input image]");
            return 2;
        }
        string output = args[0];
        string input = args.Length >= 2 ? args[1]
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "icon3.png");

        if (!File.Exists(input))
        {
            Console.Error.WriteLine("[MakeIcon] input image not found: " + input);
            return 1;
        }

        try
        {
            using (Bitmap src = new Bitmap(input))
            using (Bitmap square = MakeSquare(src))
            {
                List<byte[]> images = new List<byte[]>();
                foreach (int s in Sizes)
                {
                    using (Bitmap b = Resize(square, s))
                        images.Add(ToDib(b));
                }
                WriteIco(output, images);
            }
            Console.WriteLine("[MakeIcon] " + input + " -> " + output);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("[MakeIcon] failed: " + ex.Message);
            return 1;
        }
    }

    // 長辺に合わせた正方形のキャンバスの中央に配置する
    static Bitmap MakeSquare(Bitmap src)
    {
        int side = Math.Max(src.Width, src.Height);
        Color bg = src.GetPixel(src.Width - 1, 0);
        Bitmap dst = new Bitmap(side, side, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(dst))
        {
            g.Clear(bg);
            g.DrawImage(src, new Rectangle((side - src.Width) / 2, (side - src.Height) / 2, src.Width, src.Height));
        }
        return dst;
    }

    static Bitmap Resize(Bitmap src, int size)
    {
        Bitmap dst = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(dst))
        using (ImageAttributes attr = new ImageAttributes())
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.SmoothingMode = SmoothingMode.HighQuality;
            attr.SetWrapMode(WrapMode.TileFlipXY);   // 縁がにじまないようにする
            g.DrawImage(src, new Rectangle(0, 0, size, size), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, attr);
        }
        return dst;
    }

    // アイコン用 DIB (32bit BGRA + AND マスク, 下から上の行順)
    static byte[] ToDib(Bitmap b)
    {
        int w = b.Width, h = b.Height;
        int maskRow = ((w + 31) / 32) * 4;
        int pixelBytes = w * h * 4;
        int maskBytes = maskRow * h;

        byte[] pixels = new byte[pixelBytes];
        BitmapData data = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            byte[] row = new byte[w * 4];
            for (int y = 0; y < h; y++)
            {
                Marshal.Copy(new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), row, 0, row.Length);
                Buffer.BlockCopy(row, 0, pixels, (h - 1 - y) * w * 4, row.Length);
            }
        }
        finally
        {
            b.UnlockBits(data);
        }

        using (MemoryStream ms = new MemoryStream())
        using (BinaryWriter bw = new BinaryWriter(ms))
        {
            bw.Write(40);                       // biSize
            bw.Write(w);                        // biWidth
            bw.Write(h * 2);                    // biHeight (画像 + マスク)
            bw.Write((short)1);                 // biPlanes
            bw.Write((short)32);                // biBitCount
            bw.Write(0);                        // biCompression = BI_RGB
            bw.Write(pixelBytes + maskBytes);   // biSizeImage
            bw.Write(0); bw.Write(0); bw.Write(0); bw.Write(0);
            bw.Write(pixels);
            bw.Write(new byte[maskBytes]);      // 透過はアルファで表すのでマスクはすべて 0
            bw.Flush();
            return ms.ToArray();
        }
    }

    static void WriteIco(string path, List<byte[]> images)
    {
        string dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
        using (BinaryWriter bw = new BinaryWriter(fs))
        {
            bw.Write((short)0);                 // reserved
            bw.Write((short)1);                 // type = icon
            bw.Write((short)images.Count);

            int offset = 6 + 16 * images.Count;
            for (int i = 0; i < images.Count; i++)
            {
                int s = Sizes[i];
                bw.Write((byte)(s >= 256 ? 0 : s));   // 256 は 0 で表す
                bw.Write((byte)(s >= 256 ? 0 : s));
                bw.Write((byte)0);              // color count
                bw.Write((byte)0);              // reserved
                bw.Write((short)1);             // planes
                bw.Write((short)32);            // bit count
                bw.Write(images[i].Length);
                bw.Write(offset);
                offset += images[i].Length;
            }
            foreach (byte[] img in images) bw.Write(img);
        }
    }
}
