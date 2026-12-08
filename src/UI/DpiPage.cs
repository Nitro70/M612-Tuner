using M612Tuner.Device;
using M612Tuner.Model;

namespace M612Tuner.UI;

internal sealed class DpiPage : Page
{
    public override string Title => "DPI";
    public override string Glyph => "\uF272";

    private readonly NumericUpDown _count = Theme.Number(1, Limits.StageCountMax);
    private readonly ComboBox _active = Theme.Combo(120);
    private readonly NumericUpDown[] _x = new NumericUpDown[FlashLayout.StageMax];
    private readonly NumericUpDown[] _y = new NumericUpDown[FlashLayout.StageMax];
    private readonly CheckBox[] _link = new CheckBox[FlashLayout.StageMax];
    private readonly ColorSwatch[] _color = new ColorSwatch[FlashLayout.StageMax];
    private readonly Label[] _actual = new Label[FlashLayout.StageMax];
    private readonly Label[] _name = new Label[FlashLayout.StageMax];

    public DpiPage()
    {
        Grid.Section("DPI stages",
            "Up to 8 stages from 100 to 8000 DPI in the sensor's own steps, with separate X and Y. " +
            "Redragon's app allows 5 stages in 100/200 steps with X and Y equal. Above 4000 the mouse doubles the sensor's native 4000, as Redragon's app does.");
        Grid.Field("Number of stages", _count, "Redragon's app allows 1-5. The firmware has 8 slots.");
        Grid.Field("Active stage", _active, "The stage the mouse uses right now.");

        var table = new TableLayoutPanel { AutoSize = true, ColumnCount = 6, Margin = new Padding(0, 10, 0, 0) };
        string[] heads = { "", "X DPI", "Y DPI", "X = Y", "Colour", "Sensor gives" };
        foreach (var h in heads)
            table.Controls.Add(Theme.Label(h, Theme.Small, Theme.Muted));
        for (int i = 0; i < FlashLayout.StageMax; i++)
        {
            int stage = i;
            _name[i] = Theme.Label($"Stage {i + 1}");
            _x[i] = Theme.Number(100, 8000, 50);
            _y[i] = Theme.Number(100, 8000, 50);
            _link[i] = Theme.Check("");
            _color[i] = new ColorSwatch();
            _actual[i] = Theme.Label("", Theme.Small, Theme.Muted);
            _x[i].ValueChanged += (_, _) => { if (!Loading && _link[stage].Checked) _y[stage].Value = _x[stage].Value; StageEdited(stage); };
            _y[i].ValueChanged += (_, _) => StageEdited(stage);
            _x[i].Leave += (_, _) => Snap(stage);
            _y[i].Leave += (_, _) => Snap(stage);
            _link[i].CheckedChanged += (_, _) => { _y[stage].Enabled = !_link[stage].Checked; if (!Loading && _link[stage].Checked) _y[stage].Value = _x[stage].Value; };
            _color[i].ColorChanged += () =>
            {
                var c = _color[stage].Value;
                Img.SetQuad(FlashLayout.DpiColorAddress(stage), c.R, c.G, c.B);
                Edited();
            };
            table.Controls.AddRange(new Control[] { _name[i], _x[i], _y[i], _link[i], _color[i], _actual[i] });
        }
        Grid.Add(table, 3);

        _count.ValueChanged += (_, _) =>
        {
            if (Loading) return;
            int count = (int)_count.Value;
            Img.SetPair(FlashLayout.StageCount, (byte)count);
            int active = Img.GetPair(FlashLayout.CurrentStage, 0);
            if (active >= count)
                Img.SetPair(FlashLayout.CurrentStage, (byte)(count - 1));
            // A stage slot that was never valid gets a sensible value as soon as it comes into use.
            for (int i = 0; i < count; i++)
                if (!Img.QuadValid(FlashLayout.DpiAddress(i)))
                    Img.SetQuad(FlashLayout.DpiAddress(i), Sensor3104.DpiToCode(1600), Sensor3104.DpiToCode(1600), Sensor3104.ExNative);
            Bind(Img);
            Edited();
        };
        _active.SelectedIndexChanged += (_, _) =>
        {
            if (Loading || _active.SelectedIndex < 0) return;
            Img.SetPair(FlashLayout.CurrentStage, (byte)_active.SelectedIndex);
            Edited();
        };
    }

