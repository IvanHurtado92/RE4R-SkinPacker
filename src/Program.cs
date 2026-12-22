/*
 * RE4R Skin Packer - GUI (WinForms) + modo CLI (--pack ...)
 * Preset integrado: solo Leon Casual (cha004_00).
 * Otras skins / personajes: pestana Loc.T("Other skins / characters", "Otras skins / personajes") usando los .tex
 * originales del juego como plantilla (cabecera, mips, formato y alfa).
 */
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace SkinPacker
{
    public class SlotControl : GroupBox
    {
        public SlotDef Def;
        MainForm owner;
        Label lblSpec, lblPath, lblStatus;
        PictureBox pic;
        Button btnPick, btnClear, btnRemoveSlot;
        ComboBox cboConv, cboNoMap;

        public string FilePath;
        public ImageData Loaded;
        public InputEval Eval;
        public bool HasFile { get { return !string.IsNullOrEmpty(FilePath); } }
        public int ConvMode { get { return cboConv == null ? 0 : cboConv.SelectedIndex; } }
        public int NoMapMode { get { return cboNoMap == null ? 0 : cboNoMap.SelectedIndex; } }
        public bool IsNrmr { get { return Def.Kind == "nrmr"; } }

        public SlotControl(SlotDef def, MainForm ownerForm)
            : base()
        {
            Def = def; owner = ownerForm;
            Text = def.DisplayName + "   [" + (def.FileName ?? def.Key) + "]";
            Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            Size = new Size(930, IsNrmr ? 156 : 144);
            TabStop = false;

            Font fReg = new Font("Segoe UI", 9F, FontStyle.Regular);
            Font fSm = new Font("Segoe UI", 8.25F, FontStyle.Regular);
            int bx = 814;

            lblSpec = new Label();
            lblSpec.AutoSize = true; lblSpec.Location = new Point(12, 21);
            lblSpec.Text = Loc.T("Target: ", "Destino: ") + def.FormatLabel;
            lblSpec.ForeColor = Color.DimGray; lblSpec.Font = fSm;
            Controls.Add(lblSpec);

            pic = new PictureBox();
            pic.Location = new Point(12, 42); pic.Size = new Size(88, 88);
            pic.SizeMode = PictureBoxSizeMode.Zoom; pic.BorderStyle = BorderStyle.FixedSingle;
            pic.BackColor = Color.FromArgb(240, 240, 240);
            pic.Paint += delegate(object s, PaintEventArgs e)
            {
                if (pic.Image == null)
                    TextRenderer.DrawText(e.Graphics, Loc.T("No image", "Sin imagen"), fSm, new Rectangle(0, 0, pic.Width, pic.Height), Color.Gray,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            };
            Controls.Add(pic);

            lblPath = new Label();
            lblPath.Location = new Point(112, 42); lblPath.Size = new Size(692, 18);
            lblPath.AutoEllipsis = true; lblPath.Font = fReg; lblPath.ForeColor = Color.Gray;
            lblPath.Text = Loc.T("No image selected", "Ninguna imagen seleccionada");
            Controls.Add(lblPath);

            lblStatus = new Label();
            lblStatus.Location = new Point(112, 62); lblStatus.Size = new Size(702, IsNrmr ? 56 : 66);
            lblStatus.AutoSize = false; lblStatus.Font = fSm; lblStatus.ForeColor = Color.Gray;
            lblStatus.Text = "";
            Controls.Add(lblStatus);

            btnPick = new Button();
            btnPick.Location = new Point(bx, 40); btnPick.Size = new Size(104, 28);
            btnPick.Text = Loc.T("Choose...", "Elegir..."); btnPick.Font = fReg;
            btnPick.Click += delegate { PickFile(); };
            Controls.Add(btnPick);

            btnClear = new Button();
            btnClear.Location = new Point(bx, 72); btnClear.Size = new Size(104, 28);
            btnClear.Text = Loc.T("Clear", "Quitar"); btnClear.Font = fReg;
            btnClear.Click += delegate { SetFile(null); };
            Controls.Add(btnClear);

            if (def.IsCustom && !def.Locked)
            {
                btnRemoveSlot = new Button();
                btnRemoveSlot.Location = new Point(bx, 104); btnRemoveSlot.Size = new Size(104, 26);
                btnRemoveSlot.Text = Loc.T("Remove slot", "Quitar ranura"); btnRemoveSlot.Font = fSm;
                btnRemoveSlot.Click += delegate { if (owner != null) owner.RemoveCustomSlot(this); };
                Controls.Add(btnRemoveSlot);
            }
            else
            {
                Label lblDrag = new Label();
                lblDrag.Location = new Point(bx, 102); lblDrag.Size = new Size(104, 30);
                lblDrag.Text = Loc.T("or drop an image here", "o arrastra una imagen aqui"); lblDrag.Font = fSm; lblDrag.ForeColor = Color.Gray;
                Controls.Add(lblDrag);
            }

            if (IsNrmr)
            {
                Label l1 = new Label();
                l1.Location = new Point(112, 128); l1.Size = new Size(132, 18); l1.Text = Loc.T("Map convention:", "Convencion del mapa:");
                l1.Font = fSm; l1.ForeColor = Color.DimGray; Controls.Add(l1);
                cboConv = new ComboBox();
                cboConv.Location = new Point(246, 124); cboConv.Size = new Size(178, 24);
                cboConv.DropDownStyle = ComboBoxStyle.DropDownList; cboConv.Font = fSm;
                cboConv.Items.Add(Loc.T("Auto (detect)", "Automatico (detectar)"));
                cboConv.Items.Add(Loc.T("Force DirectX (Y-)", "Forzar DirectX (Y-)"));
                cboConv.Items.Add(Loc.T("Force OpenGL (flip G)", "Forzar OpenGL (invertir G)"));
                cboConv.SelectedIndex = 0;
                cboConv.SelectedIndexChanged += delegate { if (owner != null) owner.RefreshStatuses(); };
                Controls.Add(cboConv);

                if (!def.IsCustom)
                {
                    Label l2 = new Label();
                    l2.Location = new Point(430, 128); l2.Size = new Size(134, 18); l2.Text = Loc.T("If no nrmr loaded:", "Si no insertas nrmr:");
                    l2.Font = fSm; l2.ForeColor = Color.DimGray; Controls.Add(l2);
                    cboNoMap = new ComboBox();
                    cboNoMap.Location = new Point(566, 124); cboNoMap.Size = new Size(344, 24);
                    cboNoMap.DropDownStyle = ComboBoxStyle.DropDownList; cboNoMap.Font = fSm;
                    cboNoMap.Items.Add(Loc.T("Do not include (keep original)", "No incluir (conservar el original)"));
                    cboNoMap.Items.Add(Loc.T("Generate flat normal (safe)", "Generar normal plana (segura)"));
                    cboNoMap.Items.Add(Loc.T("Generate from albedo (approx.)", "Generar desde la albedo (aprox.)"));
                    cboNoMap.SelectedIndex = 0;
                    cboNoMap.SelectedIndexChanged += delegate { if (owner != null) owner.RefreshStatuses(); };
                    Controls.Add(cboNoMap);
                }
                else
                {
                    Label hint = new Label();
                    hint.Location = new Point(430, 128); hint.Size = new Size(474, 18);
                    hint.Text = Loc.T("Auto uses the curl test (flips G if OpenGL).", "Automatico usa el test de curl (invierte G si es OpenGL).");
                    hint.Font = fSm; hint.ForeColor = Color.DimGray; Controls.Add(hint);
                }
            }

            AttachDrop(this);
            AttachDrop(pic);
            AttachDrop(lblStatus);
            AttachDrop(lblPath);
        }

        void AttachDrop(Control c)
        {
            c.AllowDrop = true;
            c.DragEnter += delegate(object s, DragEventArgs e)
            {
                e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            };
            c.DragDrop += delegate(object s, DragEventArgs e)
            {
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files != null && files.Length > 0) SetFile(files[0]);
            };
        }

        void PickFile()
        {
            using (var ofd = new OpenFileDialog())
            {
                ofd.Title = Loc.T("Choose image for ", "Elegir imagen para ") + Def.Key;
                ofd.Filter = Loc.T("Images|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff;*.gif;*.tga|All files|*.*", "Imagenes|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff;*.gif;*.tga|Todos los archivos|*.*");
                if (owner != null && !string.IsNullOrEmpty(owner.LastDir) && Directory.Exists(owner.LastDir))
                    ofd.InitialDirectory = owner.LastDir;
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    if (owner != null) owner.LastDir = Path.GetDirectoryName(ofd.FileName);
                    SetFile(ofd.FileName);
                }
            }
        }

        public void SetFile(string path)
        {
            FilePath = path;
            Loaded = null; Eval = null;
            if (pic.Image != null) { pic.Image.Dispose(); pic.Image = null; }
            if (!string.IsNullOrEmpty(path))
            {
                try
                {
                    Loaded = ImageIO.Load(path);
                    Eval = Validator.Evaluate(Loaded, Def, owner != null && owner.AllowStretch, path);
                    pic.Image = MakeThumb(Loaded, 84);
                }
                catch (Exception ex)
                {
                    Eval = new InputEval();
                    Eval.Ok = false;
                    Eval.Message = ex.Message;
                    Loaded = null;
                }
            }
            pic.Invalidate();
            UpdateStatus();
            if (owner != null) owner.OnSlotChanged(this);
        }

        static Bitmap MakeThumb(ImageData img, int box)
        {
            Bitmap bmp = new Bitmap(box, box, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.FromArgb(240, 240, 240));
                using (Bitmap src = ImageIO.MakeBitmap(img))
                {
                    double sc = Math.Min((double)box / img.W, (double)box / img.H);
                    int dw = Math.Max(1, (int)Math.Round(img.W * sc));
                    int dh = Math.Max(1, (int)Math.Round(img.H * sc));
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.Half;
                    using (var ia = new ImageAttributes())
                    {
                        ia.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(src, new Rectangle((box - dw) / 2, (box - dh) / 2, dw, dh), 0, 0, img.W, img.H, GraphicsUnit.Pixel, ia);
                    }
                }
            }
            return bmp;
        }

        public void UpdateStatus()
        {
            lblPath.Text = HasFile ? FilePath : Loc.T("No image selected", "Ninguna imagen seleccionada");
            lblPath.ForeColor = HasFile ? Color.Black : Color.Gray;

            if (!HasFile)
            {
                if (Def.IsCustom)
                {
                    lblStatus.ForeColor = Color.Gray;
                    lblStatus.Text = Loc.T("No image: this slot will be skipped and the original game texture kept.", "Sin imagen: esta ranura se omitira y se conservara la textura original del juego.");
                    return;
                }
                if (IsNrmr)
                {
                    int mode = NoMapMode;
                    if (mode == 0)
                    {
                        lblStatus.ForeColor = Color.Gray;
                        lblStatus.Text = Loc.T("No normal map: skipped, the original game nrmr is kept.", "Sin mapa de normales: se omite y se conserva el nrmr original del juego.");
                    }
                    else if (mode == 1)
                    {
                        lblStatus.ForeColor = Color.FromArgb(0, 110, 60);
                        lblStatus.Text = Loc.T("No image: a flat normal (128,128,255) with the original Roughness alpha will be generated when building the mod.", "Sin imagen: se generara una normal plana (128,128,255) con el alfa Roughness original al generar el mod.");
                    }
                    else
                    {
                        bool badgeOk = owner != null && owner.BadgeReadyForGeneration();
                        lblStatus.ForeColor = badgeOk ? Color.FromArgb(170, 100, 0) : Color.Firebrick;
                        lblStatus.Text = badgeOk
                            ? Loc.T("No image: an approximate nrmr will be generated from the badge albedo (luminance; DirectX; original Roughness alpha).", "Sin imagen: se generara un nrmr aproximado a partir de la albedo del badge (luminancia; DirectX; alfa Roughness original).")
                            : Loc.T("To generate the nrmr from the albedo, load a valid image in the badge slot first.", "Para generar el nrmr desde la albedo, carga primero una imagen valida en el slot del badge.");
                    }
                }
                else
                {
                    lblStatus.ForeColor = Color.Gray;
                    lblStatus.Text = Loc.T("No image: this slot will be skipped and the original texture kept.", "Sin imagen: este slot se omitira y se conservara la textura original.");
                }
                return;
            }

            if (Eval == null) { lblStatus.ForeColor = Color.Firebrick; lblStatus.Text = Loc.T("ERROR: could not evaluate the image.", "ERROR: no se pudo evaluar la imagen."); return; }
            if (!Eval.Ok) { lblStatus.ForeColor = Color.Firebrick; lblStatus.Text = "ERROR: " + Eval.Message; return; }

            if (IsNrmr)
            {
                string conv;
                if (ConvMode == 0)
                    conv = Def.IsCustom
                        ? Loc.T("Convention: auto (curl test; G is flipped if OpenGL).", "Convencion: automatica (test de curl; si es OpenGL se invierte G).")
                        : Loc.T("Convention: auto (detected at build time from albedo/curl; G is flipped if OpenGL).", "Convencion: automatica (se detecta al generar con la albedo/curl; si es OpenGL se invierte G).");
                else if (ConvMode == 1) conv = Loc.T("Forced convention: DirectX (Y-), G is not flipped.", "Convencion forzada: DirectX (Y-), no se invierte G.");
                else conv = Loc.T("Forced convention: OpenGL (Y+), G will be flipped.", "Convencion forzada: OpenGL (Y+), se invertira G.");
                lblStatus.ForeColor = Eval.Warning ? Color.FromArgb(170, 100, 0) : Color.FromArgb(0, 110, 60);
                lblStatus.Text = (Eval.Warning ? Loc.T("WARNING - ", "AVISO - ") : Loc.T("OK - ", "OK - ")) + Eval.Message + "\r\n" + conv + Loc.T("Vectors will be renormalized.", " Se renormalizaran los vectores.");
            }
            else
            {
                lblStatus.ForeColor = Eval.Warning ? Color.FromArgb(170, 100, 0) : Color.FromArgb(0, 110, 60);
                lblStatus.Text = (Eval.Warning ? Loc.T("WARNING - ", "AVISO - ") : Loc.T("OK - ", "OK - ")) + Eval.Message;
            }
        }
    }

    // Dialogo para anadir una ranura personalizada a partir de un .tex original del juego.
    public class CustomSlotDialog : Form
    {
        MainForm owner;
        TextBox txtTex, txtRel, txtImg;
        ComboBox cboKind;
        Label lblTexInfo, lblImgStatus;
        PictureBox pic;
        ParsedTex parsed;
        string currentTex;
        ImageData previewImg;
        InputEval previewEval;
        string previewPath;
        public SlotDef ResultDef;
        public string ResultImagePath;

        public CustomSlotDialog(MainForm main, bool allowStretch)
        {
            owner = main;
            Text = Loc.T("Add custom slot (from an original .tex)", "Anadir ranura personalizada (desde un .tex original)");
            Font = new Font("Segoe UI", 9F, FontStyle.Regular);
            FormBorderStyle = FormBorderStyle.FixedDialog; MaximizeBox = false; MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(770, 446);
            Font fReg = new Font("Segoe UI", 9F, FontStyle.Regular);
            Font fSm = new Font("Segoe UI", 8.25F, FontStyle.Regular);

            AddLabel(Loc.T("1. ORIGINAL game .tex file (used as template: size, format, mips and alpha):", "1. Archivo .tex ORIGINAL del juego (se usa como plantilla: tamano, formato, mips y alfa):"), 14, 10, 730, fReg);
            txtTex = AddText("", 14, 32, 610, fReg); txtTex.ReadOnly = true;
            Button b1 = new Button(); b1.Location = new Point(630, 30); b1.Size = new Size(120, 26); b1.Text = Loc.T("Browse...", "Examinar..."); b1.Font = fReg;
            b1.Click += delegate { BrowseTex(); }; Controls.Add(b1);
            lblTexInfo = new Label(); lblTexInfo.Location = new Point(14, 62); lblTexInfo.Size = new Size(736, 34);
            lblTexInfo.Font = fSm; lblTexInfo.ForeColor = Color.DimGray; Controls.Add(lblTexInfo);

            AddLabel(Loc.T("Texture type:", "Tipo de textura:"), 14, 102, 120, fReg);
            cboKind = new ComboBox(); cboKind.Location = new Point(132, 98); cboKind.Size = new Size(268, 24);
            cboKind.DropDownStyle = ComboBoxStyle.DropDownList; cboKind.Font = fReg;
            cboKind.Items.Add(Loc.T("Albedo / color (sRGB)", "Albedo / color (sRGB)"));
            cboKind.Items.Add(Loc.T("Normal map (DirectX)", "Mapa de normales (DirectX)"));
            cboKind.Items.Add(Loc.T("Linear copy (mask / other)", "Copia lineal (mascara / otros)"));
            cboKind.SelectedIndex = 0;
            cboKind.SelectedIndexChanged += delegate { Revalidate(); };
            Controls.Add(cboKind);
            Label lKind = new Label(); lKind.Location = new Point(412, 102); lKind.Size = new Size(340, 34); lKind.Font = fSm; lKind.ForeColor = Color.DimGray;
            lKind.Text = Loc.T("Inferred from the name (_albd/_albm -> color, _nrmr -> normals); you can change it.", "Se deduce por el nombre (_albd/_albm -> color, _nrmr -> normales) y puedes cambiarlo.");
            Controls.Add(lKind);

            AddLabel(Loc.T("2. Relative path inside natives\\ (name and folder it will have in the mod):", "2. Ruta relativa dentro de natives\\ (nombre y carpeta que tendra en el mod):"), 14, 138, 730, fReg);
            txtRel = AddText("", 14, 160, 736, fReg);
            txtRel.TextChanged += delegate { Revalidate(); };
            Label lRel = new Label(); lRel.Location = new Point(14, 188); lRel.Size = new Size(736, 32); lRel.Font = fSm; lRel.ForeColor = Color.DimGray;
            lRel.Text = Loc.T("Inferred from the .tex if it is inside a 'natives' folder (e.g. stm\\_chainsaw\\character\\ch\\cha0\\cha002\\01\\cha002_01_jacket_albd.tex.143221013).", "Se deduce del .tex si esta dentro de una carpeta 'natives' (ej. stm\\_chainsaw\\character\\ch\\cha0\\cha002\\01\\cha002_01_jacket_albd.tex.143221013).");
            Controls.Add(lRel);

            AddLabel(Loc.T("3. New image (optional; you can also assign it later in the slot):", "3. Imagen nueva (opcional; tambien puedes asignarla despues en la ranura):"), 14, 224, 730, fReg);
            txtImg = AddText("", 14, 246, 590, fReg); txtImg.ReadOnly = true;
            Button b2 = new Button(); b2.Location = new Point(612, 244); b2.Size = new Size(138, 26); b2.Text = Loc.T("Choose image...", "Elegir imagen..."); b2.Font = fReg;
            b2.Click += delegate { BrowseImg(); }; Controls.Add(b2);

            pic = new PictureBox(); pic.Location = new Point(14, 280); pic.Size = new Size(88, 88); pic.BorderStyle = BorderStyle.FixedSingle;
            pic.BackColor = Color.FromArgb(240, 240, 240); pic.SizeMode = PictureBoxSizeMode.Zoom;
            Controls.Add(pic);
            lblImgStatus = new Label(); lblImgStatus.Location = new Point(112, 280); lblImgStatus.Size = new Size(638, 88);
            lblImgStatus.Font = fSm; lblImgStatus.ForeColor = Color.DimGray; Controls.Add(lblImgStatus);

            Button ok = new Button(); ok.Location = new Point(540, 396); ok.Size = new Size(100, 30); ok.Text = Loc.T("Add", "Anadir"); ok.Font = fReg;
            ok.Click += delegate { AcceptDialog(allowStretch); }; Controls.Add(ok);
            Button cancel = new Button(); cancel.Location = new Point(650, 396); cancel.Size = new Size(100, 30); cancel.Text = Loc.T("Cancel", "Cancelar"); cancel.Font = fReg;
            cancel.DialogResult = DialogResult.Cancel; Controls.Add(cancel);
            AcceptButton = ok; CancelButton = cancel;
            Revalidate();
        }

        void AddLabel(string text, int x, int y, int w, Font f)
        {
            Label l = new Label(); l.Location = new Point(x, y); l.Size = new Size(w, 18); l.Text = text; l.Font = f; Controls.Add(l);
        }
        TextBox AddText(string text, int x, int y, int w, Font f)
        {
            TextBox t = new TextBox(); t.Location = new Point(x, y); t.Size = new Size(w, 24); t.Text = text; t.Font = f; Controls.Add(t); return t;
        }

        void BrowseTex()
        {
            using (var ofd = new OpenFileDialog())
            {
                ofd.Title = Loc.T("Choose the original game .tex (or .tex.143221013)", "Elige el .tex original del juego (o .tex.143221013)");
                ofd.Filter = Loc.T("RE4R textures|*.tex.143221013;*.tex|All files|*.*", "Texturas RE4R|*.tex.143221013;*.tex|Todos los archivos|*.*");
                if (ofd.ShowDialog(this) == DialogResult.OK) SetTex(ofd.FileName);
            }
        }

        void SetTex(string path)
        {
            currentTex = path; txtTex.Text = path; parsed = null;
            try
            {
                byte[] b = File.ReadAllBytes(path);
                parsed = TexTemplateTools.Parse(b);
                cboKind.SelectedIndex = KindToIndex(CustomSlotStore.InferKind(Path.GetFileName(path)));
                string rel = CustomSlotStore.InferRelPath(path);
                txtRel.Text = rel ?? Path.GetFileName(path);
            }
            catch (Exception ex)
            {
                lblTexInfo.ForeColor = Color.Firebrick;
                lblTexInfo.Text = "ERROR: " + ex.Message;
                return;
            }
            Revalidate();
        }

        static int KindToIndex(string k) { if (k == "nrmr") return 1; if (k == "linear") return 2; return 0; }
        static string IndexToKind(int i) { if (i == 1) return "nrmr"; if (i == 2) return "linear"; return "albedo"; }

        void BrowseImg()
        {
            using (var ofd = new OpenFileDialog())
            {
                ofd.Title = Loc.T("Choose new image", "Elegir imagen nueva");
                ofd.Filter = Loc.T("Images|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff;*.gif;*.tga|All files|*.*", "Imagenes|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff;*.gif;*.tga|Todos los archivos|*.*");
                if (ofd.ShowDialog(this) == DialogResult.OK) SetImg(ofd.FileName);
            }
        }

        void SetImg(string path)
        {
            previewPath = path; txtImg.Text = path ?? ""; previewImg = null; previewEval = null;
            if (pic.Image != null) { pic.Image.Dispose(); pic.Image = null; }
            if (!string.IsNullOrEmpty(path))
            {
                try
                {
                    previewImg = ImageIO.Load(path);
                    Bitmap bmp = new Bitmap(84, 84, PixelFormat.Format32bppArgb);
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.FromArgb(240, 240, 240));
                        using (Bitmap src = ImageIO.MakeBitmap(previewImg))
                        {
                            double sc = Math.Min(84.0 / previewImg.W, 84.0 / previewImg.H);
                            int dw = Math.Max(1, (int)Math.Round(previewImg.W * sc)), dh = Math.Max(1, (int)Math.Round(previewImg.H * sc));
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.Half;
                            using (var ia = new ImageAttributes()) { ia.SetWrapMode(WrapMode.TileFlipXY); g.DrawImage(src, new Rectangle((84 - dw) / 2, (84 - dh) / 2, dw, dh), 0, 0, previewImg.W, previewImg.H, GraphicsUnit.Pixel, ia); }
                        }
                    }
                    pic.Image = bmp;
                }
                catch (Exception ex)
                {
                    previewEval = new InputEval(); previewEval.Ok = false; previewEval.Message = ex.Message;
                }
            }
            pic.Invalidate();
            Revalidate();
        }

        SlotDef BuildTempDef()
        {
            if (parsed == null) return null;
            var d = new SlotDef();
            d.IsCustom = true; d.Kind = IndexToKind(cboKind.SelectedIndex); d.DdsFormat = DdsFormats.Name(parsed.Dxgi);
            d.Dxgi = parsed.Dxgi; d.Mips = parsed.Mips; d.TargetW = parsed.W; d.TargetH = parsed.H;
            d.AlphaFile = "tmp"; d.AlphaLabel = "mascara original"; d.Key = "tmp";
            return d;
        }

        void Revalidate()
        {
            if (parsed == null) { lblTexInfo.ForeColor = Color.DimGray; lblTexInfo.Text = Loc.T("Choose an extracted game .tex (natives\\...).", "Elige un archivo .tex extraido del juego (natives\\...)."); return; }
            string kind = IndexToKind(cboKind.SelectedIndex);
            string why;
            string info = parsed.W + "x" + parsed.H + " | " + DdsFormats.Name(parsed.Dxgi) + " | " + parsed.Mips + " mips | " + Math.Round(parsed.DataLen / 1024.0 / 1024.0, 2) + " MB datos";
            if (!KindNames.ValidForFormat(kind, parsed.Dxgi, out why))
            {
                lblTexInfo.ForeColor = Color.Firebrick; lblTexInfo.Text = info + "\r\nERROR: " + why; return;
            }
            string rerr;
            if (!CustomSlotStore.ValidRelPath(txtRel.Text, out rerr))
            {
                lblTexInfo.ForeColor = Color.Firebrick; lblTexInfo.Text = info + "\r\nERROR: " + rerr; return;
            }
            lblTexInfo.ForeColor = Color.FromArgb(0, 110, 60);
            lblTexInfo.Text = Loc.T("Valid template: ", "Plantilla valida: ") + info;

            if (string.IsNullOrEmpty(previewPath) || previewImg == null)
            {
                lblImgStatus.ForeColor = Color.DimGray;
                lblImgStatus.Text = Loc.T("No new image yet: the slot will be created and you can assign an image to it in the tab.", "Sin imagen nueva por ahora: se creara la ranura y podras asignarle una imagen en la pestana.");
                return;
            }
            SlotDef td = BuildTempDef();
            InputEval ev = Validator.Evaluate(previewImg, td, owner != null && owner.AllowStretch, previewPath);
            if (!ev.Ok) { lblImgStatus.ForeColor = Color.Firebrick; lblImgStatus.Text = Loc.T("ERROR in image: ", "ERROR en la imagen: ") + ev.Message; return; }
            lblImgStatus.ForeColor = ev.Warning ? Color.FromArgb(170, 100, 0) : Color.FromArgb(0, 110, 60);
            lblImgStatus.Text = (ev.Warning ? Loc.T("WARNING - ", "AVISO - ") : Loc.T("OK - ", "OK - ")) + ev.Message;
        }

        void AcceptDialog(bool allowStretch)
        {
            try
            {
                if (parsed == null || string.IsNullOrEmpty(currentTex)) throw new Exception(Loc.T("Choose the original .tex file first.", "Elige primero el archivo .tex original."));
                string kind = IndexToKind(cboKind.SelectedIndex);
                string why;
                if (!KindNames.ValidForFormat(kind, parsed.Dxgi, out why)) throw new Exception(why);
                string rerr;
                if (!CustomSlotStore.ValidRelPath(txtRel.Text, out rerr)) throw new Exception(rerr);
                if (!string.IsNullOrEmpty(previewPath))
                {
                    if (previewImg == null) throw new Exception(Loc.T("Could not read the selected image.", "No se pudo leer la imagen seleccionada."));
                    SlotDef td = BuildTempDef();
                    InputEval ev = Validator.Evaluate(previewImg, td, allowStretch, previewPath);
                    if (!ev.Ok) throw new Exception(ev.Message);
                }
                ResultDef = CustomSlotStore.CreateOrUpdate(currentTex, kind, txtRel.Text, null);
                ResultImagePath = string.IsNullOrEmpty(previewPath) ? null : previewPath;
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, Loc.T("Could not add the slot", "No se pudo anadir la ranura"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    public class MainForm : Form
    {
        public SlotControl Badge, Upper, Nrmr;
        TabControl tabs;
        TabPage tabLeon, tabCustom;
        Panel presetPanel, customPanel;
        ComboBox cboPreset;
        Label lblPresetInfo;
        List<PresetDef> presets;
        PresetDef currentPreset;
        List<SlotControl> presetControls = new List<SlotControl>();
        Dictionary<string, Dictionary<string, string>> savedPresetFiles = new Dictionary<string, Dictionary<string, string>>();
        Button btnAddCustom;
        Label lblCustomEmpty;
        List<SlotControl> customSlots = new List<SlotControl>();
        TextBox txtName, txtAuthor, txtVersion, txtDesc, txtOut, txtLog;
        CheckBox chkExtra, chkStretch;
        ComboBox cboLang;
        Button btnGenerate, btnBrowse, btnOpenOut;
        Label lblGenStatus;
        string lastDir = "";
        bool running = false;

        public string LastDir { get { return lastDir; } set { lastDir = value; } }
        public bool AllowStretch { get { return chkStretch.Checked; } }
        public bool BadgeReadyForGeneration()
        {
            return Badge.HasFile && Badge.Eval != null && Badge.Eval.Ok;
        }

        public MainForm()
        {
            Text = "RE4R Skin Packer  -  RE Engine (RE4 Remake)";
            Font = new Font("Segoe UI", 9F, FontStyle.Regular);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1000, 908);
            BackColor = SystemColors.Control;

            Label title = new Label();
            title.Location = new Point(15, 6); title.AutoSize = true;
            title.Text = "RE4R Skin Packer"; title.Font = new Font("Segoe UI", 15F, FontStyle.Bold);
            Controls.Add(title);
            Label sub = new Label();
            sub.Location = new Point(17, 34); sub.AutoSize = true;
            sub.Text = Loc.T("Presets: Leon (multiple outfits), Ashley, Ada, Luis, HUNK and Wesker. Or any other skin from 'Other skins / characters' using its original .tex files.", "Presets: Leon (varios outfits), Ashley, Ada, Luis, HUNK y Wesker. O cualquier otra skin desde 'Otras skins / personajes' con sus .tex originales.");
            sub.ForeColor = Color.DimGray;
            Controls.Add(sub);

            Font fReg = new Font("Segoe UI", 9F, FontStyle.Regular);
            Label lblLang = new Label();
            lblLang.Location = new Point(724, 12); lblLang.AutoSize = true;
            lblLang.Text = Loc.T("Language:", "Idioma:"); lblLang.ForeColor = Color.DimGray; lblLang.Font = fReg;
            Controls.Add(lblLang);
            cboLang = new ComboBox();
            cboLang.Location = new Point(790, 8); cboLang.Size = new Size(110, 24);
            cboLang.DropDownStyle = ComboBoxStyle.DropDownList; cboLang.Font = fReg;
            cboLang.Items.Add("English");
            cboLang.Items.Add("Español");
            cboLang.SelectedIndex = Loc.IsSpanish ? 1 : 0;
            cboLang.SelectedIndexChanged += delegate
            {
                string want = cboLang.SelectedIndex == 1 ? "es" : "en";
                if (want == Loc.Language) return;
                Loc.SaveLanguage(want);
                MessageBox.Show(this,
                    want == "es" ? "Idioma cambiado. La aplicacion se reiniciara." : "Language changed. The application will restart.",
                    want == "es" ? "Idioma" : "Language", MessageBoxButtons.OK, MessageBoxIcon.Information);
                Application.Restart();
            };
            Controls.Add(cboLang);

            var defs = Slots.All();

            tabs = new TabControl();
            tabs.Location = new Point(15, 52); tabs.Size = new Size(970, 524);
            tabs.Font = fReg;
            Controls.Add(tabs);

            // ----- Pestana 1: presets (selector + ranuras del preset) -----
            tabLeon = new TabPage(Loc.T("Presets (characters / skins)", "Presets (personajes / skins)"));
            tabLeon.UseVisualStyleBackColor = false; tabLeon.BackColor = SystemColors.Control;
            tabs.TabPages.Add(tabLeon);
            Label lPre = new Label();
            lPre.Location = new Point(8, 9); lPre.AutoSize = true; lPre.Text = Loc.T("Preset:", "Preset:"); lPre.Font = fReg;
            tabLeon.Controls.Add(lPre);
            cboPreset = new ComboBox();
            cboPreset.Location = new Point(60, 5); cboPreset.Size = new Size(400, 24);
            cboPreset.DropDownStyle = ComboBoxStyle.DropDownList; cboPreset.Font = fReg;
            tabLeon.Controls.Add(cboPreset);
            lblPresetInfo = new Label();
            lblPresetInfo.Location = new Point(470, 9); lblPresetInfo.Size = new Size(480, 18);
            lblPresetInfo.AutoEllipsis = true; lblPresetInfo.Font = new Font("Segoe UI", 8.25F); lblPresetInfo.ForeColor = Color.DimGray;
            tabLeon.Controls.Add(lblPresetInfo);
            presetPanel = new Panel();
            presetPanel.Location = new Point(2, 34); presetPanel.Size = new Size(956, 462);
            presetPanel.AutoScroll = true; presetPanel.BackColor = SystemColors.Control;
            tabLeon.Controls.Add(presetPanel);
            Badge = new SlotControl(defs[0], this);
            Badge.Location = new Point(2, 2);
            presetPanel.Controls.Add(Badge);
            Upper = new SlotControl(defs[1], this);
            Upper.Location = new Point(2, 150);
            presetPanel.Controls.Add(Upper);
            Nrmr = new SlotControl(defs[2], this);
            Nrmr.Location = new Point(2, 298);
            presetPanel.Controls.Add(Nrmr);

            // ----- Pestana 2: ranuras personalizadas -----
            tabCustom = new TabPage(Loc.T("Other skins / characters", "Otras skins / personajes"));
            tabCustom.UseVisualStyleBackColor = false; tabCustom.BackColor = SystemColors.Control;
            tabs.TabPages.Add(tabCustom);
            btnAddCustom = new Button();
            btnAddCustom.Location = new Point(4, 6); btnAddCustom.Size = new Size(244, 27);
            btnAddCustom.Text = Loc.T("Add slot from original .tex...", "Anadir ranura desde .tex original..."); btnAddCustom.Font = fReg;
            btnAddCustom.Click += delegate { AddCustomSlotClicked(); };
            tabCustom.Controls.Add(btnAddCustom);
            Label customInfo = new Label();
            customInfo.Location = new Point(256, 6); customInfo.Size = new Size(696, 32);
            customInfo.Font = new Font("Segoe UI", 8.25F);
            customInfo.ForeColor = Color.DimGray;
            customInfo.Text = Loc.T("For other characters/outfits: choose the original .tex from your game as template and the new image. The app keeps the exact size, format, mips, alpha and name/path the game needs.", "Para otros personajes/outfits: elige el .tex original de tu juego como plantilla y la imagen nueva. La app conserva tamano, formato, mips, alfa y el nombre/ruta exactos que necesita el juego.");
            tabCustom.Controls.Add(customInfo);
            customPanel = new Panel();
            customPanel.Location = new Point(2, 40); customPanel.Size = new Size(956, 456);
            customPanel.AutoScroll = true; customPanel.BackColor = SystemColors.Control;
            tabCustom.Controls.Add(customPanel);
            lblCustomEmpty = new Label();
            lblCustomEmpty.Location = new Point(12, 12); lblCustomEmpty.AutoSize = true;
            lblCustomEmpty.Font = fReg; lblCustomEmpty.ForeColor = Color.DimGray;
            lblCustomEmpty.Text = Loc.T("No custom slots yet. Click 'Add slot from original .tex...' to add textures from other characters or outfits.", "Aun no hay ranuras personalizadas. Pulsa 'Anadir ranura desde .tex original...' para agregar texturas de otros personajes u outfits.");
            customPanel.Controls.Add(lblCustomEmpty);

            // ----- Opciones -----
            GroupBox grp = new GroupBox();
            grp.Location = new Point(15, 580); grp.Size = new Size(970, 170);
            grp.Text = Loc.T("Mod options", "Opciones del mod"); grp.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
            Controls.Add(grp);

            grp.Controls.Add(MakeLabel(Loc.T("Mod name:", "Nombre del mod:"), 14, 28, fReg));
            txtName = MakeText("Mi Skin Leon", 118, 24, 214, fReg); grp.Controls.Add(txtName);
            grp.Controls.Add(MakeLabel(Loc.T("Author:", "Autor:"), 348, 28, fReg));
            txtAuthor = MakeText("", 398, 24, 140, fReg); grp.Controls.Add(txtAuthor);
            grp.Controls.Add(MakeLabel(Loc.T("Version:", "Version:"), 552, 28, fReg));
            txtVersion = MakeText("1.0", 618, 24, 60, fReg); grp.Controls.Add(txtVersion);

            grp.Controls.Add(MakeLabel(Loc.T("Description:", "Descripcion:"), 14, 58, fReg));
            txtDesc = MakeText(Loc.T("Custom skin for RE4 Remake", "Skin personalizada para RE4 Remake"), 118, 54, 832, fReg); grp.Controls.Add(txtDesc);

            grp.Controls.Add(MakeLabel(Loc.T("Output folder:", "Carpeta de salida:"), 14, 90, fReg));
            txtOut = MakeText(Path.Combine(Packer.AppDir, "output"), 140, 86, 616, fReg); grp.Controls.Add(txtOut);
            btnBrowse = new Button();
            btnBrowse.Location = new Point(764, 84); btnBrowse.Size = new Size(96, 27);
            btnBrowse.Text = Loc.T("Browse...", "Examinar..."); btnBrowse.Font = fReg;
            btnBrowse.Click += delegate
            {
                using (var fbd = new FolderBrowserDialog())
                {
                    fbd.Description = Loc.T("Folder where the mod will be created", "Carpeta donde se creara el mod");
                    fbd.SelectedPath = Directory.Exists(txtOut.Text) ? txtOut.Text : Packer.AppDir;
                    if (fbd.ShowDialog(this) == DialogResult.OK) txtOut.Text = fbd.SelectedPath;
                }
            };
            grp.Controls.Add(btnBrowse);
            btnOpenOut = new Button();
            btnOpenOut.Location = new Point(868, 84); btnOpenOut.Size = new Size(86, 27);
            btnOpenOut.Text = Loc.T("Open", "Abrir"); btnOpenOut.Font = fReg;
            btnOpenOut.Click += delegate { OpenFolder(txtOut.Text); };
            grp.Controls.Add(btnOpenOut);

            chkExtra = new CheckBox();
            chkExtra.Location = new Point(14, 118); chkExtra.AutoSize = true; chkExtra.Font = fReg;
            chkExtra.Text = Loc.T("Include extra .tex copies (besides .tex.143221013)", "Incluir copias .tex extra (ademas de .tex.143221013)");
            chkExtra.Checked = false;
            grp.Controls.Add(chkExtra);

            chkStretch = new CheckBox();
            chkStretch.Location = new Point(436, 118); chkStretch.AutoSize = true; chkStretch.Font = fReg;
            chkStretch.Text = Loc.T("Allow non-square images (stretch)", "Permitir imagenes no cuadradas (estirar)");
            chkStretch.Checked = false;
            chkStretch.CheckedChanged += delegate { RefreshStatuses(); };
            grp.Controls.Add(chkStretch);

            Label note = new Label();
            note.Location = new Point(14, 144); note.Size = new Size(944, 18); note.Font = new Font("Segoe UI", 8.25F); note.ForeColor = Color.DimGray;
            note.Text = Loc.T("Original masks are preserved (Dielectric / Metallic / Roughness). Each preset brings its slots with the original game names and paths.", "Se conservan las mascaras originales (Dielectric / Metallic / Roughness). Cada preset trae sus ranuras con nombre y ruta originales del juego.");
            grp.Controls.Add(note);

            btnGenerate = new Button();
            btnGenerate.Location = new Point(15, 756); btnGenerate.Size = new Size(232, 34);
            btnGenerate.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
            btnGenerate.Text = Loc.T("Generate mod (.zip)", "Generar mod (.zip)");
            btnGenerate.Click += btnGenerate_Click;
            Controls.Add(btnGenerate);

            lblGenStatus = new Label();
            lblGenStatus.Location = new Point(260, 764); lblGenStatus.Size = new Size(720, 20);
            lblGenStatus.Font = fReg; lblGenStatus.ForeColor = Color.DimGray;
            lblGenStatus.Text = Loc.T("Ready. Choose your images and click Generate.", "Listo. Elige tus imagenes y pulsa Generar.");
            Controls.Add(lblGenStatus);

            txtLog = new TextBox();
            txtLog.Location = new Point(15, 796); txtLog.Size = new Size(970, 98);
            txtLog.Multiline = true; txtLog.ReadOnly = true; txtLog.ScrollBars = ScrollBars.Vertical;
            txtLog.BackColor = Color.White; txtLog.Font = new Font("Consolas", 8.5F); txtLog.WordWrap = false;
            Controls.Add(txtLog);

            // cargar ranuras personalizadas guardadas
            foreach (SlotDef d in CustomSlotStore.LoadAll()) AddCustomSlotControl(d);

            // cargar presets (integrado + presets extraidos del juego)
            presets = PresetStore.LoadAll();
            foreach (PresetDef p in presets) cboPreset.Items.Add(p.DisplayName);
            currentPreset = presets[0];
            lblPresetInfo.Text = currentPreset.Note;
            cboPreset.SelectedIndex = 0;
            cboPreset.SelectedIndexChanged += delegate { OnPresetChanged(); };
            RefreshStatuses();
        }

        void SaveCurrentPresetFiles()
        {
            if (currentPreset == null || currentPreset.IsBuiltin) return;
            var dict = new Dictionary<string, string>();
            foreach (SlotControl sc in presetControls)
                if (sc.HasFile) dict[sc.Def.Key] = sc.FilePath;
            savedPresetFiles[currentPreset.Id] = dict;
        }

        void OnPresetChanged()
        {
            if (presets == null || cboPreset.SelectedIndex < 0) return;
            PresetDef newP = presets[cboPreset.SelectedIndex];
            if (currentPreset != null && currentPreset != newP && !currentPreset.IsBuiltin) SaveCurrentPresetFiles();
            currentPreset = newP;
            lblPresetInfo.Text = newP.Note;
            foreach (SlotControl sc in presetControls) { presetPanel.Controls.Remove(sc); sc.Dispose(); }
            presetControls.Clear();
            if (newP.IsBuiltin)
            {
                Badge.Visible = true; Upper.Visible = true; Nrmr.Visible = true;
                presetPanel.AutoScrollMinSize = new Size(0, 0);
            }
            else
            {
                Badge.Visible = false; Upper.Visible = false; Nrmr.Visible = false;
                Dictionary<string, string> saved = null;
                savedPresetFiles.TryGetValue(newP.Id, out saved);
                int y = 2;
                foreach (SlotDef d in newP.Slots)
                {
                    SlotControl sc = new SlotControl(d, this);
                    sc.Location = new Point(2, y);
                    presetPanel.Controls.Add(sc);
                    presetControls.Add(sc);
                    y += sc.Height + 4;
                    if (saved != null && saved.ContainsKey(d.Key) && File.Exists(saved[d.Key])) sc.SetFile(saved[d.Key]);
                }
                presetPanel.AutoScrollMinSize = new Size(0, y + 4);
            }
            try { presetPanel.AutoScrollPosition = new Point(0, 0); } catch { }
            RefreshStatuses();
        }

        bool IsBuiltinPresetSelected { get { return currentPreset == null || currentPreset.IsBuiltin; } }

        Label MakeLabel(string text, int x, int y, Font f)
        {
            Label l = new Label(); l.Location = new Point(x, y); l.AutoSize = true; l.Text = text; l.Font = f; return l;
        }
        TextBox MakeText(string text, int x, int y, int w, Font f)
        {
            TextBox t = new TextBox(); t.Location = new Point(x, y); t.Size = new Size(w, 24); t.Text = text; t.Font = f; return t;
        }

        public void OnSlotChanged(SlotControl s) { RefreshStatuses(); }

        public void RefreshStatuses()
        {
            if (Badge == null || Upper == null || Nrmr == null) return;
            Badge.UpdateStatus(); Upper.UpdateStatus(); Nrmr.UpdateStatus();
            foreach (SlotControl sc in presetControls) sc.UpdateStatus();
            foreach (SlotControl sc in customSlots) sc.UpdateStatus();
        }

        void AddCustomSlotClicked()
        {
            using (var dlg = new CustomSlotDialog(this, AllowStretch))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.ResultDef != null)
                {
                    SlotControl sc = AddCustomSlotControl(dlg.ResultDef);
                    tabs.SelectedTab = tabCustom;
                    if (!string.IsNullOrEmpty(dlg.ResultImagePath) && File.Exists(dlg.ResultImagePath)) sc.SetFile(dlg.ResultImagePath);
                    RefreshStatuses();
                }
            }
        }

        SlotControl AddCustomSlotControl(SlotDef def)
        {
            SlotControl sc = new SlotControl(def, this);
            customSlots.Add(sc);
            customPanel.Controls.Add(sc);
            RepositionCustomSlots();
            UpdateCustomTabUI();
            return sc;
        }

        void RepositionCustomSlots()
        {
            int y = 4;
            foreach (SlotControl sc in customSlots)
            {
                sc.Location = new Point(2, y);
                y += sc.Height + 4;
            }
            customPanel.AutoScrollMinSize = new Size(0, y + 4);
        }

        void UpdateCustomTabUI()
        {
            lblCustomEmpty.Visible = customSlots.Count == 0;
            tabCustom.Text = Loc.T("Other skins / characters (", "Otras skins / personajes (") + customSlots.Count + ")";
        }

        public void RemoveCustomSlot(SlotControl sc)
        {
            if (sc == null) return;
            if (MessageBox.Show(this, Loc.T("Remove slot '", "¿Quitar la ranura '") + sc.Def.DisplayName + Loc.T("'?\r\nIts saved template (header and alpha mask) will be deleted. Original images are not touched.", "'?\r\nSe borrara su plantilla guardada (cabecera y mascara alfa). Las imagenes originales no se tocan."),
                Loc.T("Remove slot", "Quitar ranura"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            CustomSlotStore.Remove(sc.Def);
            customSlots.Remove(sc);
            customPanel.Controls.Remove(sc);
            sc.Dispose();
            RepositionCustomSlots();
            UpdateCustomTabUI();
            RefreshStatuses();
        }

        void AppendLog(string s)
        {
            if (IsDisposed) return;
            if (InvokeRequired) { BeginInvoke((MethodInvoker)delegate { AppendLog(s); }); return; }
            txtLog.AppendText(s + "\r\n");
            txtLog.SelectionStart = txtLog.TextLength;
            txtLog.ScrollToCaret();
        }

        void btnGenerate_Click(object sender, EventArgs e)
        {
            if (running) return;
            var errors = new List<string>();
            foreach (SlotControl sc in new SlotControl[] { Badge, Upper, Nrmr })
            {
                if (sc.HasFile && (sc.Eval == null || !sc.Eval.Ok))
                    errors.Add("- " + sc.Def.Key + ": " + (sc.Eval == null ? Loc.T("could not read the image.", "no se pudo leer la imagen.") : sc.Eval.Message));
            }
            foreach (SlotControl sc in presetControls)
            {
                if (sc.HasFile && (sc.Eval == null || !sc.Eval.Ok))
                    errors.Add("- " + sc.Def.Key + ": " + (sc.Eval == null ? Loc.T("could not read the image.", "no se pudo leer la imagen.") : sc.Eval.Message));
            }
            foreach (SlotControl sc in customSlots)
            {
                if (sc.HasFile && (sc.Eval == null || !sc.Eval.Ok))
                    errors.Add("- " + sc.Def.Key + ": " + (sc.Eval == null ? Loc.T("could not read the image.", "no se pudo leer la imagen.") : sc.Eval.Message));
            }
            if (string.IsNullOrWhiteSpace(txtName.Text)) errors.Add(Loc.T("- Mod name is missing.", "- Falta el nombre del mod."));
            if (string.IsNullOrWhiteSpace(txtOut.Text)) errors.Add(Loc.T("- Output folder is missing.", "- Falta la carpeta de salida."));
            bool anyPreset = presetControls.Exists(delegate(SlotControl s) { return s.HasFile; });
            bool anyCustom = customSlots.Exists(delegate(SlotControl s) { return s.HasFile; });
            bool anyBuiltin = IsBuiltinPresetSelected && (Badge.HasFile || Upper.HasFile || Nrmr.HasFile || Nrmr.NoMapMode != 0);
            if (!anyBuiltin && !anyPreset && !anyCustom)
                errors.Add(Loc.T("- No images loaded. Choose at least one in the current preset or in 'Other skins / characters'.", "- No hay ninguna imagen cargada. Elige al menos una en el preset actual o en 'Otras skins / personajes'."));
            if (IsBuiltinPresetSelected && Nrmr.NoMapMode == 2 && !Nrmr.HasFile && !BadgeReadyForGeneration())
                errors.Add(Loc.T("- To generate the nrmr from the albedo you need a valid image in the badge slot (Leon Casual preset).", "- Para generar el nrmr desde la albedo necesitas una imagen valida en el slot del badge (preset Leon Casual)."));
            if (!File.Exists(Packer.TexconvPath) || !Directory.Exists(Packer.TemplatesDir))
                errors.Add(Loc.T("- Application files are missing (tools\\texconv.exe or templates\\).", "- Faltan archivos de la aplicacion (tools\\texconv.exe o templates\\)."));
            if (errors.Count > 0)
            {
                MessageBox.Show(this, string.Join("\r\n", errors.ToArray()), Loc.T("Check your settings", "Revisa la configuracion"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            var req = new PackRequest();
            if (IsBuiltinPresetSelected)
            {
                req.BadgePath = Badge.FilePath;
                req.UpperPath = Upper.FilePath;
                req.NrmrPath = Nrmr.FilePath;
                req.NrmrMode = Nrmr.NoMapMode;
                req.NrmrConv = Nrmr.ConvMode;
            }
            req.AllowStretch = chkStretch.Checked;
            req.CreateZip = true;
            req.AskKeepFolder = AskKeepFolderOnUi;
            req.ExtraTex = chkExtra.Checked;
            req.ModName = txtName.Text.Trim();
            req.Author = txtAuthor.Text.Trim();
            req.Version = string.IsNullOrWhiteSpace(txtVersion.Text) ? "1.0" : txtVersion.Text.Trim();
            req.Description = txtDesc.Text.Trim();
            req.OutputDir = txtOut.Text.Trim();
            if (!IsBuiltinPresetSelected)
            {
                foreach (SlotControl sc in presetControls)
                {
                    if (!sc.HasFile) continue;
                    var cr = new CustomSlotRequest();
                    cr.Def = sc.Def; cr.ImagePath = sc.FilePath; cr.ConvMode = sc.ConvMode;
                    req.CustomSlots.Add(cr);
                }
            }
            foreach (SlotControl sc in customSlots)
            {
                if (!sc.HasFile) continue;
                var cr = new CustomSlotRequest();
                cr.Def = sc.Def; cr.ImagePath = sc.FilePath; cr.ConvMode = sc.ConvMode;
                req.CustomSlots.Add(cr);
            }

            running = true;
            btnGenerate.Enabled = false;
            lblGenStatus.ForeColor = Color.SteelBlue;
            lblGenStatus.Text = Loc.T("Processing images and building the mod...", "Procesando imagenes y generando el mod...");
            txtLog.Clear();

            Thread th = new Thread(delegate()
            {
                PackResult res = null; string err = null;
                try { res = Packer.Run(req, delegate(string line) { AppendLog(line); }); }
                catch (Exception ex) { err = ex.Message; }
                BeginInvoke((MethodInvoker)delegate { OnPackDone(res, err); });
            });
            th.IsBackground = true;
            th.Start();
        }

        bool AskKeepFolderOnUi()
        {
            if (IsDisposed || !IsHandleCreated) return false;
            object r = Invoke(new Func<bool>(delegate
            {
                string msg = Loc.T("The .zip has already been created.\n\nDo you also want to create the uncompressed folder?\n\nYes = .zip + folder\nNo = .zip only",
                                   "El .zip ya fue creado.\n\n¿Quieres crear tambien la carpeta sin comprimir?\n\nSi = .zip + carpeta\nNo = solo .zip");
                return MessageBox.Show(this, msg, Loc.T("Uncompressed folder", "Carpeta sin comprimir"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
            }));
            return (bool)r;
        }

        void OnPackDone(PackResult res, string err)
        {
            running = false;
            btnGenerate.Enabled = true;
            if (err != null)
            {
                lblGenStatus.ForeColor = Color.Firebrick;
                lblGenStatus.Text = Loc.T("Error while generating. Check the log.", Loc.T("Error while generating. Check the log.", "Error al generar. Revisa el registro."));
                AppendLog("ERROR: " + err);
                MessageBox.Show(this, Loc.T("Could not generate the mod:\r\n\r\n", "No se pudo generar el mod:\r\n\r\n") + err, Loc.T("Error", "Error"), MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
            lblGenStatus.ForeColor = Color.FromArgb(0, 110, 60);
            lblGenStatus.Text = Loc.T("Mod generated successfully.", "Mod generado correctamente.");
            string msg = Loc.T("Mod generated successfully:", "Mod generado correctamente:") + "\r\n\r\n";
            if (!string.IsNullOrEmpty(res.ZipPath)) msg += "ZIP: " + res.ZipPath + "\r\n";
            if (!string.IsNullOrEmpty(res.ModDir)) msg += Loc.T("Folder: ", "Carpeta: ") + res.ModDir + "\r\n";
            string openDir = !string.IsNullOrEmpty(res.ZipPath) ? Path.GetDirectoryName(res.ZipPath) : res.ModDir;
            msg += "\r\n" + Loc.T("Open the output folder?", "¿Abrir la carpeta de salida?");
            if (MessageBox.Show(this, msg, Loc.T("Done", "Listo"), MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                OpenFolder(openDir);
        }

        void OpenFolder(string path)
        {
            try
            {
                if (Directory.Exists(path)) Process.Start("explorer.exe", "\"" + path + "\"");
                else MessageBox.Show(this, Loc.T("The folder does not exist yet:\r\n", "La carpeta no existe todavia:\r\n") + path, Loc.T("Open folder", "Abrir carpeta"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Loc.T("Open folder", "Abrir carpeta"), MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Loc.LoadSettings();
            if (args.Length > 0 && args[0] == "--pack")
                return RunCli(args);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
            return 0;
        }

        static int RunCli(string[] args)
        {
            var req = new PackRequest();
            var customRaw = new List<string>();
            var presetSlotRaw = new List<string>();
            string logPath = null;
            try
            {
                for (int i = 1; i < args.Length; i++)
                {
                    string a = args[i];
                    switch (a)
                    {
                        case "--badge": req.BadgePath = args[++i]; break;
                        case "--upper": req.UpperPath = args[++i]; break;
                        case "--nrmr": req.NrmrPath = args[++i]; break;
                        case "--nrmr-mode":
                            {
                                string v = args[++i].ToLowerInvariant();
                                if (v == "none") req.NrmrMode = 0; else if (v == "flat") req.NrmrMode = 1; else if (v == "fromalbedo") req.NrmrMode = 2;
                                else throw new Exception(Loc.T("Invalid value for --nrmr-mode: ", "Valor invalido para --nrmr-mode: ") + v);
                                break;
                            }
                        case "--nrmr-conv":
                            {
                                string v = args[++i].ToLowerInvariant();
                                if (v == "auto") req.NrmrConv = 0; else if (v == "dx") req.NrmrConv = 1; else if (v == "gl") req.NrmrConv = 2;
                                else throw new Exception(Loc.T("Invalid value for --nrmr-conv: ", "Valor invalido para --nrmr-conv: ") + v);
                                break;
                            }
                        case "--custom": customRaw.Add(args[++i]); break;
                        case "--preset-slot": presetSlotRaw.Add(args[++i]); break;
                        case "--stretch": req.AllowStretch = true; break;
                        case "--folder": req.KeepFolder = true; break;
                        case "--nozip": req.CreateZip = false; break;
                        case "--lang":
                            {
                                string lv = args[++i].ToLowerInvariant();
                                Loc.Language = lv == "es" ? "es" : "en";
                                break;
                            }
                        case "--extratex": req.ExtraTex = true; break;
                        case "--name": req.ModName = args[++i]; break;
                        case "--author": req.Author = args[++i]; break;
                        case "--version": req.Version = args[++i]; break;
                        case "--desc": req.Description = args[++i]; break;
                        case "--out": req.OutputDir = args[++i]; break;
                        case "--log": logPath = args[++i]; break;
                        default: throw new Exception(Loc.T("Unknown option: ", "Opcion desconocida: ") + a);
                    }
                }
                var lines = new List<string>();
                string error = null;
                PackResult res = null;
                try
                {
                    foreach (string raw in customRaw)
                    {
                        string[] parts = raw.Split('|');
                        if (parts.Length < 2) throw new Exception(Loc.T("--custom expects: \"orig.tex|image|kind|relative_path\" (kind and path optional)", "--custom espera: \"orig.tex|imagen|tipo|ruta_relativa\" (tipo y ruta opcionales)"));
                        string tex = parts[0]; string img = parts[1];
                        string kind = parts.Length > 2 ? parts[2] : "";
                        string rel = parts.Length > 3 ? parts[3] : null;
                        SlotDef d = CustomSlotStore.CreateOrUpdate(tex, string.IsNullOrEmpty(kind) ? "auto" : kind, rel, null);
                        if (!string.IsNullOrEmpty(img))
                        {
                            var cr = new CustomSlotRequest();
                            cr.Def = d; cr.ImagePath = img; cr.ConvMode = 0;
                            req.CustomSlots.Add(cr);
                        }
                    }
                    if (presetSlotRaw.Count > 0)
                    {
                        List<PresetDef> allPresets = PresetStore.LoadAll();
                        foreach (string raw in presetSlotRaw)
                        {
                            string[] parts = raw.Split('|');
                            if (parts.Length < 3) throw new Exception(Loc.T("--preset-slot expects: \"presetId|slotKey|image|dx|gl|auto\"", "--preset-slot espera: \"presetId|slotKey|imagen|dx|gl|auto\""));
                            PresetDef pf = null;
                            foreach (PresetDef p in allPresets) if (string.Equals(p.Id, parts[0], StringComparison.OrdinalIgnoreCase)) { pf = p; break; }
                            if (pf == null) throw new Exception(Loc.T("Preset not found: ", "Preset no encontrado: ") + parts[0]);
                            SlotDef sd = null;
                            foreach (SlotDef d in pf.Slots) if (string.Equals(d.Key, parts[1], StringComparison.OrdinalIgnoreCase)) { sd = d; break; }
                            if (sd == null) throw new Exception(Loc.T("Slot not found in preset ", "Ranura no encontrada en el preset ") + parts[0] + ": " + parts[1]);
                            var cr = new CustomSlotRequest();
                            cr.Def = sd; cr.ImagePath = parts[2];
                            cr.ConvMode = 0;
                            if (parts.Length > 3)
                            {
                                string cv = parts[3].ToLowerInvariant();
                                if (cv == "dx") cr.ConvMode = 1; else if (cv == "gl") cr.ConvMode = 2;
                            }
                            req.CustomSlots.Add(cr);
                        }
                    }
                    res = Packer.Run(req, delegate(string s) { lines.Add(s); });
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    lines.Add("ERROR: " + ex.Message);
                }
                lines.Add(error == null ? "RESULT=OK" : "RESULT=ERROR");
                if (res != null)
                {
                    if (!string.IsNullOrEmpty(res.ModDir)) lines.Add("MODDIR=" + res.ModDir);
                    if (!string.IsNullOrEmpty(res.ZipPath)) lines.Add("ZIP=" + res.ZipPath);
                }
                if (string.IsNullOrEmpty(logPath)) logPath = Path.Combine(Path.GetTempPath(), "RE4R_SkinPacker_CLI.log");
                if (!string.IsNullOrEmpty(logPath))
                {
                    string ld = Path.GetDirectoryName(Path.GetFullPath(logPath));
                    if (!Directory.Exists(ld)) Directory.CreateDirectory(ld);
                    File.WriteAllLines(logPath, lines.ToArray(), new UTF8Encoding(false));
                }
                return error == null ? 0 : 1;
            }
            catch (Exception ex)
            {
                if (!string.IsNullOrEmpty(logPath))
                {
                    try
                    {
                        string ld = Path.GetDirectoryName(Path.GetFullPath(logPath));
                        if (!Directory.Exists(ld)) Directory.CreateDirectory(ld);
                        File.WriteAllText(logPath, "ERROR: " + ex.Message + "\r\nRESULT=ERROR\r\n", new UTF8Encoding(false));
                    }
                    catch { }
                }
                return 1;
            }
        }
    }
}
