using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace MinishMaker.Core
{
    /// <summary>
    /// Aseprite's own files (.aseprite and .ase), with layers. Writes a picture as a file with one layer, and reads what is seen of the first frame. The
    /// format is described in docs/ase-file-specs.md of Aseprite.
    /// </summary>
    public class AseFile
    {
        public Bitmap Picture;
        public int Layers;       // those with pictures, hidden ones too
        /// <summary>Something in it, such as a blend mode or a tilemap, is only right when Aseprite itself puts the layers together.</summary>
        public bool Special;

        class Layer { public int Flags, Kind, Level, Blend, Opacity; public bool Seen; }
        class Cel { public int Layer, X, Y, W, H, Opacity, Z; public byte[] Dots; }

        public static bool Is(byte[] file) { return file.Length > 128 && file[4] == 0xE0 && file[5] == 0xA5; }

        // ---- writing

        /// <summary>The colors become Aseprite's palette.</summary>
        public static byte[] Write(Bitmap picture, IEnumerable<Color> colors, string layer)
        {
            int w = picture.Width, h = picture.Height;
            var px = Sprites.Read(picture);
            var dots = new byte[px.Length * 4];
            for (int i = 0; i < px.Length; i++)
            {
                var c = Color.FromArgb(px[i]);
                if (c.A < 128) continue;
                dots[i * 4] = c.R; dots[i * 4 + 1] = c.G; dots[i * 4 + 2] = c.B; dots[i * 4 + 3] = 255;
            }
            var palette = colors.Select(c => Color.FromArgb(c.R, c.G, c.B)).Distinct().Take(256).ToList();
            if (palette.Count == 0) palette.Add(Color.Black);
            var chunks = new List<byte[]>
            {
                // No color profile: Aseprite takes it as sRGB then, and older versions and LibreSprite would show a warning about one.
                Chunk(0x2019, b =>
                {
                    b.Write(palette.Count); b.Write(0); b.Write(palette.Count - 1); b.Write(new byte[8]);
                    foreach (var c in palette) { b.Write((ushort)0); b.Write(c.R); b.Write(c.G); b.Write(c.B); b.Write((byte)255); }
                }),
                Chunk(0x2004, b =>
                {
                    b.Write((ushort)3); // visible, and can be drawn on
                    b.Write(new byte[10]);
                    b.Write((byte)255); b.Write(new byte[3]);
                    var name = Encoding.UTF8.GetBytes(layer);
                    b.Write((ushort)name.Length); b.Write(name);
                }),
                Chunk(0x2005, b =>
                {
                    b.Write(new byte[6]); b.Write((byte)255); b.Write((ushort)2); b.Write(new byte[7]);
                    b.Write((ushort)w); b.Write((ushort)h); b.Write(Zip(dots));
                })
            };
            using (var s = new MemoryStream())
            using (var b = new BinaryWriter(s))
            {
                int frame = 16 + chunks.Sum(c => c.Length);
                b.Write(128 + frame); b.Write((ushort)0xA5E0); b.Write((ushort)1); b.Write((ushort)w); b.Write((ushort)h); b.Write((ushort)32);
                b.Write(1); b.Write((ushort)100); b.Write(new byte[12]); b.Write((ushort)palette.Count); b.Write((byte)1); b.Write((byte)1);
                b.Write(0); b.Write((ushort)8); b.Write((ushort)8); b.Write(new byte[84]);
                b.Write(frame); b.Write((ushort)0xF1FA); b.Write((ushort)chunks.Count); b.Write((ushort)100); b.Write((ushort)0); b.Write(chunks.Count);
                foreach (var c in chunks) b.Write(c);
                b.Flush();
                return s.ToArray();
            }
        }

        static byte[] Chunk(int kind, Action<BinaryWriter> fill)
        {
            using (var s = new MemoryStream())
            using (var b = new BinaryWriter(s))
            {
                b.Write(0); b.Write((ushort)kind);
                fill(b);
                b.Seek(0, SeekOrigin.Begin);
                b.Write((int)s.Length);
                b.Flush();
                return s.ToArray();
            }
        }

        static byte[] Zip(byte[] data)
        {
            using (var s = new MemoryStream())
            {
                s.WriteByte(0x78); s.WriteByte(0x9C);
                using (var d = new DeflateStream(s, CompressionMode.Compress, true)) d.Write(data, 0, data.Length);
                uint a = 1, b = 0;
                foreach (byte v in data) { a = (a + v) % 65521; b = (b + a) % 65521; }
                foreach (uint v in new[] { b >> 8, b, a >> 8, a }) s.WriteByte((byte)v);
                return s.ToArray();
            }
        }

        // ---- reading

        /// <summary>Throws InvalidDataException if this is not such a file, or not all of it.</summary>
        public static AseFile Read(byte[] file)
        {
            try { return Parse(file); }
            catch (Exception e)
            {
                if (e is ArgumentException || e is IndexOutOfRangeException || e is OverflowException || e is EndOfStreamException) throw new InvalidDataException("This Aseprite file can't be read.", e);
                throw;
            }
        }

        static AseFile Parse(byte[] f)
        {
            Func<int, int> u16 = a => BitConverter.ToUInt16(f, a), s16 = a => BitConverter.ToInt16(f, a), i32 = a => BitConverter.ToInt32(f, a);
            if (!Is(f) || i32(0) > f.Length) throw new InvalidDataException("This is not a whole Aseprite file.");
            int w = u16(8), h = u16(10), depth = u16(12) / 8, flags = i32(14), clear = f[28];
            if (w == 0 || h == 0 || depth != 1 && depth != 2 && depth != 4) throw new InvalidDataException("This Aseprite file has no picture.");
            var made = new AseFile();
            var layers = new List<Layer>();
            var cels = new List<Cel>();
            var palette = new Color[256];
            bool newPalette = false;
            int count = i32(128 + 12), at = 128 + 16;
            if (count == 0) count = u16(128 + 6);
            for (int n = 0; n < count; n++)
            {
                int size = i32(at), kind = u16(at + 4), p = at + 6;
                if (size < 6) throw new InvalidDataException("This Aseprite file is broken.");
                if (kind == 0x2004)
                {
                    var l = new Layer { Flags = u16(p), Kind = u16(p + 2), Level = u16(p + 4), Blend = u16(p + 10), Opacity = (flags & 1) != 0 ? f[p + 12] : 255 };
                    if (l.Kind == 1 && (flags & 2) == 0) { l.Opacity = 255; l.Blend = 0; } // groups only have them in newer files
                    l.Seen = (l.Flags & 1) != 0 && (l.Flags & 64) == 0; // a reference layer is never part of the picture
                    var group = layers.LastOrDefault(q => q.Level < l.Level);
                    if (l.Level > 0 && group != null)
                    {
                        l.Seen &= group.Seen;
                        l.Opacity = l.Opacity * group.Opacity / 255;
                        if (group.Blend != 0) l.Blend = group.Blend;
                    }
                    if (l.Kind != 1) made.Layers++;
                    layers.Add(l);
                }
                else if (kind == 0x2005)
                {
                    var c = new Cel { Layer = u16(p), X = s16(p + 2), Y = s16(p + 4), Opacity = f[p + 6], Z = s16(p + 9) };
                    int type = u16(p + 7);
                    if (type == 3 && layers[c.Layer].Seen) made.Special = true;
                    if (type == 0 || type == 2)
                    {
                        c.W = u16(p + 16); c.H = u16(p + 18);
                        c.Dots = new byte[c.W * c.H * depth];
                        if (type == 0) Array.Copy(f, p + 20, c.Dots, 0, c.Dots.Length);
                        else
                            using (var d = new DeflateStream(new MemoryStream(f, p + 22, at + size - p - 22), CompressionMode.Decompress))
                                for (int got = 0, more; got < c.Dots.Length; got += more)
                                    if ((more = d.Read(c.Dots, got, c.Dots.Length - got)) == 0) throw new InvalidDataException("This Aseprite file is broken.");
                        cels.Add(c);
                    }
                }
                else if (kind == 0x2019)
                {
                    newPalette = true;
                    int first = i32(p + 4), last = i32(p + 8), q = p + 20;
                    for (int i = first; i <= last; i++)
                    {
                        int named = u16(q);
                        if (i < 256) palette[i] = Color.FromArgb(f[q + 5], f[q + 2], f[q + 3], f[q + 4]);
                        q += 6;
                        if ((named & 1) != 0) q += 2 + u16(q);
                    }
                }
                else if ((kind == 0x0004 || kind == 0x0011) && !newPalette)
                {
                    int i = 0, q = p + 2;
                    for (int packets = u16(p); packets > 0; packets--)
                    {
                        i += f[q];
                        int many = f[q + 1] == 0 ? 256 : f[q + 1];
                        q += 2;
                        for (; many > 0; many--, q += 3, i++)
                        {
                            Func<int, int> part = v => kind == 4 ? v : v * 255 / 63;
                            if (i < 256) palette[i] = Color.FromArgb(part(f[q]), part(f[q + 1]), part(f[q + 2]));
                        }
                    }
                }
                at += size;
            }

            // From the back to the front.
            var to = new double[w * h * 4]; // red, green and blue, and how much is covered
            foreach (var c in cels.Where(c => layers[c.Layer].Seen).OrderBy(c => c.Layer + c.Z).ThenBy(c => c.Z))
            {
                var l = layers[c.Layer];
                if (l.Blend != 0) made.Special = true;
                double strength = l.Opacity / 255.0 * c.Opacity / 255.0;
                for (int i = 0; i < c.W * c.H; i++)
                {
                    int x = c.X + i % c.W, y = c.Y + i / c.W, q = i * depth;
                    if (x < 0 || y < 0 || x >= w || y >= h) continue;
                    Color v;
                    if (depth == 4) v = Color.FromArgb(c.Dots[q + 3], c.Dots[q], c.Dots[q + 1], c.Dots[q + 2]);
                    else if (depth == 2) v = Color.FromArgb(c.Dots[q + 1], c.Dots[q], c.Dots[q], c.Dots[q]);
                    else if (c.Dots[q] == clear && (l.Flags & 8) == 0) continue;
                    else v = palette[c.Dots[q]];
                    double a = v.A / 255.0 * strength;
                    if (a <= 0) continue;
                    int t = (y * w + x) * 4;
                    double under = to[t + 3] * (1 - a), all = a + under;
                    to[t] = (v.R * a + to[t] * under) / all;
                    to[t + 1] = (v.G * a + to[t + 1] * under) / all;
                    to[t + 2] = (v.B * a + to[t + 2] * under) / all;
                    to[t + 3] = all;
                }
            }
            var px = new int[w * h];
            for (int i = 0; i < px.Length; i++)
                if (to[i * 4 + 3] > 0) px[i] = Color.FromArgb((int)Math.Round(to[i * 4 + 3] * 255), (int)Math.Round(to[i * 4]), (int)Math.Round(to[i * 4 + 1]), (int)Math.Round(to[i * 4 + 2])).ToArgb();
            made.Picture = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            var data = made.Picture.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            for (int y = 0; y < h; y++) Marshal.Copy(px, y * w, new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), w);
            made.Picture.UnlockBits(data);
            return made;
        }
    }
}
