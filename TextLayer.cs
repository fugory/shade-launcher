using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Collections.Generic;
using System.Windows.Forms;

sealed partial class Editor
{
    sealed class Note
    {
        public Rectangle Box;
        public string Text;
        public Color Ink;
        public float Size;
        public int Weight;
        public Note Clone()
        {
            return (Note)MemberwiseClone();
        }
        public bool Same(Note other)
        {
            return Box == other.Box && Text == other.Text && Ink == other.Ink && Size == other.Size;
        }
    }
    List<Note> notes = new List<Note>();
    readonly List<List<Note>> priorNotes = new List<List<Note>>();
    readonly TextBox input = new TextBox { Multiline = true,       BorderStyle = BorderStyle.None,
                                           AcceptsReturn = true,   WordWrap = true,
                                           Visible = false,        MaxLength = 4000,
                                           ShortcutsEnabled = true };
    Note draft;
    int editing = -1, grip = -1;
    Point grab;
    Rectangle beforeDrag;
    Font editFont;
    bool typing, commitOnly;
    float TextSize()
    {
        return Math.Max(6, (float)(new[] { 16, 22, 32 }[shades.weight] / zoom));
    }
    void InitText()
    {
        sheet.Controls.Add(input);
        input.TextChanged += (s, e) =>
        {
            if (draft != null && typing)
            {
                draft.Text = input.Text;
                FitText();
            }
        };
        input.MouseDown += (s, e) => shades.Hide();
    }
    Rectangle FitBox(int x, int y, int width, int height)
    {
        int w = Math.Min(pic.Width, Math.Max((int)Math.Ceiling(30 / zoom), width));
        int h = Math.Min(pic.Height, Math.Max((int)Math.Ceiling(28 / zoom), height));
        return new Rectangle(Math.Max(0, Math.Min(pic.Width - w, x)),
                             Math.Max(0, Math.Min(pic.Height - h, y)), w, h);
    }
    Rectangle Selection()
    {
        return Rectangle.FromLTRB(Math.Min(start.X, last.X), Math.Min(start.Y, last.Y),
                                  Math.Max(start.X, last.X) + 1, Math.Max(start.Y, last.Y) + 1);
    }
    void OpenText(Rectangle r, int index)
    {
        editing = index;
        draft = index >= 0
                    ? notes[index].Clone()
                    : new Note { Box = r, Ink = ink, Text = "", Size = TextSize(), Weight = shades.weight };
        ink = draft.Ink;
        shades.weight = draft.Weight;
        input.Text = draft.Text;
        typing = true;
        StyleText();
        input.Visible = true;
        input.Focus();
        if (index >= 0)
            input.SelectAll();
        else
            input.Select(0, 0);
        Title();
    }
    void StyleText()
    {
        if (draft == null)
            return;
        var old = editFont;
        editFont = new Font("Microsoft YaHei UI", Math.Max(5, (float)(draft.Size * zoom)), FontStyle.Regular,
                            GraphicsUnit.Pixel);
        input.Font = editFont;
        if (old != null)
            old.Dispose();
        input.ForeColor = draft.Ink;
        var area = draft.Box;
        var under = pic.GetPixel(area.Left + area.Width / 2, area.Top + area.Height / 2);
        bool light = draft.Ink.GetBrightness() < .25 ||
                     (under.GetBrightness() > .7 && draft.Ink.GetBrightness() < .70);
        input.BackColor = light ? Color.FromArgb(242, 244, 247) : Color.FromArgb(31, 33, 39);
        FitText();
    }
    void FitText()
    {
        var r = draft.Box;
        int needed = input.GetPreferredSize(new Size(Math.Max(1, (int)(r.Width * zoom)), 0)).Height;
        int lines = Math.Max(1, input.GetLineFromCharIndex(input.TextLength) + 1);
        int height = (int)Math.Ceiling(Math.Max(needed, lines * editFont.Height + 4) / zoom);
        if (height > r.Height)
            draft.Box = FitBox(r.X, r.Y, r.Width, height);
        PositionInput();
    }
    Rectangle ScreenBox(Rectangle r)
    {
        return new Rectangle((int)Math.Round(r.X * zoom), (int)Math.Round(r.Y * zoom),
                             Math.Max(1, (int)Math.Round(r.Width * zoom)),
                             Math.Max(1, (int)Math.Round(r.Height * zoom)));
    }
    void PositionInput()
    {
        if (draft == null)
            return;
        input.Bounds = ScreenBox(draft.Box);
        sheet.Invalidate();
    }
    void FinishText(bool commit)
    {
        if (draft == null)
            return;
        var n = draft;
        draft = null;
        typing = false;
        input.Visible = false;
        grip = -1;
        bool changed = false;
        if (commit)
        {
            if (string.IsNullOrWhiteSpace(n.Text))
            {
                if (editing >= 0)
                {
                    Remember();
                    changed = true;
                    notes.RemoveAt(editing);
                }
            }
            else if (editing < 0 || !n.Same(notes[editing]))
            {
                Remember();
                changed = true;
                if (editing < 0)
                    notes.Add(n);
                else
                    notes[editing] = n;
            }
        }
        editing = -1;
        if (changed)
            AutoCopy();
        if (!commit)
            SelectMode("");
        else
            CompleteMark();
        sheet.Invalidate();
        sheet.Focus();
    }
    bool TextKey(KeyEventArgs e)
    {
        if (draft == null)
            return false;
        if (e.KeyCode == Keys.Escape)
            FinishText(false);
        else if (e.KeyCode == Keys.Enter && e.Control)
            FinishText(true);
        else if (e.Control && e.KeyCode == Keys.C && input.SelectionLength == 0)
        {
            FinishText(true);
            Copy();
        }
        else if (e.Control && e.KeyCode == Keys.S)
        {
            FinishText(true);
            Save();
        }
        else
            return true;
        e.SuppressKeyPress = true;
        return true;
    }
    static Point[] Corners(Rectangle b)
    {
        return new[] { new Point(b.Left, b.Top), new Point(b.Right, b.Top), new Point(b.Left, b.Bottom),
                       new Point(b.Right, b.Bottom) };
    }
    int GripAt(Point p)
    {
        if (draft == null)
            return -1;
        var outline = Rectangle.Inflate(input.Bounds, 5, 5);
        var corners = Corners(outline);
        for (int i = 0; i < 4; i++)
            if (Math.Abs(corners[i].X - p.X) <= 7 && Math.Abs(corners[i].Y - p.Y) <= 7)
                return i;
        return Rectangle.Inflate(outline, 5, 5).Contains(p) ? 4 : -1;
    }
    void TextDown(MouseEventArgs e)
    {
        grip = GripAt(e.Location);
        if (grip >= 0)
        {
            grab = start;
            beforeDrag = draft.Box;
            sheet.Capture = true;
            return;
        }
        commitOnly = draft != null && !continuous;
        FinishText(true);
        for (int i = notes.Count - 1; i >= 0; i--)
            if (notes[i].Box.Contains(start))
            {
                OpenText(notes[i].Box, i);
                return;
            }
        drawing = true;
        sheet.Capture = true;
    }
    void TextMove(MouseEventArgs e)
    {
        if (grip < 0)
        {
            int h = GripAt(e.Location);
            sheet.Cursor = h < 0              ? Cursors.IBeam
                           : h == 4           ? Cursors.SizeAll
                           : h == 0 || h == 3 ? Cursors.SizeNWSE
                                              : Cursors.SizeNESW;
            return;
        }
        var p = Pixel(e.Location);
        int dx = p.X - grab.X, dy = p.Y - grab.Y;
        var r = beforeDrag;
        if (grip == 4)
            r.Offset(dx, dy);
        else
        {
            int l = r.Left, t = r.Top, w = r.Right, b = r.Bottom;
            int minW = (int)Math.Ceiling(30 / zoom), minH = (int)Math.Ceiling(28 / zoom);
            if ((grip & 1) == 0)
                l = Math.Min(w - minW, l + dx);
            else
                w = Math.Max(l + minW, w + dx);
            if (grip < 2)
                t = Math.Min(b - minH, t + dy);
            else
                b = Math.Max(t + minH, b + dy);
            r = Rectangle.FromLTRB(l, t, w, b);
        }
        draft.Box = FitBox(r.X, r.Y, r.Width, r.Height);
        PositionInput();
    }
    void TextUp()
    {
        if (grip >= 0)
        {
            grip = -1;
            sheet.Capture = false;
            FitText();
            input.Focus();
            return;
        }
        var r = Selection();
        if (r.Width * zoom < 7 && r.Height * zoom < 7)
        {
            if (commitOnly)
            {
                sheet.Invalidate();
                return;
            }
            r.Width = Math.Min((int)(200 / zoom), Math.Max((int)(60 / zoom), pic.Width - start.X));
            r.Height = (int)(34 / zoom);
        }
        OpenText(FitBox(r.X, r.Y, r.Width, r.Height), -1);
    }
    void Outline(Graphics g)
    {
        if (draft == null && (!drawing || mode != "文字" || exporting))
            return;
        Rectangle r = Rectangle.Inflate(draft != null ? input.Bounds : ScreenBox(Selection()), 5, 5);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var shade = new Pen(Color.FromArgb(82, 16, 31, 45), 2)) using (
            var edge = new Pen(Color.FromArgb(238, 120, 195, 255), 1.4f))
        {
            edge.DashStyle = DashStyle.Dash;
            g.DrawRectangle(shade, r);
            g.DrawRectangle(edge, r);
            foreach (var p in Corners(r))
            {
                g.FillEllipse(Brushes.White, p.X - 4, p.Y - 4, 8, 8);
                g.DrawEllipse(Pens.SteelBlue, p.X - 4, p.Y - 4, 8, 8);
            }
        }
    }
    static void DrawNote(Graphics g, Note n)
    {
        using (var font = new Font("Microsoft YaHei UI", n.Size, GraphicsUnit.Pixel)) using (
            var brush = new SolidBrush(n.Ink)) using (var format =
                                                          new StringFormat(StringFormat.GenericTypographic))
        {
            format.Trimming = StringTrimming.None;
            format.FormatFlags = StringFormatFlags.MeasureTrailingSpaces;
            g.DrawString(n.Text, font, brush, n.Box, format);
        }
    }
    void DrawNotes(Graphics g)
    {
        for (int i = 0; i < notes.Count; i++)
            if (i != editing)
                DrawNote(g, notes[i]);
    }
    Bitmap Composite()
    {
        var result = (Bitmap)pic.Clone();
        using (var g = Graphics.FromImage(result)) DrawNotes(g);
        return result;
    }
    void PrepareMask()
    {
        var r = Selection();
        using (var g = Graphics.FromImage(pic))
        {
            foreach (var n in notes)
                if (n.Box.IntersectsWith(r))
                    DrawNote(g, n);
        }
        notes.RemoveAll(n => n.Box.IntersectsWith(r));
    }
}