    private static (byte X, byte Y, byte Ex) Encode(int xDpi, int yDpi)
    {
        if (Math.Max(xDpi, yDpi) > 4000)
            return (Sensor3104.DpiToCode(xDpi / 2), Sensor3104.DpiToCode(yDpi / 2), Sensor3104.ExDouble);
        return (Sensor3104.DpiToCode(xDpi), Sensor3104.DpiToCode(yDpi), Sensor3104.ExNative);
    }

    private void StageEdited(int stage)
    {
        if (Loading) return;
        var (x, y, ex) = Encode((int)_x[stage].Value, (int)_y[stage].Value);
        Img.SetQuad(FlashLayout.DpiAddress(stage), x, y, ex);
        ShowActual(stage);
        Edited();
    }

    private void Snap(int stage)
    {
        // Reading Value first commits any text typed into the box through the normal handler.
        _ = _x[stage].Value;
        _ = _y[stage].Value;
        var (x, y, ex) = Img.GetQuad(FlashLayout.DpiAddress(stage));
        int m = Sensor3104.Multiplier(ex);
        Loading = true;
        try
        {
            SetNumber(_x[stage], Sensor3104.CodeToDpi(x) * m);
            SetNumber(_y[stage], Sensor3104.CodeToDpi(y) * m);
        }
        finally { Loading = false; }
    }

    private void ShowActual(int stage)
    {
        var (x, y, ex) = Img.GetQuad(FlashLayout.DpiAddress(stage));
        int m = Sensor3104.Multiplier(ex);
        _actual[stage].Text = $"{Sensor3104.CodeToDpi(x) * m} x {Sensor3104.CodeToDpi(y) * m}" + (m > 1 ? "  (doubled)" : "");
    }

    protected override void LoadValues()
    {
        int count = Math.Clamp((int)Img.GetPair(FlashLayout.StageCount, 6), 1, FlashLayout.StageMax);
        SetNumber(_count, count);
        _active.Items.Clear();
        for (int i = 0; i < count; i++) _active.Items.Add($"Stage {i + 1}");
        _active.SelectedIndex = Math.Clamp((int)Img.GetPair(FlashLayout.CurrentStage, 2), 0, count - 1);
        for (int i = 0; i < FlashLayout.StageMax; i++)
        {
            var (x, y, ex) = Img.GetQuad(FlashLayout.DpiAddress(i));
            x = Math.Clamp(x, Sensor3104.MinCode, Sensor3104.MaxCode);
            y = Math.Clamp(y, Sensor3104.MinCode, Sensor3104.MaxCode);
            int m = Sensor3104.Multiplier(ex == Sensor3104.ExDouble ? ex : (byte)0);
            SetNumber(_x[i], Sensor3104.CodeToDpi(x) * m);
            SetNumber(_y[i], Sensor3104.CodeToDpi(y) * m);
            _link[i].Checked = x == y;
            _y[i].Enabled = x != y;
            var (r, g, b) = Img.GetQuad(FlashLayout.DpiColorAddress(i));
            _color[i].Value = Color.FromArgb(r, g, b);
            bool used = i < count;
            foreach (Control c in new Control[] { _name[i], _x[i], _y[i], _link[i], _color[i], _actual[i] })
                c.Enabled = used || c == _name[i];
            _y[i].Enabled = used && !_link[i].Checked;
            _name[i].ForeColor = used ? Theme.Text : Theme.Muted;
            ShowActual(i);
        }
    }
}
