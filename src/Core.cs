/*
 * RE4R Skin Packer - Core
 * Procesa imagenes (albedo / mapa de normales) y genera texturas .tex para
 * RE Engine (Resident Evil 4 Remake) y un mod listo (carpeta + .zip).
 *
 * Formato de los buffers de imagen: BGRA (32bpp, alfa recto), fila 0 = arriba.
 */
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace SkinPacker
{
    // Localizacion minima: ingles (predeterminado) y espanol.
    public static class Loc
    {
        public static string Language = "en"; // "en" (default) | "es"
        public static bool IsSpanish { get { return string.Equals(Language, "es", StringComparison.OrdinalIgnoreCase); } }
        public static string T(string en, string es) { return IsSpanish ? es : en; }
        public static string F(string en, string es, params object[] args) { return string.Format(IsSpanish ? es : en, args); }

        public static string SettingsPath
        {
            get { return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RE4R_SkinPacker"), "settings.ini"); }
        }
        public static void LoadSettings()
        {
            try
            {
                if (!File.Exists(SettingsPath)) return;
                foreach (string line in File.ReadAllLines(SettingsPath))
                {
                    string[] p = line.Split(new char[] { '=' }, 2);
                    if (p.Length == 2 && p[0].Trim().Equals("lang", StringComparison.OrdinalIgnoreCase))
                    {
                        string v = p[1].Trim().ToLowerInvariant();
                        if (v == "es" || v == "en") Language = v;
                    }
                }
            }
            catch { }
        }
        public static void SaveLanguage(string lang)
        {
            try
            {
                string path = SettingsPath;
                string dir = Path.GetDirectoryName(path);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, "lang=" + (lang == "es" ? "es" : "en") + "\r\n");
            }
            catch { }
        }
    }

    public class ImageData
    {
        public int W, H;
        public byte[] Bgra; // len = W*H*4
    }

    public static class ImageIO
    {
        static byte[] ReadBgra(Bitmap bmp)
        {
            int w = bmp.Width, h = bmp.Height;
            var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var buf = new byte[w * h * 4];
            try
            {
                for (int y = 0; y < h; y++)
                    Marshal.Copy(IntPtr.Add(bd.Scan0, y * bd.Stride), buf, y * w * 4, w * 4);
            }
            finally { bmp.UnlockBits(bd); }
            return buf;
        }

        public static ImageData Load(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                throw new Exception(Loc.T("File not found: ", "No existe el archivo: ") + path);
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".tga") return LoadTga(path);
            try
            {
                using (var src = new Bitmap(path))
                {
                    int w = src.Width, h = src.Height;
                    if (w > 8192 || h > 8192)
                        throw new Exception(Loc.T("Image too large (", "Imagen demasiado grande (") + w + "x" + h + "); maximo 8192x8192.");
                    if (w <= 0 || h <= 0) throw new Exception("Dimensiones invalidas.");
                    using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb))
                    {
                        using (var g = Graphics.FromImage(bmp))
                        {
                            g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                            g.DrawImage(src, new Rectangle(0, 0, w, h), 0, 0, w, h, GraphicsUnit.Pixel);
                        }
                        var d = new ImageData();
                        d.W = w; d.H = h; d.Bgra = ReadBgra(bmp);
                        return d;
                    }
                }
            }
            catch (Exception ex)
            {
                throw new Exception(Loc.T("Could not read image '", "No se pudo leer la imagen '") + Path.GetFileName(path) + "': " + ex.Message);
            }
        }

        static ImageData LoadTga(string path)
        {
            byte[] b = File.ReadAllBytes(path);
            if (b.Length < 18) throw new Exception(Loc.T("Invalid TGA.", "TGA invalido."));
            int idLen = b[0], cmType = b[1], type = b[2];
            int w = b[12] | (b[13] << 8), h = b[14] | (b[15] << 8);
            int bpp = b[16], desc = b[17];
            if (w <= 0 || h <= 0) throw new Exception(Loc.T("TGA with invalid dimensions.", "TGA con dimensiones invalidas."));
            if (w > 8192 || h > 8192) throw new Exception(Loc.T("TGA too large (max 8192x8192).", "TGA demasiado grande (max 8192x8192)."));
            if (cmType != 0 || (type != 2 && type != 3 && type != 10 && type != 11))
                throw new Exception(Loc.T("TGA not supported (only truecolor/grayscale, no palette).", "TGA no soportado (solo truecolor/grayscale, sin paleta)."));
            int bytesPP = (bpp + 7) / 8;
            if ((type == 2 || type == 10) && bpp != 24 && bpp != 32) throw new Exception(Loc.T("TGA: only 24/32-bit.", "TGA: solo 24/32 bits."));
            if ((type == 3 || type == 11) && bpp != 8) throw new Exception(Loc.T("TGA: grayscale only 8-bit.", "TGA: gris solo 8 bits."));
            bool rle = (type >= 10);
            int total = w * h;
            int rawLen = total * bytesPP;
            byte[] raw = new byte[rawLen];
            int pos = 18 + idLen;
            if (!rle)
            {
                if (pos + rawLen > b.Length) throw new Exception(Loc.T("Truncated TGA.", "TGA truncado."));
                Array.Copy(b, pos, raw, 0, rawLen);
            }
            else
            {
                int outPos = 0;
                while (outPos < rawLen)
                {
                    if (pos >= b.Length) throw new Exception(Loc.T("Truncated TGA RLE.", "TGA RLE truncado."));
                    int hdr = b[pos++];
                    int cnt = (hdr & 0x7F) + 1;
                    if ((hdr & 0x80) != 0)
                    {
                        if (pos + bytesPP > b.Length) throw new Exception(Loc.T("Truncated TGA RLE.", "TGA RLE truncado."));
                        if (outPos + cnt * bytesPP > rawLen) throw new Exception(Loc.T("Invalid TGA RLE.", "TGA RLE invalido."));
                        for (int i = 0; i < cnt; i++) { Array.Copy(b, pos, raw, outPos, bytesPP); outPos += bytesPP; }
                        pos += bytesPP;
                    }
                    else
                    {
                        int n = cnt * bytesPP;
                        if (pos + n > b.Length || outPos + n > rawLen) throw new Exception(Loc.T("Invalid TGA RLE.", "TGA RLE invalido."));
                        Array.Copy(b, pos, raw, outPos, n);
                        pos += n; outPos += n;
                    }
                }
            }
            bool topOrigin = (desc & 0x20) != 0;
            var d = new ImageData(); d.W = w; d.H = h; d.Bgra = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
            {
                int srcRow = topOrigin ? y : (h - 1 - y);
                for (int x = 0; x < w; x++)
                {
                    int si = (srcRow * w + x) * bytesPP;
                    int di = (y * w + x) * 4;
                    if (bytesPP == 1) { byte v = raw[si]; d.Bgra[di] = v; d.Bgra[di + 1] = v; d.Bgra[di + 2] = v; d.Bgra[di + 3] = 255; }
                    else { d.Bgra[di] = raw[si]; d.Bgra[di + 1] = raw[si + 1]; d.Bgra[di + 2] = raw[si + 2]; d.Bgra[di + 3] = bytesPP == 4 ? raw[si + 3] : (byte)255; }
                }
            }
            return d;
        }

        public static void SavePng(ImageData img, string path)
        {
            using (var bmp = new Bitmap(img.W, img.H, PixelFormat.Format32bppArgb))
            {
                var bd = bmp.LockBits(new Rectangle(0, 0, img.W, img.H), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
                try
                {
                    for (int y = 0; y < img.H; y++)
                        Marshal.Copy(img.Bgra, y * img.W * 4, IntPtr.Add(bd.Scan0, y * bd.Stride), img.W * 4);
                }
                finally { bmp.UnlockBits(bd); }
                bmp.Save(path, ImageFormat.Png);
            }
        }

        // Guarda una mascara de 8 bits como PNG gris indexado (ocupa mucho menos que RGBA).
        public static void SaveMaskPng(byte[] mask, int w, int h, string path)
        {
            using (var bmp = new Bitmap(w, h, PixelFormat.Format8bppIndexed))
            {
                ColorPalette pal = bmp.Palette;
                for (int i = 0; i < 256; i++) pal.Entries[i] = Color.FromArgb(i, i, i);
                bmp.Palette = pal;
                var bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format8bppIndexed);
                try
                {
                    for (int y = 0; y < h; y++) Marshal.Copy(mask, y * w, IntPtr.Add(bd.Scan0, y * bd.Stride), w);
                }
                finally { bmp.UnlockBits(bd); }
                bmp.Save(path, ImageFormat.Png);
            }
        }

        // Carga una mascara: admite PNG RGBA con ceros en RGB y el alfa en A (formato antiguo)
        // o PNG en escala de grises (el valor esta en R).
        public static byte[] LoadAlphaChannel(string path, int expectW, int expectH)
        {
            ImageData img = Load(path);
            if (img.W != expectW || img.H != expectH)
                throw new Exception(Loc.T("Alpha mask with unexpected dimensions: ", "Mascara alfa con dimensiones inesperadas: ") + img.W + "x" + img.H);
            int n = img.W * img.H;
            int nonOpaque = 0, nonZeroRgb = 0;
            for (int k = 0; k < n; k++)
            {
                int i = k * 4;
                if (img.Bgra[i + 3] != 255) nonOpaque++;
                if (img.Bgra[i] != 0 || img.Bgra[i + 1] != 0 || img.Bgra[i + 2] != 0) nonZeroRgb++;
            }
            byte[] a = new byte[n];
            if (nonOpaque == 0 && nonZeroRgb > 0)
            {
                // PNG en escala de grises
                for (int k = 0; k < n; k++) a[k] = img.Bgra[k * 4 + 2];
            }
            else
            {
                // PNG RGBA con alfa real (o mascara toda 255 con RGB=0)
                for (int k = 0; k < n; k++) a[k] = img.Bgra[k * 4 + 3];
            }
            return a;
        }

        public static Bitmap MakeBitmap(ImageData img)
        {
            var bmp = new Bitmap(img.W, img.H, PixelFormat.Format32bppArgb);
            var bd = bmp.LockBits(new Rectangle(0, 0, img.W, img.H), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try { for (int y = 0; y < img.H; y++) Marshal.Copy(img.Bgra, y * img.W * 4, IntPtr.Add(bd.Scan0, y * bd.Stride), img.W * 4); }
            finally { bmp.UnlockBits(bd); }
            return bmp;
        }
    }

    public static class Resampler
    {
        static double Sinc(double x) { if (Math.Abs(x) < 1e-9) return 1.0; double p = Math.PI * x; return Math.Sin(p) / p; }
        static double Lanczos3(double x) { if (Math.Abs(x) >= 3.0) return 0.0; return Sinc(x) * Sinc(x / 3.0); }
        static double ClampD(double v, int max) { if (v < 0) return 0; if (v > max) return max; return v; }
        public static byte ClampByte(double v) { if (v < 0) return 0; if (v > 255) return 255; return (byte)Math.Round(v); }

        // Redimensionado Lanczos3 sobre los valores numericos en crudo de los 4 canales (BGRA).
        public static ImageData ResizeLanczos(ImageData src, int W, int H)
        {
            if (src.W == W && src.H == H)
            {
                var copy = new ImageData(); copy.W = W; copy.H = H; copy.Bgra = (byte[])src.Bgra.Clone(); return copy;
            }
            int w = src.W, h = src.H;
            double sx = (double)w / W, sy = (double)h / H;
            int W4 = W * 4;
            double[] tmp = new double[h * W * 4];
            double[][] wx = new double[W][]; int[][] ix = new int[W][];
            for (int X = 0; X < W; X++)
            {
                double c = (X + 0.5) * sx - 0.5;
                int j0 = (int)Math.Floor(c - 3 * sx), j1 = (int)Math.Ceiling(c + 3 * sx);
                int n = j1 - j0 + 1; var ww = new double[n]; var jj = new int[n]; double sum = 0;
                for (int k = 0; k < n; k++)
                {
                    int j = j0 + k; double wt = Lanczos3((j - c) / sx); ww[k] = wt;
                    jj[k] = Math.Min(w - 1, Math.Max(0, j)); sum += wt;
                }
                for (int k = 0; k < n; k++) ww[k] /= sum;
                wx[X] = ww; ix[X] = jj;
            }
            byte[] srcBuf = src.Bgra;
            for (int y = 0; y < h; y++)
            {
                int rowBase = y * w * 4;
                for (int X = 0; X < W; X++)
                {
                    double b = 0, g = 0, r = 0, a = 0;
                    var ww = wx[X]; var jj = ix[X];
                    for (int k = 0; k < jj.Length; k++)
                    {
                        int i = rowBase + jj[k] * 4; double wt = ww[k];
                        b += srcBuf[i] * wt; g += srcBuf[i + 1] * wt; r += srcBuf[i + 2] * wt; a += srcBuf[i + 3] * wt;
                    }
                    int o = y * W4 + X * 4;
                    tmp[o] = ClampD(b, 255); tmp[o + 1] = ClampD(g, 255); tmp[o + 2] = ClampD(r, 255); tmp[o + 3] = ClampD(a, 255);
                }
            }
            double[][] wy = new double[H][]; int[][] iy = new int[H][];
            for (int Y = 0; Y < H; Y++)
            {
                double c = (Y + 0.5) * sy - 0.5;
                int j0 = (int)Math.Floor(c - 3 * sy), j1 = (int)Math.Ceiling(c + 3 * sy);
                int n = j1 - j0 + 1; var ww = new double[n]; var jj = new int[n]; double sum = 0;
                for (int k = 0; k < n; k++)
                {
                    int j = j0 + k; double wt = Lanczos3((j - c) / sy); ww[k] = wt;
                    jj[k] = Math.Min(h - 1, Math.Max(0, j)); sum += wt;
                }
                for (int k = 0; k < n; k++) ww[k] /= sum;
                wy[Y] = ww; iy[Y] = jj;
            }
            var res = new ImageData(); res.W = W; res.H = H; res.Bgra = new byte[W * H * 4];
            for (int Y = 0; Y < H; Y++)
            {
                var ww = wy[Y]; var jj = iy[Y];
                for (int X = 0; X < W; X++)
                {
                    double b = 0, g = 0, r = 0, a = 0;
                    for (int k = 0; k < jj.Length; k++)
                    {
                        int i = jj[k] * W4 + X * 4; double wt = ww[k];
                        b += tmp[i] * wt; g += tmp[i + 1] * wt; r += tmp[i + 2] * wt; a += tmp[i + 3] * wt;
                    }
                    int o = Y * W4 + X * 4;
                    res.Bgra[o] = (byte)Math.Round(ClampD(b, 255)); res.Bgra[o + 1] = (byte)Math.Round(ClampD(g, 255));
                    res.Bgra[o + 2] = (byte)Math.Round(ClampD(r, 255)); res.Bgra[o + 3] = (byte)Math.Round(ClampD(a, 255));
                }
            }
            return res;
        }
    }

    public static class NormalOps
    {
        public static void NormalizeInPlace(ImageData img, bool flipG, byte[] alphaMask,
            out int negCount, out int clampCount, out double avgLenBefore, out double minNz)
        {
            int w = img.W, h = img.H, n = w * h; byte[] p = img.Bgra;
            negCount = 0; clampCount = 0; double sumLen = 0; minNz = 9;
            for (int k = 0; k < n; k++)
            {
                int i = k * 4;
                double b = p[i], g = p[i + 1], r = p[i + 2];
                double nx = (r / 255.0) * 2 - 1, ny = (g / 255.0) * 2 - 1, nz = (b / 255.0) * 2 - 1;
                if (flipG) ny = -ny;
                sumLen += Math.Sqrt(nx * nx + ny * ny + nz * nz);
                if (nz < 0) negCount++;
                if (nz < 0.05) { nz = 0.05; clampCount++; }
                double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                nx /= len; ny /= len; nz /= len;
                if (nz < minNz) minNz = nz;
                p[i] = Resampler.ClampByte((nz * 0.5 + 0.5) * 255.0);
                p[i + 1] = Resampler.ClampByte((ny * 0.5 + 0.5) * 255.0);
                p[i + 2] = Resampler.ClampByte((nx * 0.5 + 0.5) * 255.0);
                p[i + 3] = alphaMask != null ? alphaMask[k] : (byte)255;
            }
            avgLenBefore = sumLen / n;
        }

        public static ImageData MakeFlat(int w, int h, byte[] alphaMask)
        {
            var img = new ImageData(); img.W = w; img.H = h; img.Bgra = new byte[w * h * 4];
            for (int k = 0; k < w * h; k++)
            {
                int i = k * 4;
                img.Bgra[i] = 255; img.Bgra[i + 1] = 128; img.Bgra[i + 2] = 128;
                img.Bgra[i + 3] = alphaMask != null ? alphaMask[k] : (byte)255;
            }
            return img;
        }

        static double[,] GaussianBlur(double[,] src, int w, int h, double sigma)
        {
            int r = (int)Math.Ceiling(3 * sigma);
            double[] k = new double[2 * r + 1]; double sum = 0;
            for (int i = -r; i <= r; i++) { k[i + r] = Math.Exp(-(i * i) / (2 * sigma * sigma)); sum += k[i + r]; }
            for (int i = 0; i < k.Length; i++) k[i] /= sum;
            double[,] t = new double[w, h]; double[,] d = new double[w, h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    double v = 0;
                    for (int i = -r; i <= r; i++) { int xx = Math.Min(w - 1, Math.Max(0, x + i)); v += src[y, xx] * k[i + r]; }
                    t[y, x] = v;
                }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    double v = 0;
                    for (int i = -r; i <= r; i++) { int yy = Math.Min(h - 1, Math.Max(0, y + i)); v += t[yy, x] * k[i + r]; }
                    d[y, x] = v;
                }
            return d;
        }

        // Normal a partir de la luminancia de la albedo (aproximacion), en convencion DirectX (Y-).
        public static ImageData FromAlbedo(ImageData albedo, byte[] alphaMask, double sigma, double strength)
        {
            int w = albedo.W, h = albedo.H;
            var lum = new double[w, h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4;
                    lum[y, x] = 0.2126 * albedo.Bgra[i + 2] + 0.7152 * albedo.Bgra[i + 1] + 0.0722 * albedo.Bgra[i];
                }
            var bl = GaussianBlur(lum, w, h, sigma);
            var img = new ImageData(); img.W = w; img.H = h; img.Bgra = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
            {
                int yu = Math.Max(0, y - 1), yd = Math.Min(h - 1, y + 1);
                for (int x = 0; x < w; x++)
                {
                    int xl = Math.Max(0, x - 1), xr = Math.Min(w - 1, x + 1);
                    double gx = (bl[yu, xr] + 2 * bl[y, xr] + bl[yd, xr] - bl[yu, xl] - 2 * bl[y, xl] - bl[yd, xl]) / 8.0;
                    double gy = (bl[yd, xl] + 2 * bl[yd, x] + bl[yd, xr] - bl[yu, xl] - 2 * bl[yu, x] - bl[yu, xr]) / 8.0;
                    double nx = -gx * strength / 255.0;
                    double ny = -gy * strength / 255.0;
                    double len = Math.Sqrt(nx * nx + ny * ny + 1.0);
                    nx /= len; ny /= len; double nz = 1.0 / len;
                    int k = y * w + x, i = k * 4;
                    img.Bgra[i] = Resampler.ClampByte((nz * 0.5 + 0.5) * 255.0);
                    img.Bgra[i + 1] = Resampler.ClampByte((ny * 0.5 + 0.5) * 255.0);
                    img.Bgra[i + 2] = Resampler.ClampByte((nx * 0.5 + 0.5) * 255.0);
                    img.Bgra[i + 3] = alphaMask != null ? alphaMask[k] : (byte)255;
                }
            }
            return img;
        }

        // Detecta la convencion del mapa de normales (solo valor Sign).
        public class ConvInfo
        {
            public bool FlipG;
            public string Summary;
            public double CorrGL, CorrDX, CorrR, Curl;
            public int GradSamples, CurlSamples;
        }

        public static ConvInfo Detect(ImageData nrmr, ImageData badgeAlbedo, int mode)
        {
            int w = nrmr.W, h = nrmr.H;
            double[] rr, gg;
            // Para que el test de curl no dependa de la resolucion, si el mapa es grande
            // se promedia en bloques hasta ~512 px antes de calcular las derivadas.
            if (Math.Max(w, h) > 512)
            {
                int f = (Math.Max(w, h) + 511) / 512;
                int W = w / f, H = h / f;
                if (W >= 8 && H >= 8)
                {
                    rr = new double[W * H]; gg = new double[W * H];
                    double inv = 1.0 / (f * f);
                    for (int y = 0; y < H; y++)
                        for (int x = 0; x < W; x++)
                        {
                            double sr = 0, sg = 0;
                            for (int dy = 0; dy < f; dy++)
                                for (int dx = 0; dx < f; dx++)
                                {
                                    int i = ((y * f + dy) * w + (x * f + dx)) * 4;
                                    sg += nrmr.Bgra[i + 1]; sr += nrmr.Bgra[i + 2];
                                }
                            int k = y * W + x; rr[k] = sr * inv; gg[k] = sg * inv;
                        }
                    w = W; h = H;
                }
                else { rr = new double[w * h]; gg = new double[w * h]; for (int k = 0; k < w * h; k++) { rr[k] = nrmr.Bgra[k * 4 + 2]; gg[k] = nrmr.Bgra[k * 4 + 1]; } }
            }
            else
            {
                rr = new double[w * h]; gg = new double[w * h];
                for (int k = 0; k < w * h; k++) { rr[k] = nrmr.Bgra[k * 4 + 2]; gg[k] = nrmr.Bgra[k * 4 + 1]; }
            }
            // test de curl
            double s1 = 0, s2 = 0, s3 = 0; int nCurl = 0;
            for (int y = 2; y < h - 2; y++)
                for (int x = 2; x < w - 2; x++)
                {
                    int k = y * w + x;
                    double ry = (rr[k + w] - rr[k - w]) / 2.0, gx = (gg[k + 1] - gg[k - 1]) / 2.0;
                    if (Math.Abs(ry) + Math.Abs(gx) < 2.0) continue;
                    s1 += ry * gx; s2 += ry * ry; s3 += gx * gx; nCurl++;
                }
            double curl = (s2 > 0 && s3 > 0) ? s1 / Math.Sqrt(s2 * s3) : 0;

            double cGL = 0, cDX = 0, cR = 0; int nGrad = 0;
            if (badgeAlbedo != null && badgeAlbedo.W == w && badgeAlbedo.H == h)
            {
                int aw = badgeAlbedo.W, ah = badgeAlbedo.H;
                var lum = new double[aw, ah];
                for (int y = 0; y < ah; y++)
                    for (int x = 0; x < aw; x++)
                    {
                        int i = (y * aw + x) * 4;
                        lum[y, x] = 0.2126 * badgeAlbedo.Bgra[i + 2] + 0.7152 * badgeAlbedo.Bgra[i + 1] + 0.0722 * badgeAlbedo.Bgra[i];
                    }
                double sngy = 0, sgy2 = 0, sng2 = 0, snrgx = 0, sgx2 = 0, snr2 = 0;
                for (int y = 2; y < ah - 2; y++)
                    for (int x = 2; x < aw - 2; x++)
                    {
                        double gx = (lum[y, x + 1] - lum[y, x - 1]) / 2.0;
                        double gy = (lum[y + 1, x] - lum[y - 1, x]) / 2.0;
                        if (Math.Sqrt(gx * gx + gy * gy) < 8.0) continue;
                        int k = y * w + x; double ng = gg[k] - 127.5, nr = rr[k] - 127.5;
                        sngy += ng * gy; sgy2 += gy * gy; sng2 += ng * ng;
                        snrgx += nr * (-gx); sgx2 += gx * gx; snr2 += nr * nr; nGrad++;
                    }
                if (nGrad > 0 && sng2 > 0 && sgy2 > 0 && snr2 > 0 && sgx2 > 0)
                {
                    cGL = sngy / Math.Sqrt(sng2 * sgy2);
                    cDX = -cGL;
                    cR = snrgx / Math.Sqrt(snr2 * sgx2);
                }
            }

            bool gl = false; string basis;
            if (mode == 1) { gl = false; basis = Loc.T("forced by user", "forzada por el usuario"); }
            else if (mode == 2) { gl = true; basis = Loc.T("forced by user", "forzada por el usuario"); }
            else if (badgeAlbedo != null && nGrad >= 500 && Math.Abs(cGL) >= 0.12)
            {
                gl = cGL > 0; basis = Loc.T("correlation with albedo", "correlacion con la albedo");
            }
            else if (nCurl >= 500 && Math.Abs(curl) >= 0.10)
            {
                gl = curl < 0; basis = Loc.T("curl test", "test de curl");
            }
            else { gl = false; basis = Loc.T("undetermined (assuming DirectX)", "indeterminada (se asume DirectX)"); }

            var info = new ConvInfo();
            info.FlipG = gl; info.CorrGL = cGL; info.CorrDX = cDX; info.CorrR = cR; info.Curl = curl; info.GradSamples = nGrad; info.CurlSamples = nCurl;
            var ci = CultureInfo.InvariantCulture;
            info.Summary = string.Format(ci,
                Loc.T("Detected convention: {0} ({1}) -> {2} | corr(G,+dL/dy)={3:F3}, corr(G,-dL/dy)={4:F3}, corr(R,-dL/dx)={5:F3}, curl={6:F3} (n={7}/{8})", "Convencion detectada: {0} ({1}) -> {2} | corr(G,+dL/dy)={3:F3}, corr(G,-dL/dy)={4:F3}, corr(R,-dL/dx)={5:F3}, curl={6:F3} (n={7}/{8})"),
                gl ? "OpenGL (Y+)" : "DirectX (Y-)", basis,
                gl ? Loc.T("G will be flipped", "se invierte G") : Loc.T("G is left unchanged", "no se toca G"), cGL, cDX, cR, curl, nGrad, nCurl);
            return info;
        }
    }

    public class SlotDef
    {
        public string Key;
        public string DisplayName;
        public string Kind; // "albedo" | "nrmr" | "linear"
        public int TargetW, TargetH, Mips, Dxgi;
        public string DdsFormat;
        public string HeaderFile; // nombre dentro de templates\ (built-in) o ruta absoluta (custom)
        public string AlphaFile;  // null => opaco; nombre en templates\ (built-in) o ruta absoluta (custom)
        public string AlphaLabel;
        public string FormatLabel;
        // ranuras personalizadas / genericas
        public bool IsCustom;
        public bool Locked;       // ranura de un preset: no se puede eliminar desde la pestana de presets
        public string RelDir;     // carpeta relativa a natives\ (ej. stm\_chainsaw\character\...)
        public string FileName;   // nombre de archivo original (ej. cha002_01_jacket_albd.tex.143221013)
        public string SourcePath; // .tex original usado como plantilla (informativo)
    }

    public class CustomSlotRequest
    {
        public SlotDef Def;
        public string ImagePath;
        public int ConvMode; // 0 auto, 1 forzar DirectX, 2 forzar OpenGL
    }

    public static class DdsFormats
    {
        static readonly Dictionary<int, string> map = CreateMap();
        static Dictionary<int, string> CreateMap()
        {
            var m = new Dictionary<int, string>();
            m[2] = "R32G32B32A32_FLOAT"; m[10] = "R16G16B16A16_FLOAT";
            m[28] = "R8G8B8A8_UNORM"; m[29] = "R8G8B8A8_UNORM_SRGB";
            m[41] = "R32_FLOAT"; m[49] = "R8G8_UNORM"; m[56] = "R16_UNORM"; m[61] = "R8_UNORM";
            m[71] = "BC1_UNORM"; m[72] = "BC1_UNORM_SRGB";
            m[74] = "BC2_UNORM"; m[75] = "BC2_UNORM_SRGB";
            m[77] = "BC3_UNORM"; m[78] = "BC3_UNORM_SRGB";
            m[80] = "BC4_UNORM"; m[81] = "BC4_SNORM";
            m[83] = "BC5_UNORM"; m[84] = "BC5_SNORM";
            m[87] = "B8G8R8A8_UNORM"; m[91] = "B8G8R8A8_UNORM_SRGB";
            m[95] = "BC6H_UF16"; m[96] = "BC6H_SF16";
            m[98] = "BC7_UNORM"; m[99] = "BC7_UNORM_SRGB";
            return m;
        }
        public static string Name(int dxgi) { return map.ContainsKey(dxgi) ? map[dxgi] : null; }
        public static bool Known(int dxgi) { return map.ContainsKey(dxgi); }
        public static bool IsSrgb(int dxgi) { string n = Name(dxgi); return n != null && n.EndsWith("_SRGB"); }
        public static bool IsSrgbFormatName(string name) { return name != null && name.EndsWith("_SRGB"); }
        public static bool HasRgb(int dxgi)
        {
            string n = Name(dxgi);
            if (n == null) return false;
            if (n.StartsWith("R8_UNORM") || n.StartsWith("R8G8_UNORM") || n.StartsWith("R16_UNORM") || n.StartsWith("R32_FLOAT")) return false;
            if (n.StartsWith("BC4_")) return false;
            return true;
        }
        public static bool IsNormalCompatible(int dxgi)
        {
            string n = Name(dxgi);
            if (n == null) return false;
            if (IsSrgb(dxgi)) return false;
            if (!HasRgb(dxgi)) return false;
            return true;
        }

        // bytes por bloque 4x4 para formatos BC (0 si no es BC)
        public static int BlockBytes(int dxgi)
        {
            switch (dxgi)
            {
                case 70: case 71: case 72: case 79: case 80: case 81: return 8;
                case 73: case 74: case 75: case 76: case 77: case 78:
                case 82: case 83: case 84: case 94: case 95: case 96: case 97: case 98: case 99: return 16;
            }
            return 0;
        }
        public static int PixelBytes(int dxgi)
        {
            switch (dxgi)
            {
                case 28: case 29: case 87: case 91: return 4;
                case 49: return 2; case 61: return 1; case 10: return 8; case 2: return 16;
                case 41: return 4; case 56: return 2;
            }
            return 0;
        }
        public static bool IsBlockCompressed(int dxgi) { return BlockBytes(dxgi) > 0; }
        public static int MipSize(int dxgi, int mw, int mh)
        {
            int bb = BlockBytes(dxgi); if (bb > 0) return Math.Max(1, (mw + 3) / 4) * Math.Max(1, (mh + 3) / 4) * bb;
            int pb = PixelBytes(dxgi); if (pb > 0) return mw * mh * pb;
            return -1;
        }
        public static long StandardPayloadSize(int dxgi, int w, int h, int mips)
        {
            long total = 0;
            for (int i = 0; i < mips; i++)
            {
                int mw = Math.Max(1, w >> i), mh = Math.Max(1, h >> i);
                int s = MipSize(dxgi, mw, mh); if (s < 0) return -1; total += s;
            }
            return total;
        }
    }

    public static class KindNames
    {
        public static string Label(string kind)
        {
            if (kind == "albedo") return Loc.T("Albedo / color", "Albedo / color");
            if (kind == "nrmr") return Loc.T("Normal map (DirectX)", "Mapa de normales (DirectX)");
            return Loc.T("Linear copy (mask / other)", "Copia lineal (mascara / otros)");
        }
        public static bool ValidForFormat(string kind, int dxgi, out string why)
        {
            why = "";
            string name = DdsFormats.Name(dxgi);
            if (name == null) { why = Loc.T("DXGI format ", "Formato DXGI ") + dxgi + Loc.T(" is not supported by the app.", " no soportado por la app."); return false; }
            if (kind == "albedo")
            {
                if (!DdsFormats.HasRgb(dxgi)) { why = Loc.T("The original format (", "El formato original (") + name + Loc.T(") has no RGB channels; it cannot be used for a color/albedo image.", ") no tiene canales RGB; no sirve para una imagen de color/albedo."); return false; }
                return true;
            }
            if (kind == "nrmr")
            {
                if (DdsFormats.IsSrgb(dxgi)) { why = Loc.T("The original format (", "El formato original (") + name + Loc.T(") is sRGB; a normal map must be linear.", ") es sRGB; un mapa de normales debe ser lineal."); return false; }
                if (!DdsFormats.HasRgb(dxgi)) { why = Loc.T("The original format (", "El formato original (") + name + Loc.T(") has no RGB channels; it cannot be used for a normal map.", ") no tiene canales RGB; no sirve para un mapa de normales."); return false; }
                return true;
            }
            if (kind == "linear")
            {
                if (DdsFormats.IsSrgb(dxgi)) { why = Loc.T("The original format (", "El formato original (") + name + Loc.T(") is sRGB; use the Albedo / color type instead.", ") es sRGB; para ese caso usa el tipo Albedo / color."); return false; }
                if (!DdsFormats.HasRgb(dxgi)) { why = Loc.T("The original format (", "El formato original (") + name + Loc.T(") has no RGB channels; not supported for linear copy.", ") no tiene canales RGB; no soportado para copia lineal."); return false; }
                return true;
            }
            why = Loc.T("Unknown slot type: ", "Tipo de ranura desconocido: ") + kind; return false;
        }
    }

    public static class Slots
    {
        public static string AlphaDisplay(string raw)
        {
            if (raw == "opaco (255)") return Loc.T("opaque (255)", "opaco (255)");
            if (raw == "mascara original") return Loc.T("original mask", "mascara original");
            if (raw == "mascara Dielectric original") return Loc.T("original Dielectric mask", "mascara Dielectric original");
            if (raw == "Roughness original") return Loc.T("original Roughness", "Roughness original");
            return raw;
        }

        public static string FormatLabelFor(SlotDef d)
        {
            string fmtShort = d.DdsFormat.Replace("_UNORM", "").Replace("_SRGB", " sRGB");
            if (d.Mips > 1 && (d.DdsFormat == "BC7_UNORM" || d.DdsFormat == "BC5_UNORM" || d.DdsFormat == "BC5_SNORM" || d.DdsFormat == "BC1_UNORM"))
                fmtShort += Loc.T(" (linear)", " (lineal)");
            string alpha = AlphaDisplay(d.AlphaLabel);
            return Loc.T("" + d.TargetW + "x" + d.TargetH + " | " + fmtShort + " | " + d.Mips + " mips | alpha " + alpha,
                         "" + d.TargetW + "x" + d.TargetH + " | " + fmtShort + " | " + d.Mips + " mips | alfa " + alpha);
        }

        public static string FriendlyPart(string key, out string display)
        {
            display = null;
            string[] toks = key.Split('_');
            foreach (string t in toks)
            {
                string l = t.ToLowerInvariant();
                switch (l)
                {
                    case "upperbody": display = Loc.T("Torso (upperbody)", "Torso (upperbody)"); return l;
                    case "lowerbody": display = Loc.T("Legs (lowerbody)", "Piernas (lowerbody)"); return l;
                    case "props": display = Loc.T("Accessories (props)", "Accesorios (props)"); return l;
                    case "jacket": display = Loc.T("Jacket", "Chaqueta"); return l;
                    case "tacticalvest": display = Loc.T("Tactical vest", "Chaleco tactico"); return l;
                    case "feather": display = Loc.T("Feather", "Pluma"); return l;
                    case "armor": display = Loc.T("Armor", "Armadura"); return l;
                    case "embroidery": display = Loc.T("Embroidery", "Bordado"); return l;
                    case "body": display = Loc.T("Body", "Cuerpo"); return l;
                    case "items": display = Loc.T("Items", "Objetos"); return l;
                    case "hand": display = Loc.T("Hands", "Manos"); return l;
                    case "skin": display = Loc.T("Skin", "Piel"); return l;
                    case "boots": display = Loc.T("Boots", "Botas"); return l;
                    case "equipment": display = Loc.T("Equipment", "Equipo"); return l;
                    case "holster": display = Loc.T("Holster", "Funda"); return l;
                    case "cape": display = Loc.T("Cape", "Capa"); return l;
                    case "armscratch": display = Loc.T("Arms (scratches)", "Brazos (armscratch)"); return l;
                    case "upper": display = Loc.T("Torso (upper)", "Torso (upper)"); return l;
                    case "lower": display = Loc.T("Legs (lower)", "Piernas (lower)"); return l;
                }
            }
            return null;
        }

        public static string FriendlySlotName(string fileName, string kind)
        {
            string key = fileName;
            if (key.EndsWith(".tex.143221013", StringComparison.OrdinalIgnoreCase)) key = key.Substring(0, key.Length - ".tex.143221013".Length);
            else if (key.EndsWith(".tex", StringComparison.OrdinalIgnoreCase)) key = key.Substring(0, key.Length - ".tex".Length);
            string part; FriendlyPart(key, out part);
            if (part == null) part = key.Replace('_', ' ');
            return part + " - " + KindNames.Label(kind);
        }

        public static List<SlotDef> All()
        {
            var l = new List<SlotDef>();
            var d1 = new SlotDef
            {
                Key = "cha004_00_badge_tu1_albd", Kind = "albedo",
                TargetW = 512, TargetH = 512, Mips = 7, Dxgi = 72, DdsFormat = "BC1_UNORM_SRGB",
                HeaderFile = "cha004_00_badge_tu1_albd.header", AlphaFile = null, AlphaLabel = "opaco (255)",
                RelDir = "stm\\_chainsaw\\character\\ch\\cha0\\cha004\\00", FileName = "cha004_00_badge_tu1_albd.tex.143221013"
            };
            d1.DisplayName = Loc.T("Patch - Albedo (badge_tu1_albd)", "Parche - Albedo (badge_tu1_albd)");
            d1.FormatLabel = FormatLabelFor(d1);
            l.Add(d1);
            var d2 = new SlotDef
            {
                Key = "cha004_00_upperbody_tu1_albd", Kind = "albedo",
                TargetW = 1024, TargetH = 1024, Mips = 8, Dxgi = 99, DdsFormat = "BC7_UNORM_SRGB",
                HeaderFile = "cha004_00_upperbody_tu1_albd.header", AlphaFile = "alpha_upperbody_1024.png", AlphaLabel = "mascara Dielectric original",
                RelDir = "stm\\_chainsaw\\character\\ch\\cha0\\cha004\\00", FileName = "cha004_00_upperbody_tu1_albd.tex.143221013"
            };
            d2.DisplayName = Loc.T("Upper body - Albedo (upperbody_tu1_albd)", "Cuerpo superior - Albedo (upperbody_tu1_albd)");
            d2.FormatLabel = FormatLabelFor(d2);
            l.Add(d2);
            var d3 = new SlotDef
            {
                Key = "cha004_00_badge_tu1_nrmr", Kind = "nrmr",
                TargetW = 512, TargetH = 512, Mips = 7, Dxgi = 98, DdsFormat = "BC7_UNORM",
                HeaderFile = "cha004_00_badge_tu1_nrmr.header", AlphaFile = "alpha_nrmr_512.png", AlphaLabel = "Roughness original",
                RelDir = "stm\\_chainsaw\\character\\ch\\cha0\\cha004\\00", FileName = "cha004_00_badge_tu1_nrmr.tex.143221013"
            };
            d3.DisplayName = Loc.T("Patch - Normal map (badge_tu1_nrmr)", "Parche - Mapa de normales (badge_tu1_nrmr)");
            d3.FormatLabel = FormatLabelFor(d3);
            l.Add(d3);
            return l;
        }
    }

    public class ParsedTex
    {
        public int W, H, Dxgi, Mips, DataOff, DataLen;
        public uint TopMipSize;
        public byte[] Header;
        public byte[] Data;
    }

    public static class TexTemplateTools
    {
        public const uint RE4R_TEX_VERSION = 0x08896115; // 143221013

        public static ParsedTex Parse(byte[] b)
        {
            if (b == null || b.Length < 0x28) throw new Exception(Loc.T("TEX file is too small.", "Archivo .tex demasiado pequeno."));
            if (b[0] != 0x54 || b[1] != 0x45 || b[2] != 0x58 || b[3] != 0x00)
                throw new Exception(Loc.T("Not a RE Engine TEX file (missing 'TEX' magic).", "No es un archivo TEX de RE Engine (falta la magia 'TEX')."));
            uint ver = BitConverter.ToUInt32(b, 4);
            if (ver != RE4R_TEX_VERSION)
                throw new Exception(Loc.T("Not a RE4 Remake texture (TEX version ", "No es una textura de RE4 Remake (version TEX ") + ver + "; se esperaba " + RE4R_TEX_VERSION + " = .143221013).");
            int w = BitConverter.ToUInt16(b, 8), h = BitConverter.ToUInt16(b, 10);
            int slices = b[0x0C], numImages = b[0x0E], mipHdr = b[0x0F];
            int dxgi = (int)BitConverter.ToUInt32(b, 0x10);
            if (slices != 1 || numImages != 1) throw new Exception(Loc.T("Only simple 2D textures (1 image, 1 slice) are supported.", "Solo se soportan texturas 2D simples (1 imagen, 1 slice)."));
            if (mipHdr <= 0 || mipHdr % 16 != 0) throw new Exception(Loc.T("Invalid mip table.", "Tabla de mips invalida."));
            int mips = mipHdr / 16;
            if (mips < 1 || mips > 16) throw new Exception(Loc.T("Invalid mip count: ", "Numero de mips invalido: ") + mips);
            if (w <= 0 || h <= 0 || w > 8192 || h > 8192) throw new Exception(Loc.T("Invalid TEX dimensions: ", "Dimensiones invalidas en el TEX: ") + w + "x" + h);
            if (!DdsFormats.Known(dxgi)) throw new Exception(Loc.T("DXGI format ", "Formato DXGI ") + dxgi + Loc.T(" is not supported by the app.", " no soportado por la app."));
            int dataOff = 0x28 + mipHdr;
            if (dataOff > b.Length) throw new Exception(Loc.T("Truncated TEX header.", "Cabecera TEX truncada."));
            ulong lastEnd = 0; uint topSize = 0;
            for (int i = 0; i < mips; i++)
            {
                int o = 0x28 + i * 16;
                ulong off = BitConverter.ToUInt64(b, o);
                uint sz = BitConverter.ToUInt32(b, o + 12);
                if (i == 0) topSize = sz;
                if (off < (ulong)dataOff) throw new Exception(Loc.T("Invalid mip offset.", "Offset de mip invalido."));
                if (off + sz > lastEnd) lastEnd = off + sz;
            }
            long dataLenL = (long)lastEnd - dataOff;
            if (dataLenL <= 0 || dataLenL > int.MaxValue) throw new Exception(Loc.T("Invalid data size.", "Tamano de datos invalido."));
            int dataLen = (int)dataLenL;
            if (dataOff + dataLen > b.Length) throw new Exception(Loc.T("The TEX file is truncated.", "El archivo TEX esta truncado."));
            var p = new ParsedTex();
            p.W = w; p.H = h; p.Dxgi = dxgi; p.Mips = mips; p.DataOff = dataOff; p.DataLen = dataLen; p.TopMipSize = topSize;
            p.Header = new byte[dataOff]; Array.Copy(b, 0, p.Header, 0, dataOff);
            p.Data = new byte[dataLen]; Array.Copy(b, dataOff, p.Data, 0, dataLen);
            return p;
        }

        public static byte[] BuildDdsHeader(ParsedTex p)
        {
            byte[] d = new byte[148];
            d[0] = (byte)'D'; d[1] = (byte)'D'; d[2] = (byte)'S'; d[3] = (byte)' ';
            W32(d, 4, 124);
            uint flags = 0x1 | 0x2 | 0x4 | 0x1000 | 0x80000;
            if (p.Mips > 1) flags |= 0x20000;
            W32(d, 8, flags);
            W32(d, 12, (uint)p.H); W32(d, 16, (uint)p.W);
            W32(d, 20, p.TopMipSize); W32(d, 24, 0); W32(d, 28, (uint)p.Mips);
            W32(d, 76, 32); W32(d, 80, 0x4);
            d[84] = (byte)'D'; d[85] = (byte)'X'; d[86] = (byte)'1'; d[87] = (byte)'0';
            uint caps = 0x1000 | 0x8;
            if (p.Mips > 1) caps |= 0x400000;
            W32(d, 108, caps);
            W32(d, 128, (uint)p.Dxgi); W32(d, 132, 3); W32(d, 136, 0); W32(d, 140, 1); W32(d, 144, 0);
            return d;
        }

        static void W32(byte[] b, int o, uint v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24); }

        // Decodifica el TEX original (construyendo un DDS temporal) y extrae su canal alfa.
        public static byte[] ExtractAlpha(string origTexPath, ParsedTex p, out bool hasAlpha)
        {
            string tmp = Path.Combine(Path.GetTempPath(), "RE4R_SP_alpha_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                byte[] dds = new byte[148 + p.Data.Length];
                byte[] hdr = BuildDdsHeader(p);
                Array.Copy(hdr, 0, dds, 0, 148);
                Array.Copy(p.Data, 0, dds, 148, p.Data.Length);
                string ddsPath = Path.Combine(tmp, "orig.dds");
                File.WriteAllBytes(ddsPath, dds);
                string outDir = Path.Combine(tmp, "out");
                Directory.CreateDirectory(outDir);
                Packer.RunTexconv("-nologo -y --ignore-srgb -ft png -f R8G8B8A8_UNORM -o \"" + outDir + "\" \"" + ddsPath + "\"", tmp, Loc.T("template decode", "lectura de plantilla"));
                string png = Path.Combine(outDir, "orig.png");
                if (!File.Exists(png)) throw new Exception(Loc.T("Could not decode the original .tex to extract its alpha.", "No se pudo decodificar el .tex original para extraer su alfa."));
                ImageData img = ImageIO.Load(png);
                if (img.W != p.W || img.H != p.H) throw new Exception(Loc.T("Unexpected dimensions while decoding the template.", "Dimensiones inesperadas al decodificar la plantilla."));
                byte[] a = new byte[(int)p.W * p.H];
                hasAlpha = false;
                for (int k = 0; k < a.Length; k++) { a[k] = img.Bgra[k * 4 + 3]; if (a[k] != 255) hasAlpha = true; }
                return a;
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }
    }

    // Gestion de ranuras personalizadas (cualquier personaje / skin) usando un .tex original como plantilla.
    public static class CustomSlotStore
    {
        public static string CustomDir { get { return Path.Combine(Packer.TemplatesDir, "custom"); } }
        public static string ConfigPath { get { return Path.Combine(CustomDir, "slots.tsv"); } }

        static string CleanField(string s) { if (s == null) return ""; return s.Replace("\t", " ").Replace("\r", " ").Replace("\n", " "); }

        public static List<SlotDef> LoadAll()
        {
            var list = new List<SlotDef>();
            if (!File.Exists(ConfigPath)) return list;
            string[] lines = File.ReadAllLines(ConfigPath, Encoding.UTF8);
            foreach (string line in lines)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                string[] f = line.Split('\t');
                if (f.Length < 14) continue;
                try
                {
                    var d = new SlotDef();
                    d.IsCustom = true;
                    d.Key = f[0]; d.DisplayName = f[1]; d.RelDir = f[2]; d.FileName = f[3]; d.Kind = f[4];
                    d.DdsFormat = f[5]; d.Dxgi = int.Parse(f[6]); d.Mips = int.Parse(f[7]);
                    d.TargetW = int.Parse(f[8]); d.TargetH = int.Parse(f[9]);
                    d.HeaderFile = Path.Combine(CustomDir, f[10]);
                    d.AlphaFile = Path.Combine(CustomDir, f[11]);
                    d.AlphaLabel = f[12]; d.SourcePath = f[13];
                    d.FormatLabel = Slots.FormatLabelFor(d);
                    if (File.Exists(d.HeaderFile) && File.Exists(d.AlphaFile)) list.Add(d);
                }
                catch { }
            }
            return list;
        }

        public static void SaveAll(List<SlotDef> list)
        {
            Directory.CreateDirectory(CustomDir);
            var sb = new StringBuilder();
            foreach (SlotDef d in list)
            {
                if (!d.IsCustom) continue;
                string[] f = new string[] {
                    d.Key, d.DisplayName, d.RelDir, d.FileName, d.Kind, d.DdsFormat, d.Dxgi.ToString(), d.Mips.ToString(),
                    d.TargetW.ToString(), d.TargetH.ToString(), Path.GetFileName(d.HeaderFile), Path.GetFileName(d.AlphaFile),
                    d.AlphaLabel, d.SourcePath
                };
                for (int i = 0; i < f.Length; i++) f[i] = CleanField(f[i]);
                sb.AppendLine(string.Join("\t", f));
            }
            File.WriteAllText(ConfigPath, sb.ToString(), new UTF8Encoding(false));
        }

        static string StripTexExt(string file)
        {
            string s = file;
            string[] exts = new string[] { ".tex.143221013", ".tex" };
            foreach (string e in exts) { if (s.EndsWith(e, StringComparison.OrdinalIgnoreCase)) { s = s.Substring(0, s.Length - e.Length); break; } }
            return s;
        }

        public static string InferKind(string fileName)
        {
            string l = fileName.ToLowerInvariant();
            if (l.Contains("nrmr") || l.Contains("_nrm") || l.Contains("normal")) return "nrmr";
            if (l.Contains("albd") || l.Contains("albm") || l.Contains("_alb") || l.Contains("albedo")) return "albedo";
            return "linear";
        }

        public static string InferRelPath(string origTexPath)
        {
            string p = Path.GetFullPath(origTexPath);
            string low = p.ToLowerInvariant();
            int idx = low.IndexOf("\\natives\\");
            if (idx < 0) return null;
            string rel = p.Substring(idx + "\\natives\\".Length);
            return rel.TrimStart('\\');
        }

        public static bool ValidRelPath(string rel, out string error)
        {
            error = "";
            if (string.IsNullOrWhiteSpace(rel)) { error = Loc.T("Missing relative path inside natives.", "Falta la ruta relativa dentro de natives."); return false; }
            string r = rel.Replace('/', '\\').Trim();
            if (r.StartsWith("\\") || Path.IsPathRooted(r)) { error = Loc.T("The relative path must not be absolute.", "La ruta relativa no debe ser absoluta."); return false; }
            string[] parts = r.Split(new char[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) { error = Loc.T("Empty relative path.", "Ruta relativa vacia."); return false; }
            foreach (string s in parts) { if (s == "." || s == "..") { error = Loc.T("The relative path cannot contain '..'.", "La ruta relativa no puede contener '..'."); return false; } }
            string fn = parts[parts.Length - 1];
            char[] bad = Path.GetInvalidFileNameChars();
            foreach (char c in fn) { bool ok = false; foreach (char bc in bad) if (c == bc) { ok = true; break; } if (ok) { error = Loc.T("Invalid file name.", "Nombre de archivo invalido."); return false; } }
            return true;
        }

        // Crea (o reemplaza) una ranura personalizada a partir del .tex original del juego.
        public static SlotDef CreateOrUpdate(string origTexPath, string kind, string relOverride, string displayName)
        {
            if (!File.Exists(origTexPath)) throw new Exception(Loc.T("Original .tex not found: ", "No existe el .tex original: ") + origTexPath);
            byte[] raw = File.ReadAllBytes(origTexPath);
            ParsedTex pt = TexTemplateTools.Parse(raw);
            string rel = string.IsNullOrWhiteSpace(relOverride) ? InferRelPath(origTexPath) : relOverride;
            if (string.IsNullOrWhiteSpace(rel))
                throw new Exception(Loc.T("Could not infer the path inside natives (the .tex is not in a 'natives' folder). Enter the relative path manually.", "No se pudo deducir la ruta dentro de natives (el .tex no esta en una carpeta 'natives'). Escribe la ruta relativa manualmente."));
            string err;
            if (!ValidRelPath(rel, out err)) throw new Exception(err);
            rel = rel.Replace('/', '\\').Trim();
            string origFile = Path.GetFileName(origTexPath);
            string relFile = Path.GetFileName(rel);
            if (!string.Equals(origFile, relFile, StringComparison.OrdinalIgnoreCase))
                throw new Exception(Loc.T("The relative path must end with the same file name as the original .tex (", "La ruta relativa debe terminar con el mismo nombre de archivo que el .tex original (") + origFile + ").");
            string relDir = Path.GetDirectoryName(rel);
            if (relDir == null) relDir = "";
            if (string.IsNullOrEmpty(kind) || kind == "auto") kind = InferKind(relFile);
            string why;
            if (!KindNames.ValidForFormat(kind, pt.Dxgi, out why)) throw new Exception(why);

            bool hasAlpha;
            byte[] alpha = TexTemplateTools.ExtractAlpha(origTexPath, pt, out hasAlpha);

            Directory.CreateDirectory(CustomDir);
            var existing = LoadAll();
            SlotDef prev = null;
            foreach (SlotDef d in existing)
                if (string.Equals(d.RelDir, relDir, StringComparison.OrdinalIgnoreCase) && string.Equals(d.FileName, relFile, StringComparison.OrdinalIgnoreCase)) { prev = d; break; }

            string baseKey = Packer.SanitizeName(StripTexExt(relFile)).Replace(' ', '_');
            string key = prev != null ? prev.Key : baseKey;
            if (prev == null)
            {
                int n = 1; string tryKey = key;
                while (File.Exists(Path.Combine(CustomDir, tryKey + ".header")) || existing.Exists(delegate(SlotDef x) { return string.Equals(x.Key, tryKey, StringComparison.OrdinalIgnoreCase); }))
                { n++; tryKey = key + "_" + n; }
                key = tryKey;
            }
            string headerPath = Path.Combine(CustomDir, key + ".header");
            string alphaPath = Path.Combine(CustomDir, key + ".alpha.png");
            File.WriteAllBytes(headerPath, pt.Header);
            var mi = new ImageData(); mi.W = pt.W; mi.H = pt.H; mi.Bgra = new byte[pt.W * pt.H * 4];
            for (int k = 0; k < alpha.Length; k++) { mi.Bgra[k * 4] = 0; mi.Bgra[k * 4 + 1] = 0; mi.Bgra[k * 4 + 2] = 0; mi.Bgra[k * 4 + 3] = alpha[k]; }
            ImageIO.SavePng(mi, alphaPath);

            var d2 = new SlotDef();
            d2.IsCustom = true; d2.Key = key;
            d2.RelDir = relDir; d2.FileName = relFile; d2.Kind = kind;
            d2.DdsFormat = DdsFormats.Name(pt.Dxgi); d2.Dxgi = pt.Dxgi; d2.Mips = pt.Mips;
            d2.TargetW = pt.W; d2.TargetH = pt.H;
            d2.HeaderFile = headerPath; d2.AlphaFile = alphaPath;
            d2.AlphaLabel = hasAlpha ? "mascara original" : "opaco (255)";
            d2.SourcePath = origTexPath;
            string baseName = StripTexExt(relFile);
            d2.DisplayName = string.IsNullOrWhiteSpace(displayName) ? (baseName + " (" + KindNames.Label(kind) + ")") : displayName.Trim();
            d2.FormatLabel = Slots.FormatLabelFor(d2);

            if (prev != null)
            {
                existing.Remove(prev);
                if (!string.Equals(prev.HeaderFile, headerPath, StringComparison.OrdinalIgnoreCase)) { try { File.Delete(prev.HeaderFile); } catch { } }
                if (!string.Equals(prev.AlphaFile, alphaPath, StringComparison.OrdinalIgnoreCase)) { try { File.Delete(prev.AlphaFile); } catch { } }
            }
            existing.Add(d2);
            SaveAll(existing);
            return d2;
        }

        public static void Remove(SlotDef def)
        {
            var existing = LoadAll();
            SlotDef found = null;
            foreach (SlotDef d in existing) if (string.Equals(d.Key, def.Key, StringComparison.OrdinalIgnoreCase) && string.Equals(d.RelDir, def.RelDir, StringComparison.OrdinalIgnoreCase)) { found = d; break; }
            if (found == null) return;
            existing.Remove(found);
            SaveAll(existing);
            try { if (File.Exists(found.HeaderFile)) File.Delete(found.HeaderFile); } catch { }
            try { if (File.Exists(found.AlphaFile)) File.Delete(found.AlphaFile); } catch { }
        }
    }

    public class PresetDef
    {
        public string Id;
        public string DisplayName;
        public string Note;
        public bool IsBuiltin;
        public List<SlotDef> Slots = new List<SlotDef>();
    }

    // Presets preinstalados (cabeceras + mascaras originales extraidas del juego).
    public static class PresetStore
    {
        public static string PresetsDir { get { return Path.Combine(Packer.AppDir, "presets"); } }

        static SlotDef ParseSlotLine(string[] f, string dir)
        {
            if (f.Length < 14) return null;
            var d = new SlotDef();
            d.IsCustom = true; d.Locked = true;
            d.Key = f[0]; d.RelDir = f[2]; d.FileName = f[3]; d.Kind = f[4];
            d.DdsFormat = f[5]; d.Dxgi = int.Parse(f[6]); d.Mips = int.Parse(f[7]);
            d.TargetW = int.Parse(f[8]); d.TargetH = int.Parse(f[9]);
            d.HeaderFile = Path.Combine(dir, f[10]);
            d.AlphaFile = Path.Combine(dir, f[11]);
            d.AlphaLabel = f[12]; d.SourcePath = f[13];
            d.DisplayName = Slots.FriendlySlotName(d.FileName, d.Kind);
            d.FormatLabel = Slots.FormatLabelFor(d);
            if (!File.Exists(d.HeaderFile) || !File.Exists(d.AlphaFile)) return null;
            return d;
        }

        public static List<PresetDef> LoadAll()
        {
            var list = new List<PresetDef>();
            // preset integrado (el que existia antes de los presets extraidos del juego)
            var builtin = new PresetDef();
            builtin.Id = "__builtin_leon_casual";
            builtin.DisplayName = Loc.T("Leon Casual - cha004_00 (built-in)", "Leon Casual - cha004_00 (integrado)");
            builtin.Note = Loc.T("Original preset: badge, upperbody and nrmr; nrmr optional with generation from the albedo.", "Preset original: badge, upperbody y nrmr; nrmr opcional con generacion desde la albedo.");
            builtin.IsBuiltin = true;
            builtin.Slots = Slots.All();
            list.Add(builtin);

            string idx = Path.Combine(PresetsDir, "index.tsv");
            if (!File.Exists(idx)) return list;
            string[] lines = File.ReadAllLines(idx, Encoding.UTF8);
            foreach (string raw in lines)
            {
                if (string.IsNullOrWhiteSpace(raw) || raw.StartsWith("#")) continue;
                string[] f = raw.Split('\t');
                if (f.Length < 3) continue;
                string id = f[0].Trim(); string name; string note;
                if (f.Length >= 5) { name = Loc.T(f[1].Trim(), f[2].Trim()); note = Loc.T(f[3].Trim(), f[4].Trim()); }
                else { name = f[1].Trim(); note = f[2].Trim(); }
                string dir = Path.Combine(PresetsDir, id);
                string sf = Path.Combine(dir, "slots.tsv");
                if (!File.Exists(sf)) continue;
                var p = new PresetDef(); p.Id = id; p.DisplayName = name; p.Note = note;
                string[] sl = File.ReadAllLines(sf, Encoding.UTF8);
                foreach (string sraw in sl)
                {
                    if (string.IsNullOrWhiteSpace(sraw) || sraw.StartsWith("#")) continue;
                    SlotDef d = ParseSlotLine(sraw.Split('\t'), dir);
                    if (d != null) p.Slots.Add(d);
                }
                if (p.Slots.Count > 0) list.Add(p);
            }
            return list;
        }
    }

    public class InputEval
    {
        public bool Ok;
        public bool Warning;
        public string Message = "";
        public int W, H;
        public bool HasAlpha;
        public int NonOpaque, ZeroAlpha;
    }

    public static class Validator
    {
        public static string FormatName(string path)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".jpg" || ext == ".jpeg") return "JPEG";
            if (ext.Length > 1) return ext.Substring(1).ToUpperInvariant();
            return Loc.T("Image", "Imagen");
        }

        public static void AlphaStats(ImageData img, out bool hasAlpha, out int nonOpaque, out int zeroAlpha)
        {
            hasAlpha = false; nonOpaque = 0; zeroAlpha = 0;
            byte[] p = img.Bgra; int n = img.W * img.H;
            for (int k = 0; k < n; k++)
            {
                byte a = p[k * 4 + 3];
                if (a != 255) { nonOpaque++; if (a == 0) zeroAlpha++; }
            }
            hasAlpha = nonOpaque > 0;
        }

        public static InputEval Evaluate(ImageData img, SlotDef def, bool allowStretch, string path)
        {
            var r = new InputEval(); r.W = img.W; r.H = img.H;
            AlphaStats(img, out r.HasAlpha, out r.NonOpaque, out r.ZeroAlpha);
            if (img.W < 16 || img.H < 16) { r.Ok = false; r.Message = Loc.T("Image too small (", "Imagen demasiado pequena (") + img.W + "x" + img.H + "); minimo 16x16."; return r; }
            int maxSide = Math.Max(img.W, img.H);
            bool nonSquare = Math.Abs(img.W - img.H) > Math.Max(2, (int)Math.Round(0.01 * maxSide));
            if (nonSquare && !allowStretch)
            {
                r.Ok = false;
                r.Message = Loc.T("The image is not square (", "La imagen no es cuadrada (") + img.W + "x" + img.H + Loc.T("). Enable 'Allow non-square images (stretch)' or crop to square.", "). Activa 'Permitir imagenes no cuadradas (estirar)' o recorta a cuadrado.");
                return r;
            }
            var parts = new List<string>();
            r.Ok = true; r.Warning = false;
            string fmt = FormatName(path);
            string sizeStr = fmt + " " + img.W + "x" + img.H;
            if (img.W == def.TargetW && img.H == def.TargetH)
            {
                sizeStr += Loc.T(" (exact size)", " (tamano exacto)");
            }
            else
            {
                bool up = img.W < def.TargetW || img.H < def.TargetH;
                if (up) { r.Warning = true; sizeStr += " -> " + def.TargetW + "x" + def.TargetH + Loc.T(" (will be upscaled)", " (se ampliara / upscale)"); }
                else { sizeStr += " -> " + def.TargetW + "x" + def.TargetH + Loc.T(" (will be downscaled)", " (se reducira)"); }
            }
            parts.Add(sizeStr);
            if (nonSquare) { r.Warning = true; parts.Add(Loc.T("WARNING: not square, it will be stretched to ", "AVISO: no es cuadrada, se estirara a ") + def.TargetW + "x" + def.TargetH); }
            string alphaStr;
            if (def.AlphaFile == null) alphaStr = Loc.T("alpha: opaque 255 (image alpha ignored)", "alfa: opaco 255 (se ignora el de la imagen)");
            else alphaStr = Loc.T("alpha: using ", "alfa: se usa ") + Slots.AlphaDisplay(def.AlphaLabel) + (r.HasAlpha ? Loc.T(" (image has alpha; ignored)", " (la imagen trae alfa; se ignora)") : Loc.T(" (image without alpha)", " (imagen sin alfa)"));
            parts.Add(alphaStr);
            r.Message = string.Join(" | ", parts.ToArray());
            return r;
        }
    }

    public class PackRequest
    {
        public string BadgePath, UpperPath, NrmrPath;
        public int NrmrMode = 0; // 0 = no incluir, 1 = normal plana, 2 = generar desde albedo
        public int NrmrConv = 0; // 0 = auto, 1 = forzar DirectX, 2 = forzar OpenGL
        public bool AllowStretch = false;
        public bool CreateZip = true;
        public bool ExtraTex = false;
        public string ModName = "Mi Skin Leon";
        public string Author = "";
        public string Version = "1.0";
        public string Description = Loc.T("Custom skin for RE4 Remake", "Skin personalizada para RE4 Remake");
        public string OutputDir = "";
        public List<CustomSlotRequest> CustomSlots = new List<CustomSlotRequest>();
        public bool KeepFolder = false;          // conservar tambien la carpeta sin comprimir
        public Func<bool> AskKeepFolder = null;  // si no es null, se pregunta tras crear el .zip
    }

    public class PackResult
    {
        public string ModDir;
        public string ZipPath;
        public List<string> TexFiles = new List<string>();
        public List<string> Lines = new List<string>();
    }

    public static class Packer
    {
        public static string AppDir { get { return AppDomain.CurrentDomain.BaseDirectory; } }
        public static string TexconvPath { get { return Path.Combine(Path.Combine(AppDir, "tools"), "texconv.exe"); } }
        public static string TemplatesDir { get { return Path.Combine(AppDir, "templates"); } }

        static string Q(string s) { return "\"" + s + "\""; }
        static string Inv(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }

        public static string Sha256Short(string path)
        {
            using (var h = SHA256.Create())
            using (var fs = File.OpenRead(path))
            {
                byte[] hash = h.ComputeHash(fs);
                return BitConverter.ToString(hash).Replace("-", "").Substring(0, 16);
            }
        }

        public static string SanitizeName(string name)
        {
            if (name == null) return "MiSkin";
            var sb = new StringBuilder();
            char[] bad = Path.GetInvalidFileNameChars();
            foreach (char c in name.Trim())
            {
                bool ok = true;
                foreach (char b in bad) if (c == b) { ok = false; break; }
                sb.Append(ok ? c : '_');
            }
            string s = sb.ToString().Trim().TrimEnd('.');
            if (s.Length == 0) s = "MiSkin";
            return s;
        }

        public static void RunTexconv(string args, string workDir, string label)
        {
            string exe = TexconvPath;
            if (!File.Exists(exe)) throw new Exception(Loc.T("tools\\texconv.exe was not found next to the application.", "No se encontro tools\\texconv.exe junto a la aplicacion."));
            var psi = new ProcessStartInfo(exe, args);
            psi.UseShellExecute = false; psi.CreateNoWindow = true;
            psi.RedirectStandardOutput = true; psi.RedirectStandardError = true;
            psi.WorkingDirectory = workDir;
            var sb = new StringBuilder();
            using (var p = new Process())
            {
                p.StartInfo = psi;
                p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) lock (sb) sb.AppendLine(e.Data); };
                p.Start();
                p.BeginOutputReadLine(); p.BeginErrorReadLine();
                if (!p.WaitForExit(600000))
                {
                    try { p.Kill(); } catch { }
                    throw new Exception(Loc.T("texconv timed out (", "texconv agoto el tiempo (") + label + ").");
                }
                p.WaitForExit();
                if (p.ExitCode != 0)
                {
                    string detalle = sb.ToString().Trim();
                    if (detalle.Length > 700) detalle = detalle.Substring(0, 700) + "...";
                    throw new Exception(Loc.T("texconv failed in ", "texconv fallo en ") + label + Loc.T(" (code ", " (codigo ") + p.ExitCode + "): " + detalle);
                }
            }
        }

        public static string StageDir(string workRoot, SlotDef def)
        {
            return Path.Combine(workRoot, (def.IsCustom ? "custom_" : "") + def.Key);
        }

        public static string HeaderPathOf(SlotDef def)
        {
            return def.IsCustom ? def.HeaderFile : Path.Combine(TemplatesDir, def.HeaderFile);
        }

        public static string AlphaPathOf(SlotDef def)
        {
            if (def.AlphaFile == null) return null;
            return def.IsCustom ? def.AlphaFile : Path.Combine(TemplatesDir, def.AlphaFile);
        }

        static byte[] LoadHeader(SlotDef def, out int dataOff, out int dataLen)
        {
            string hp = HeaderPathOf(def);
            if (!File.Exists(hp)) throw new Exception(Loc.T("Missing template ", "Falta la plantilla ") + hp);
            byte[] h = File.ReadAllBytes(hp);
            if (h.Length < 0x28 || h[0] != 0x54 || h[1] != 0x45 || h[2] != 0x58 || h[3] != 0)
                throw new Exception(Loc.T("Invalid template header: ", "Cabecera de plantilla invalida: ") + hp);
            int w = BitConverter.ToUInt16(h, 8), ht = BitConverter.ToUInt16(h, 10);
            int fmt = (int)BitConverter.ToUInt32(h, 0x10);
            int mipHdr = h[0x0F]; int mips = mipHdr / 16;
            dataOff = 0x28 + mipHdr;
            if (w != def.TargetW || ht != def.TargetH || fmt != def.Dxgi || mips != def.Mips)
                throw new Exception(Loc.T("Template ", "La plantilla ") + def.HeaderFile + Loc.T(" does not match the slot definition.", " no coincide con la definicion del slot."));
            int last = 0x28 + (mips - 1) * 16;
            ulong lastOff = BitConverter.ToUInt64(h, last);
            uint lastSize = BitConverter.ToUInt32(h, last + 12);
            dataLen = (int)((long)lastOff + (long)lastSize - (long)dataOff);
            return h;
        }

        static void W32(byte[] b, int o, uint v) { b[o] = (byte)v; b[o + 1] = (byte)(v >> 8); b[o + 2] = (byte)(v >> 16); b[o + 3] = (byte)(v >> 24); }
        static void W64(byte[] b, int o, ulong v) { W32(b, o, (uint)v); W32(b, o + 4, (uint)(v >> 32)); }

        static string WriteTex(SlotDef def, string ddsPath, string workDir, string logPrefix)
        {
            int dataOff, tmplDataLen;
            byte[] hdr = LoadHeader(def, out dataOff, out tmplDataLen);
            byte[] dds = File.ReadAllBytes(ddsPath);
            if (dds.Length < 148 || dds[0] != (byte)'D' || dds[1] != (byte)'D' || dds[2] != (byte)'S' || dds[3] != (byte)' ')
                throw new Exception(Loc.T("Invalid DDS generated for ", "DDS invalido generado para ") + def.Key);
            int payload = dds.Length - 148;
            int dxgi = (int)BitConverter.ToUInt32(dds, 128);
            if (dxgi != def.Dxgi) throw new Exception(Loc.T("Unexpected DXGI in DDS of ", "DXGI inesperado en DDS de ") + def.Key + ": " + dxgi + " vs " + def.Dxgi);
            int dataLen = payload;
            if (payload != tmplDataLen)
            {
                // Algunas texturas originales tienen la tabla de mips con tamanos no estandar
                // (p.ej. mip tails de 32x32/16x16 mas grandes). Si el DDS tiene la cadena
                // estandar valida, reescribimos la tabla de mips de la cabecera para que
                // describa exactamente los datos generados.
                long std = DdsFormats.StandardPayloadSize(def.Dxgi, def.TargetW, def.TargetH, def.Mips);
                if (std != payload)
                    throw new Exception(Loc.T("Unexpected DDS data size in ", "Tamano de datos DDS inesperado en ") + def.Key + ": " + payload + " vs " + tmplDataLen + Loc.T(" (template) / ", " (plantilla) / ") + std + Loc.T(" (standard).", " (estandar)."));
                byte[] h2 = (byte[])hdr.Clone();
                long off = dataOff;
                for (int i = 0; i < def.Mips; i++)
                {
                    int mw = Math.Max(1, def.TargetW >> i), mh = Math.Max(1, def.TargetH >> i);
                    int sz = DdsFormats.MipSize(def.Dxgi, mw, mh);
                    if (sz < 0) throw new Exception(Loc.T("Format with unknown mip size in ", "Formato sin tamano de mip conocido en ") + def.Key + ".");
                    if (off + sz > int.MaxValue) throw new Exception(Loc.T("TEX too large in ", "TEX demasiado grande en ") + def.Key + ".");
                    int o = 0x28 + i * 16;
                    W64(h2, o, (ulong)off);
                    uint pitch = DdsFormats.IsBlockCompressed(def.Dxgi) ? (uint)Math.Max(256, mw * 4) : (uint)(mw * DdsFormats.PixelBytes(def.Dxgi));
                    W32(h2, o + 8, pitch);
                    W32(h2, o + 12, (uint)sz);
                    off += sz;
                }
                if (off - dataOff != payload) throw new Exception(Loc.T("Could not rebuild the mip table of ", "No se pudo reconstruir la tabla de mips de ") + def.Key + ".");
                hdr = h2;
                dataLen = payload;
            }
            byte[] tex = new byte[dataOff + dataLen];
            Array.Copy(hdr, 0, tex, 0, dataOff);
            Array.Copy(dds, 148, tex, dataOff, dataLen);
            string texPath = Path.Combine(workDir, "out_" + (def.IsCustom ? "custom_" : "") + def.Key + ".tex");
            File.WriteAllBytes(texPath, tex);
            if (tex.Length != dataOff + dataLen) throw new Exception(Loc.T("Unexpected TEX size.", "Tamano TEX inesperado."));
            return texPath;
        }

        static ImageData StageAlbedo(SlotDef def, string srcPath, bool allowStretch, bool wantResultImage,
            string workDir, Action<string> log, out ImageData resultForAlbedoUse)
        {
            resultForAlbedoUse = null;
            ImageData img = ImageIO.Load(srcPath);
            InputEval ev = Validator.Evaluate(img, def, allowStretch, srcPath);
            if (!ev.Ok) throw new Exception(ev.Message);
            log(Loc.T("Input: ", "Entrada: ") + Path.GetFileName(srcPath) + " -> " + ev.Message);
            if (ev.Warning) log(Loc.T("Warning: ", "Aviso: ") + ev.Message);
            string dir = StageDir(workDir, def);
            Directory.CreateDirectory(dir);
            ImageData resized;
            string resizedDir = Path.Combine(dir, "resized");
            Directory.CreateDirectory(resizedDir);
            if (img.W == def.TargetW && img.H == def.TargetH)
            {
                log(Loc.T("No resize: image is already ", "Sin redimensionado: la imagen ya mide ") + img.W + "x" + img.H + ".");
                resized = img;
            }
            else if (DdsFormats.IsSrgbFormatName(def.DdsFormat))
            {
                string inputPng = Path.Combine(dir, "input.png");
                ImageIO.SavePng(img, inputPng);
                string args = "-nologo -y -f R8G8B8A8_UNORM_SRGB -ft png -w " + def.TargetW + " -h " + def.TargetH +
                              " -m 1 -if CUBIC -o " + Q(resizedDir) + " " + Q(inputPng);
                RunTexconv(args, dir, def.Key + Loc.T(" (sRGB resize)", " (redimensionado sRGB)"));
                string rp = Path.Combine(resizedDir, "input.png");
                if (!File.Exists(rp)) throw new Exception(Loc.T("texconv did not generate the resized image.", "texconv no genero la imagen redimensionada."));
                resized = ImageIO.Load(rp);
                if (resized.W != def.TargetW || resized.H != def.TargetH) throw new Exception(Loc.T("Unexpected dimensions after resizing.", "Dimensiones inesperadas tras redimensionar."));
            }
            else
            {
                // formato lineal (no sRGB): redimensionar valores en crudo con Lanczos3
                resized = Resampler.ResizeLanczos(img, def.TargetW, def.TargetH);
                log(Loc.T("Linear resize (Lanczos3) ", "Redimensionado lineal (Lanczos3) ") + img.W + "x" + img.H + " -> " + def.TargetW + "x" + def.TargetH + ".");
            }
            if (wantResultImage)
            {
                resultForAlbedoUse = new ImageData();
                resultForAlbedoUse.W = resized.W; resultForAlbedoUse.H = resized.H;
                resultForAlbedoUse.Bgra = (byte[])resized.Bgra.Clone();
            }
            // alfa
            if (def.AlphaFile != null)
            {
                byte[] mask = ImageIO.LoadAlphaChannel(AlphaPathOf(def), def.TargetW, def.TargetH);
                for (int k = 0; k < mask.Length; k++) resized.Bgra[k * 4 + 3] = mask[k];
                log(Loc.T("Alpha: applied ", "Alfa: aplicada ") + Slots.AlphaDisplay(def.AlphaLabel) + ".");
            }
            else
            {
                for (int k = 0; k < resized.W * resized.H; k++) resized.Bgra[k * 4 + 3] = 255;
                log(Loc.T("Alpha: 255 (opaque).", "Alfa: 255 (opaco)."));
            }
            string merged = Path.Combine(dir, "merged.png");
            ImageIO.SavePng(resized, merged);
            string encDir = Path.Combine(dir, "enc");
            Directory.CreateDirectory(encDir);
            string encArgs = "-nologo -y " + (DdsFormats.IsSrgbFormatName(def.DdsFormat) ? "" : "--ignore-srgb ") +
                             "-f " + def.DdsFormat + " -m " + def.Mips + " -dx10 -o " + Q(encDir) + " " + Q(merged);
            RunTexconv(encArgs, dir, def.Key + " (BCn)");
            string dds = Path.Combine(encDir, "merged.dds");
            if (!File.Exists(dds)) throw new Exception(Loc.T("texconv did not generate the DDS.", "texconv no genero el DDS."));
            string texPath = WriteTex(def, dds, dir, def.Key);
            // comprobar que texconv decodifica el DDS resultante
            return resized;
        }

        static string StageNrmrFromFile(SlotDef def, string srcPath, bool allowStretch, ImageData badgeForDetect, int convMode,
            string workDir, Action<string> log)
        {
            ImageData img = ImageIO.Load(srcPath);
            InputEval ev = Validator.Evaluate(img, def, allowStretch, srcPath);
            if (!ev.Ok) throw new Exception(ev.Message);
            log(Loc.T("Input: ", "Entrada: ") + Path.GetFileName(srcPath) + " -> " + ev.Message);
            if (ev.Warning) log(Loc.T("Warning: ", "Aviso: ") + ev.Message);
            string dir = StageDir(workDir, def);
            Directory.CreateDirectory(dir);
            ImageData small = (img.W == def.TargetW && img.H == def.TargetH) ? img : Resampler.ResizeLanczos(img, def.TargetW, def.TargetH);
            if (!(img.W == def.TargetW && img.H == def.TargetH)) log(Loc.T("Linear resize (Lanczos3) ", "Redimensionado lineal (Lanczos3) ") + img.W + "x" + img.H + " -> " + def.TargetW + "x" + def.TargetH + ".");
            NormalOps.ConvInfo ci = NormalOps.Detect(small, badgeForDetect, convMode);
            log(ci.Summary);
            byte[] mask = ImageIO.LoadAlphaChannel(AlphaPathOf(def), def.TargetW, def.TargetH);
            int neg, clamp; double avgLen, minNz;
            var work = new ImageData(); work.W = small.W; work.H = small.H; work.Bgra = (byte[])small.Bgra.Clone();
            NormalOps.NormalizeInPlace(work, ci.FlipG, mask, out neg, out clamp, out avgLen, out minNz);
            log(Loc.T("Normals: mean length before=", "Normales: longitud media previa=") + Inv(avgLen) + "; nz<0=" + neg + Loc.T(" px; nz forced>=0.05=", " px; nz forzado>=0.05=") + clamp + Loc.T(" px; nz min=", " px; nz min=") + Inv(minNz) + ".");
            log(Loc.T("Alpha: applied ", "Alfa: aplicada ") + Slots.AlphaDisplay(def.AlphaLabel) + ".");
            string merged = Path.Combine(dir, "merged.png");
            ImageIO.SavePng(work, merged);
            string encDir = Path.Combine(dir, "enc");
            Directory.CreateDirectory(encDir);
            string encArgs = "-nologo -y --ignore-srgb -f " + def.DdsFormat + " -m " + def.Mips + " -dx10 -o " + Q(encDir) + " " + Q(merged);
            RunTexconv(encArgs, dir, def.Key + " (BCn)");
            string dds = Path.Combine(encDir, "merged.dds");
            if (!File.Exists(dds)) throw new Exception(Loc.T("texconv did not generate the DDS.", "texconv no genero el DDS."));
            return WriteTex(def, dds, dir, def.Key);
        }

        static string StageNrmrGenerated(SlotDef def, int mode, ImageData badgeAlbedo, string workDir, Action<string> log)
        {
            string dir = StageDir(workDir, def);
            Directory.CreateDirectory(dir);
            byte[] mask = ImageIO.LoadAlphaChannel(AlphaPathOf(def), def.TargetW, def.TargetH);
            ImageData work;
            if (mode == 1)
            {
                work = NormalOps.MakeFlat(def.TargetW, def.TargetH, mask);
                log(Loc.T("No normal map: generating flat normal (128,128,255) with ", "Sin mapa de normales: se genera normal plana (128,128,255) con ") + Slots.AlphaDisplay(def.AlphaLabel) + ".");
            }
            else
            {
                if (badgeAlbedo == null)
                    throw new Exception(Loc.T("To generate the nrmr from the albedo you must also load the badge (albedo) image.", "Para generar el nrmr desde la albedo necesitas cargar tambien la imagen del badge (albedo)."));
                if (badgeAlbedo.W != def.TargetW || badgeAlbedo.H != def.TargetH)
                    badgeAlbedo = Resampler.ResizeLanczos(badgeAlbedo, def.TargetW, def.TargetH);
                work = NormalOps.FromAlbedo(badgeAlbedo, mask, 1.4, 6.0);
                log(Loc.T("No normal map: generating from badge albedo (luminance, sigma=1.4, strength=6.0, DirectX) with ", "Sin mapa de normales: se genera desde la albedo del badge (luminancia, sigma=1.4, fuerza=6.0, DirectX) con ") + Slots.AlphaDisplay(def.AlphaLabel) + ".");
            }
            string merged = Path.Combine(dir, "merged.png");
            ImageIO.SavePng(work, merged);
            string encDir = Path.Combine(dir, "enc");
            Directory.CreateDirectory(encDir);
            string encArgs = "-nologo -y --ignore-srgb -f " + def.DdsFormat + " -m " + def.Mips + " -dx10 -o " + Q(encDir) + " " + Q(merged);
            RunTexconv(encArgs, dir, def.Key + " (BCn)");
            string dds = Path.Combine(encDir, "merged.dds");
            if (!File.Exists(dds)) throw new Exception(Loc.T("texconv did not generate the DDS.", "texconv no genero el DDS."));
            return WriteTex(def, dds, dir, def.Key);
        }

        static string StageLinear(SlotDef def, string srcPath, bool allowStretch, string workDir, Action<string> log)
        {
            ImageData img = ImageIO.Load(srcPath);
            InputEval ev = Validator.Evaluate(img, def, allowStretch, srcPath);
            if (!ev.Ok) throw new Exception(ev.Message);
            log(Loc.T("Input: ", "Entrada: ") + Path.GetFileName(srcPath) + " -> " + ev.Message);
            if (ev.Warning) log(Loc.T("Warning: ", "Aviso: ") + ev.Message);
            string dir = StageDir(workDir, def);
            Directory.CreateDirectory(dir);
            ImageData resized;
            if (img.W == def.TargetW && img.H == def.TargetH)
            {
                log(Loc.T("No resize: image is already ", "Sin redimensionado: la imagen ya mide ") + img.W + "x" + img.H + ".");
                resized = img;
            }
            else
            {
                resized = Resampler.ResizeLanczos(img, def.TargetW, def.TargetH);
                log(Loc.T("Linear resize (Lanczos3) ", "Redimensionado lineal (Lanczos3) ") + img.W + "x" + img.H + " -> " + def.TargetW + "x" + def.TargetH + ".");
            }
            if (def.AlphaFile != null)
            {
                byte[] mask = ImageIO.LoadAlphaChannel(AlphaPathOf(def), def.TargetW, def.TargetH);
                for (int k = 0; k < mask.Length; k++) resized.Bgra[k * 4 + 3] = mask[k];
                log(Loc.T("Alpha: applied ", "Alfa: aplicada ") + Slots.AlphaDisplay(def.AlphaLabel) + ".");
            }
            else
            {
                for (int k = 0; k < resized.W * resized.H; k++) resized.Bgra[k * 4 + 3] = 255;
                log(Loc.T("Alpha: 255 (opaque).", "Alfa: 255 (opaco)."));
            }
            string merged = Path.Combine(dir, "merged.png");
            ImageIO.SavePng(resized, merged);
            string encDir = Path.Combine(dir, "enc");
            Directory.CreateDirectory(encDir);
            string encArgs = "-nologo -y " + (DdsFormats.IsSrgbFormatName(def.DdsFormat) ? "" : "--ignore-srgb ") +
                             "-f " + def.DdsFormat + " -m " + def.Mips + " -dx10 -o " + Q(encDir) + " " + Q(merged);
            RunTexconv(encArgs, dir, def.Key + " (BCn)");
            string dds = Path.Combine(encDir, "merged.dds");
            if (!File.Exists(dds)) throw new Exception(Loc.T("texconv did not generate the DDS.", "texconv no genero el DDS."));
            return WriteTex(def, dds, dir, def.Key);
        }

        public static PackResult Run(PackRequest req, Action<string> log)
        {
            var result = new PackResult();
            Action<string> L = delegate(string s) { result.Lines.Add(s); if (log != null) log(s); };
            L(Loc.T("RE4R Skin Packer - start", "RE4R Skin Packer - inicio"));
            if (!File.Exists(TexconvPath)) throw new Exception(Loc.T("texconv.exe not found at: ", "No se encuentra texconv.exe en: ") + TexconvPath);
            if (!Directory.Exists(TemplatesDir)) throw new Exception(Loc.T("Templates folder not found: ", "No se encuentra la carpeta de plantillas: ") + TemplatesDir);
            var defs = Slots.All();
            SlotDef badgeDef = defs[0], upperDef = defs[1], nrmrDef = defs[2];

            string workRoot = Path.Combine(Path.GetTempPath(), "RE4R_SkinPacker_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(workRoot);
            var produced = new List<KeyValuePair<SlotDef, string>>();
            try
            {
                ImageData badge512 = null;
                // ---------- BADGE ALBEDO ----------
                if (!string.IsNullOrEmpty(req.BadgePath))
                {
                    L("");
                    L("== [1] " + badgeDef.Key + " ==");
                    ImageData res;
                    StageAlbedo(badgeDef, req.BadgePath, req.AllowStretch, true, workRoot, L, out res);
                    badge512 = res;
                    produced.Add(new KeyValuePair<SlotDef, string>(badgeDef, Path.Combine(workRoot, badgeDef.Key, "out_" + badgeDef.Key + ".tex")));
                    L("OK: " + badgeDef.Key + Loc.T(" ready.", " listo."));
                }
                else
                {
                    L("");
                    L("== [1] " + badgeDef.Key + Loc.T(": skipped (no image). ==", ": omitido (sin imagen). =="));
                }
                // ---------- UPPERBODY ALBEDO ----------
                if (!string.IsNullOrEmpty(req.UpperPath))
                {
                    L("");
                    L("== [2] " + upperDef.Key + " ==");
                    ImageData dummy;
                    StageAlbedo(upperDef, req.UpperPath, req.AllowStretch, false, workRoot, L, out dummy);
                    produced.Add(new KeyValuePair<SlotDef, string>(upperDef, Path.Combine(workRoot, upperDef.Key, "out_" + upperDef.Key + ".tex")));
                    L("OK: " + upperDef.Key + Loc.T(" ready.", " listo."));
                }
                else
                {
                    L("");
                    L("== [2] " + upperDef.Key + Loc.T(": skipped (no image). ==", ": omitido (sin imagen). =="));
                }
                // ---------- NORMAL MAP ----------
                string nrmrTex = null;
                if (!string.IsNullOrEmpty(req.NrmrPath))
                {
                    L("");
                    L("== [3] " + nrmrDef.Key + " ==");
                    if (req.NrmrMode != 0) L(Loc.T("Note: a normal map was provided; that image will be used (the generation option is ignored).", "Nota: se inserto un mapa de normales; se usara esa imagen (la opcion de generarlo no se aplica)."));
                    nrmrTex = StageNrmrFromFile(nrmrDef, req.NrmrPath, req.AllowStretch, badge512, req.NrmrConv, workRoot, L);
                    L("OK: " + nrmrDef.Key + Loc.T(" ready.", " listo."));
                }
                else if (req.NrmrMode != 0)
                {
                    L("");
                    L("== [3] " + nrmrDef.Key + Loc.T(" (generated) ==", " (generado) =="));
                    nrmrTex = StageNrmrGenerated(nrmrDef, req.NrmrMode, badge512, workRoot, L);
                    L("OK: " + nrmrDef.Key + Loc.T(" generated and ready.", " generado y listo."));
                }
                else
                {
                    L("");
                    L("== [3] " + nrmrDef.Key + Loc.T(": skipped (no image; original game file kept). ==", ": omitido (sin imagen; se conserva el original del juego). =="));
                }
                if (nrmrTex != null) produced.Add(new KeyValuePair<SlotDef, string>(nrmrDef, nrmrTex));
                // ---------- RANURAS PERSONALIZADAS (otros personajes / skins) ----------
                if (req.CustomSlots != null)
                {
                    foreach (CustomSlotRequest c in req.CustomSlots)
                    {
                        if (c == null || c.Def == null || string.IsNullOrEmpty(c.ImagePath)) continue;
                        SlotDef d = c.Def;
                        L("");
                        L(Loc.T("== [extra] ", "== [otra] ") + d.Key + " (" + d.RelDir + "\\" + d.FileName + ") ==");
                        string tex;
                        if (d.Kind == "nrmr")
                        {
                            tex = StageNrmrFromFile(d, c.ImagePath, req.AllowStretch, null, c.ConvMode, workRoot, L);
                        }
                        else if (d.Kind == "albedo")
                        {
                            ImageData dummy;
                            StageAlbedo(d, c.ImagePath, req.AllowStretch, false, workRoot, L, out dummy);
                            tex = Path.Combine(StageDir(workRoot, d), "out_custom_" + d.Key + ".tex");
                        }
                        else
                        {
                            tex = StageLinear(d, c.ImagePath, req.AllowStretch, workRoot, L);
                        }
                        produced.Add(new KeyValuePair<SlotDef, string>(d, tex));
                        L("OK: " + d.Key + Loc.T(" ready.", " listo."));
                    }
                }
                if (produced.Count == 0) throw new Exception(Loc.T("There are no images to process.", "No hay ninguna imagen para procesar."));

                // ---------- EMPAQUETAR MOD ----------
                string outRoot = req.OutputDir;
                if (string.IsNullOrEmpty(outRoot)) throw new Exception(Loc.T("Output folder is missing.", "Falta la carpeta de salida."));
                outRoot = Path.GetFullPath(outRoot);
                if (!Directory.Exists(outRoot)) Directory.CreateDirectory(outRoot);
                string modName = SanitizeName(req.ModName);
                string stageParent = Path.Combine(workRoot, "modstage");
                string modDir = Path.Combine(stageParent, modName);
                Directory.CreateDirectory(modDir);
                string nativesRoot = Path.Combine(modDir, "natives");
                Directory.CreateDirectory(nativesRoot);
                L("");
                L(Loc.T("== Packing ==", "== Empaquetado =="));
                foreach (var kv in produced)
                {
                    SlotDef d = kv.Key; string src = kv.Value;
                    string relDir = d.RelDir != null ? d.RelDir : "stm\\_chainsaw\\character\\ch\\cha0\\cha004\\00";
                    string fileName = d.FileName != null ? d.FileName : (d.Key + ".tex.143221013");
                    string dstDir = Path.Combine(nativesRoot, relDir);
                    Directory.CreateDirectory(dstDir);
                    string mainDst = Path.Combine(dstDir, fileName);
                    File.Copy(src, mainDst, true);
                    long len = new FileInfo(mainDst).Length;
                    L("  natives\\" + relDir + "\\" + fileName + "  (" + len + " bytes, SHA256 " + Sha256Short(mainDst) + ")");
                    result.TexFiles.Add(mainDst);
                    if (req.ExtraTex && fileName.EndsWith(".tex.143221013", StringComparison.OrdinalIgnoreCase))
                    {
                        string extraName = fileName.Substring(0, fileName.Length - ".tex.143221013".Length) + ".tex";
                        string copy = Path.Combine(dstDir, extraName);
                        File.Copy(mainDst, copy, true);
                        L("  natives\\" + relDir + "\\" + extraName + Loc.T(" (extra copy)", " (copia extra)"));
                    }
                }
                // modinfo.ini
                string modinfo = "name=" + CleanIni(req.ModName) + "\r\n" +
                                 "version=" + CleanIni(string.IsNullOrEmpty(req.Version) ? "1.0" : req.Version) + "\r\n" +
                                 "description=" + CleanIni(req.Description) + "\r\n" +
                                 "author=" + CleanIni(req.Author) + "\r\n";
                File.WriteAllText(Path.Combine(modDir, "modinfo.ini"), modinfo, new UTF8Encoding(false));
                L(Loc.T("modinfo.ini written.", "modinfo.ini escrito."));
                // El .zip se crea siempre automaticamente (salvo --nozip por CLI)
                if (req.CreateZip)
                {
                    string zip = Path.Combine(outRoot, modName + ".zip");
                    if (File.Exists(zip)) File.Delete(zip);
                    ZipFile.CreateFromDirectory(modDir, zip, CompressionLevel.Optimal, true);
                    result.ZipPath = zip;
                    L(Loc.T("ZIP created: ", "ZIP creado: ") + zip + " (" + new FileInfo(zip).Length + " bytes)");
                }
                // Carpeta sin comprimir: solo si el usuario lo pide (o si no hay zip)
                bool keep = req.KeepFolder;
                if (req.AskKeepFolder != null) keep = req.AskKeepFolder();
                if (!req.CreateZip) keep = true;
                if (keep)
                {
                    string finalDir = Path.Combine(outRoot, modName);
                    if (Directory.Exists(finalDir))
                    {
                        L(Loc.T("The mod folder already existed and will be replaced: ", "La carpeta del mod ya existia y se reemplaza: ") + finalDir);
                        Directory.Delete(finalDir, true);
                    }
                    CopyDirectory(modDir, finalDir);
                    result.ModDir = finalDir;
                    L(Loc.T("Uncompressed folder created: ", "Carpeta sin comprimir creada: ") + finalDir);
                }
                else
                {
                    L(Loc.T("Uncompressed folder: not created (only the .zip is generated).", "Carpeta sin comprimir: no se crea (solo se genera el .zip)."));
                }
                L("");
                if (!string.IsNullOrEmpty(result.ZipPath)) L(Loc.T("DONE. ZIP: ", "LISTO. ZIP: ") + result.ZipPath);
                if (!string.IsNullOrEmpty(result.ModDir)) L(Loc.T("DONE. Mod folder: ", "LISTO. Carpeta del mod: ") + result.ModDir);
                return result;
            }
            finally
            {
                try { if (Directory.Exists(workRoot)) Directory.Delete(workRoot, true); } catch { }
            }
        }

        static void CopyDirectory(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
            foreach (string d in Directory.GetDirectories(src)) CopyDirectory(d, Path.Combine(dst, Path.GetFileName(d)));
        }

        static string CleanIni(string s)
        {
            if (s == null) return "";
            return s.Replace("\r", " ").Replace("\n", " ").Trim();
        }
    }
}
