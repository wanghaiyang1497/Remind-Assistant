using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;

namespace RemindAssistant
{
    /// <summary>内嵌资源（角色立绘）加载</summary>
    public static class PetAssets
    {
        public static Bitmap Load(string name)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream s = asm.GetManifestResourceStream(name))
            {
                if (s == null) throw new Exception("缺少内嵌资源: " + name);
                return new Bitmap(s);
            }
        }

        public static Bitmap Idle() { return Load("pet_idle.png"); }
        public static Bitmap Alert() { return Load("pet_alert.png"); }

        /// <summary>把角色立绘的头部裁成正方形并缩放到指定像素尺寸</summary>
        private static Bitmap RenderHead(int size)
        {
            using (Bitmap src = Idle())
            {
                int side = (int)(src.Width * 0.94);
                int x = (src.Width - side) / 2;
                int y = (int)(src.Height * 0.01);
                int w = Math.Min(side, src.Width - x);
                int h = Math.Min(side, src.Height - y);
                Rectangle crop = new Rectangle(x, y, w, h);

                Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.Clear(Color.Transparent);
                    g.DrawImage(src, new Rectangle(0, 0, size, size), crop, GraphicsUnit.Pixel);
                }
                return bmp;
            }
        }

        /// <summary>把 32bpp 位图编码成 ICO 内嵌的 32bpp DIB（自下而上 BGRA + 全 0 AND 掩码）</summary>
        private static byte[] EncodeDib(Bitmap bmp)
        {
            int w = bmp.Width, h = bmp.Height;
            int maskStride = ((w + 31) / 32) * 4;
            int xorSize = w * 4 * h;
            int andSize = maskStride * h;
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                bw.Write(40);
                bw.Write(w);
                bw.Write(h * 2);
                bw.Write((short)1);
                bw.Write((short)32);
                bw.Write(0);
                bw.Write(xorSize + andSize);
                bw.Write(0);
                bw.Write(0);
                bw.Write(0);
                bw.Write(0);
                for (int y = h - 1; y >= 0; y--)
                {
                    for (int x = 0; x < w; x++)
                    {
                        Color c = bmp.GetPixel(x, y);
                        bw.Write(c.B);
                        bw.Write(c.G);
                        bw.Write(c.R);
                        bw.Write(c.A);
                    }
                }
                bw.Write(new byte[andSize]);
                return ms.ToArray();
            }
        }

        /// <summary>生成多尺寸（16~128px）角色头像 ICO 数据</summary>
        private static byte[] BuildHeadIconBytes()
        {
            int[] sizes = new int[] { 16, 20, 24, 32, 40, 48, 64, 128 };
            List<byte[]> images = new List<byte[]>();
            for (int i = 0; i < sizes.Length; i++)
            {
                using (Bitmap bmp = RenderHead(sizes[i]))
                    images.Add(EncodeDib(bmp));
            }
            using (MemoryStream ms = new MemoryStream())
            using (BinaryWriter bw = new BinaryWriter(ms))
            {
                bw.Write((short)0);
                bw.Write((short)1);
                bw.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    int s = sizes[i];
                    bw.Write((byte)(s >= 256 ? 0 : s));
                    bw.Write((byte)(s >= 256 ? 0 : s));
                    bw.Write((byte)0);
                    bw.Write((byte)0);
                    bw.Write((short)1);
                    bw.Write((short)32);
                    bw.Write(images[i].Length);
                    bw.Write(offset);
                    offset += images[i].Length;
                }
                for (int i = 0; i < images.Count; i++) bw.Write(images[i]);
                return ms.ToArray();
            }
        }

        /// <summary>用角色头部生成多尺寸应用/窗体图标</summary>
        public static Icon CreateHeadIcon()
        {
            byte[] ico = BuildHeadIconBytes();
            using (MemoryStream ms = new MemoryStream(ico))
                return new Icon(ms);
        }

        /// <summary>用角色头部生成托盘图标</summary>
        public static Icon CreateTrayIcon()
        {
            return CreateHeadIcon();
        }
    }
}
