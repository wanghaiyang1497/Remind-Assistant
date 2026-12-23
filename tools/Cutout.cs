using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// 一次性素材处理工具：把绿幕背景的立绘抠成透明 PNG，裁剪留白并缩放到目标高度
// 用法: Cutout.exe <input.png> <output.png> [targetHeight]
public class Cutout
{
    static void Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.WriteLine("usage: Cutout <input> <output> [targetHeight]");
            return;
        }
        int targetH = args.Length > 2 ? int.Parse(args[2]) : 480;
        try
        {
            Process(args[0], args[1], targetH);
            Console.WriteLine("OK -> " + args[1]);
        }
        catch (Exception ex)
        {
            Console.WriteLine("ERR: " + ex);
            Environment.ExitCode = 1;
        }
    }

    static bool IsBg(int r, int g, int b)
    {
        // 绿幕：绿色分量明显高于红蓝，且足够亮
        return g > 95 && g - Math.Max(r, b) > 40;
    }

    public static void Process(string input, string output, int targetH)
    {
        using (var src = new Bitmap(input))
        {
            int w = src.Width, h = src.Height;
            var rect = new Rectangle(0, 0, w, h);
            var data = src.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            int stride = data.Stride;
            byte[] buf = new byte[stride * h];
            Marshal.Copy(data.Scan0, buf, 0, buf.Length);
            src.UnlockBits(data);

            // BFS 从四边向内泛洪，标记背景
            bool[] isBg = new bool[w * h];
            var q = new Queue<int>();
            Action<int, int> trySeed = (x, y) =>
            {
                int i = y * w + x;
                if (isBg[i]) return;
                int o = y * stride + x * 4;
                int b = buf[o], g = buf[o + 1], r = buf[o + 2];
                if (IsBg(r, g, b)) { isBg[i] = true; q.Enqueue(i); }
            };
            for (int x = 0; x < w; x++) { trySeed(x, 0); trySeed(x, h - 1); }
            for (int y = 0; y < h; y++) { trySeed(0, y); trySeed(w - 1, y); }

            int[] dx = { 1, -1, 0, 0 };
            int[] dy = { 0, 0, 1, -1 };
            Action<Queue<int>> flood = (queue) =>
            {
                while (queue.Count > 0)
                {
                    int i = queue.Dequeue();
                    int x = i % w, y = i / w;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + dx[k], ny = y + dy[k];
                        if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                        trySeed(nx, ny);
                    }
                }
            };
            flood(q);

            // 第二轮：清掉被角色包围的封闭绿幕小区域（颜色非常接近背景绿的像素作为种子）
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (isBg[i]) continue;
                    int o = y * stride + x * 4;
                    int b = buf[o], g = buf[o + 1], r = buf[o + 2];
                    if (g > 120 && g - Math.Max(r, b) > 85)
                    {
                        isBg[i] = true;
                        q.Enqueue(i);
                    }
                }
            flood(q);

            // 透明化背景
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    if (isBg[y * w + x])
                    {
                        int o = y * stride + x * 4;
                        buf[o] = buf[o + 1] = buf[o + 2] = buf[o + 3] = 0;
                    }
                }

            // 边缘带去绿溢 + 半透明衰减
            var edge = new List<int>();
            for (int y = 1; y < h - 1; y++)
                for (int x = 1; x < w - 1; x++)
                {
                    int i = y * w + x;
                    if (isBg[i]) continue;
                    bool nearBg = false;
                    foreach (var kv in new[] { Tuple.Create(1, 0), Tuple.Create(-1, 0), Tuple.Create(0, 1), Tuple.Create(0, -1) })
                    {
                        int nx = x + kv.Item1, ny = y + kv.Item2;
                        if (isBg[ny * w + nx]) { nearBg = true; break; }
                    }
                    if (nearBg) edge.Add(i);
                }
            foreach (int i in edge)
            {
                int x = i % w, y = i / w;
                int o = y * stride + x * 4;
                int b = buf[o], g = buf[o + 1], r = buf[o + 2], a = buf[o + 3];
                int spill = g - Math.Max(r, b);
                if (spill > 10)
                {
                    float f = Math.Min(1f, spill / 45f);
                    a = (int)(a * (1f - f * 0.9f));
                    g = Math.Min(g, Math.Max(r, b) + 10);
                    buf[o + 3] = (byte)Math.Max(0, a);
                    buf[o + 1] = (byte)Math.Max(0, g);
                }
            }

            // 计算非透明包围盒
            int minX = w, minY = h, maxX = -1, maxY = -1;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int o = y * stride + x * 4;
                    if (buf[o + 3] > 8)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            if (maxX < 0) throw new Exception("no opaque pixel found");

            int pad = 6;
            minX = Math.Max(0, minX - pad);
            minY = Math.Max(0, minY - pad);
            maxX = Math.Min(w - 1, maxX + pad);
            maxY = Math.Min(h - 1, maxY + pad);
            int cw = maxX - minX + 1, ch = maxY - minY + 1;

            using (var cut = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                var cd = cut.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                // 直接复用原 stride 写回
                Marshal.Copy(buf, 0, cd.Scan0, buf.Length);
                cut.UnlockBits(cd);

                var cropRect = new Rectangle(minX, minY, cw, ch);
                int outW = (int)Math.Round(cw * (double)targetH / ch);
                using (var result = new Bitmap(outW, targetH, PixelFormat.Format32bppArgb))
                {
                    using (var g = Graphics.FromImage(result))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.DrawImage(cut, new Rectangle(0, 0, outW, targetH), cropRect, GraphicsUnit.Pixel);
                    }
                    result.Save(output, ImageFormat.Png);
                }
            }
        }
    }
}
