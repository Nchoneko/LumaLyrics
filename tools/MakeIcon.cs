using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

class MakeIcon
{
    static GraphicsPath Box(int x, int y, int w, int h, int r)
    {
        var path = new GraphicsPath();
        int d = r * 2;
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    static byte[] Draw(int size)
    {
        using (var big = new Bitmap(1024, 1024))
        using (var g = Graphics.FromImage(big))
        {
            g.ScaleTransform(4, 4);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var plate = Box(5, 5, 246, 246, 60))
            using (var bg = new LinearGradientBrush(new Rectangle(0, 0, 256, 256), Color.FromArgb(29, 79, 93), Color.FromArgb(13, 19, 47), 62f))
            {
                g.FillPath(bg, plate);
                g.DrawPath(new Pen(Color.FromArgb(58, 128, 142), 3), plate);
            }

            using (var mint = new LinearGradientBrush(new Rectangle(0, 40, 256, 180), Color.FromArgb(185, 255, 228), Color.FromArgb(37, 222, 202), 80f))
            {
                int[] top =
                {
                    107,
                    73,
                    45,
                    98,
                    122
                }, height =
                {
                    49,
                    113,
                    166,
                    81,
                    34
                };
                for (int i = 0; i < 5; i++)
                    using (var bar = Box(35 + 40 * i, top[i], 26, height[i], 13))
                        g.FillPath(mint, bar);
            }

            var star = new GraphicsPath();
            star.AddBezier(189, 33, 194, 61, 201, 67, 225, 72);
            star.AddBezier(225, 72, 201, 77, 194, 83, 189, 111);
            star.AddBezier(189, 111, 184, 83, 177, 77, 153, 72);
            star.AddBezier(153, 72, 177, 67, 184, 61, 189, 33);
            g.FillPath(Brushes.White, star);
            using (var small = new Bitmap(size, size))
            using (var dc = Graphics.FromImage(small))
            using (var stream = new MemoryStream())
            {
                dc.InterpolationMode = InterpolationMode.HighQualityBicubic;
                dc.PixelOffsetMode = PixelOffsetMode.Half;
                dc.DrawImage(big, new Rectangle(0, 0, size, size));
                small.Save(stream, ImageFormat.Png);
                return stream.ToArray();
            }
        }
    }

    static void Main()
    {
        int[] sizes =
        {
            16,
            20,
            24,
            32,
            40,
            48,
            64,
            96,
            128,
            256
        };
        using (var writer = new BinaryWriter(File.Create("assets/Luma.ico")))
        {
            writer.Write((short)0);
            writer.Write((short)1);
            writer.Write((short)sizes.Length);
            int offset = 6 + sizes.Length * 16;
            foreach (int s in sizes)
            {
                byte[] data = Draw(s);
                if (s == 256)
                    File.WriteAllBytes("assets/Luma.png", data);
                writer.Write((byte)s);
                writer.Write((byte)s);
                writer.Write((short)0);
                writer.Write((short)1);
                writer.Write((short)32);
                writer.Write(data.Length);
                writer.Write(offset);
                var pos = writer.BaseStream.Position;
                writer.BaseStream.Position = offset;
                writer.Write(data);
                writer.BaseStream.Position = pos;
                offset += data.Length;
            }
        }
    }
}
