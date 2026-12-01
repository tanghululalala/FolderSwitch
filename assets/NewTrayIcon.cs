using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

internal static class NewTrayIcon
{
    private static void Main(string[] args)
    {
        WriteIcon(args[0], false, false);
        WriteIcon(args[1], true, false);
        WriteIcon(args[2], false, true);
        WriteIcon(args[3], true, true);
        if (args.Length > 4)
            WritePreview(args[4]);
    }

    // 两种状态使用相同的尺寸集合，切换时尺寸和轮廓保持一致。
    private static void WriteIcon(string path, bool paused, bool hasUpdate)
    {
        int[] sizes = { 16, 20, 24, 32, 40, 48, 64 };
        List<byte[]> frames = new List<byte[]>();
        foreach (int size in sizes)
        {
            using (Bitmap icon = Draw(size, paused, hasUpdate))
                frames.Add(EncodeFrame(icon));
        }

        using (BinaryWriter output = new BinaryWriter(File.Create(path)))
        {
            // ICO 目录为 Windows 提供对应 DPI 的原生帧。
            output.Write((ushort)0);
            output.Write((ushort)1);
            output.Write((ushort)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int index = 0; index < sizes.Length; index++)
            {
                output.Write((byte)sizes[index]);
                output.Write((byte)sizes[index]);
                output.Write((ushort)0);
                output.Write((ushort)1);
                output.Write((ushort)32);
                output.Write(frames[index].Length);
                output.Write(offset);
                offset += frames[index].Length;
            }
            foreach (byte[] frame in frames)
                output.Write(frame);
        }

    }

    // 以 16 像素对齐纯色底和符号，运行与暂停在颜色与形状上同时区分。
    private static Bitmap Draw(int size, bool paused, bool hasUpdate)
    {
        Bitmap image = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (Graphics graphics = Graphics.FromImage(image))
        using (GraphicsPath shape = new GraphicsPath())
        using (Brush background = new SolidBrush(paused ? Color.FromArgb(255, 186, 66) : Color.FromArgb(38, 109, 225)))
        using (Brush symbol = new SolidBrush(paused ? Color.FromArgb(31, 32, 36) : Color.White))
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            graphics.Clear(Color.Transparent);
            graphics.ScaleTransform(size / 16f, size / 16f);
            shape.AddArc(1, 1, 4, 4, 180, 90);
            shape.AddArc(11, 1, 4, 4, 270, 90);
            shape.AddArc(11, 11, 4, 4, 0, 90);
            shape.AddArc(1, 11, 4, 4, 90, 90);
            shape.CloseFigure();
            graphics.FillPath(background, shape);

            if (paused)
            {
                graphics.FillRectangle(symbol, 5, 4, 2, 8);
                graphics.FillRectangle(symbol, 9, 4, 2, 8);
            }
            else
            {
                graphics.FillPolygon(symbol, new[] { new Point(4, 7), new Point(8, 7), new Point(8, 4),
                    new Point(12, 8), new Point(8, 12), new Point(8, 9), new Point(4, 9) });
            }

            // 白边把红点从底色和任务栏背景中分离，图标原有的状态符号始终可见。
            if (hasUpdate)
            {
                graphics.FillEllipse(Brushes.White, 9.75f, 0.25f, 6, 6);
                using (Brush indicator = new SolidBrush(Color.FromArgb(225, 24, 55)))
                    graphics.FillEllipse(indicator, 10.75f, 1.25f, 4, 4);
            }
        }
        return image;
    }

    // 在深浅背景上放大原始 16 像素帧，便于检查实际托盘轮廓。
    private static void WritePreview(string path)
    {
        using (Bitmap preview = new Bitmap(112, 112))
        using (Bitmap running = Draw(16, false, true))
        using (Bitmap paused = Draw(16, true, true))
        using (Graphics graphics = Graphics.FromImage(preview))
        using (Brush dark = new SolidBrush(Color.FromArgb(44, 45, 47)))
        {
            graphics.Clear(Color.FromArgb(244, 245, 247));
            graphics.FillRectangle(dark, 0, 0, 112, 56);
            graphics.InterpolationMode = InterpolationMode.NearestNeighbor;
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            graphics.DrawImage(running, new Rectangle(12, 12, 32, 32));
            graphics.DrawImage(paused, new Rectangle(68, 12, 32, 32));
            graphics.DrawImage(running, new Rectangle(12, 68, 32, 32));
            graphics.DrawImage(paused, new Rectangle(68, 68, 32, 32));
            preview.Save(path, ImageFormat.Png);
        }
    }

    // ICO 的位图帧包含自底向上的 BGRA 像素与传统透明掩码。
    private static byte[] EncodeFrame(Bitmap icon)
    {
        int size = icon.Width;
        int maskStride = ((size + 31) / 32) * 4;
        using (MemoryStream stream = new MemoryStream())
        using (BinaryWriter frame = new BinaryWriter(stream))
        {
            frame.Write(40);
            frame.Write(size);
            frame.Write(size * 2);
            frame.Write((ushort)1);
            frame.Write((ushort)32);
            frame.Write(0);
            frame.Write(size * size * 4 + maskStride * size);
            for (int field = 0; field < 4; field++)
                frame.Write(0);

            byte[] mask = new byte[maskStride * size];
            for (int row = 0; row < size; row++)
            {
                for (int col = 0; col < size; col++)
                {
                    Color pixel = icon.GetPixel(col, size - row - 1);
                    frame.Write(pixel.B);
                    frame.Write(pixel.G);
                    frame.Write(pixel.R);
                    frame.Write(pixel.A);
                    if (pixel.A == 0)
                        mask[row * maskStride + col / 8] |= (byte)(0x80 >> (col % 8));
                }
            }
            frame.Write(mask);
            return stream.ToArray();
        }
    }
}
