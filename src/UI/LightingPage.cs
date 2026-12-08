using M612Tuner.Device;
using M612Tuner.Model;

namespace M612Tuner.UI;

internal sealed class LightingPage : Page
{
    public override string Title => "Lighting";
    public override string Glyph => "\uE706";

    private readonly ComboBox _barMode = Theme.Combo();
    private readonly ColorSwatch _barColor = new();
    private readonly FlatSlider _barSpeed = Theme.Slider(0, Limits.LedBarLevelMax);
    private readonly FlatSlider _barBright = Theme.Slider(0, Limits.LedBarLevelMax);
    private readonly Label _barSpeedValue = Theme.Label("");
    private readonly Label _barBrightValue = Theme.Label("");
    private readonly ToggleSwitch _moveOff = Theme.Toggle("Turn the lights off while the mouse moves");
    private readonly NumericUpDown _offTimer = Theme.Number(10, Limits.LedOffTimeMax * 10, 10);

    private readonly ToggleSwitch _dpiOn = Theme.Toggle("DPI light on");
    private readonly ComboBox _dpiMode = Theme.Combo(180);
    private readonly FlatSlider _dpiBright = Theme.Slider(1, 255);
    private readonly Label _dpiBrightValue = Theme.Label("");
    private readonly NumericUpDown _dpiSpeed = Theme.Number(1, Limits.DpiLedSpeedMax);

    public LightingPage()
    {
        Grid.Section("Light bar", "The RGB strip along the sides of the mouse.");
        foreach (var m in Limits.LedBarModes) _barMode.Items.Add(m.Name);
        Grid.Field("Effect", _barMode);
        Grid.Field("Colour", _barColor, "Any colour. Used by the effects that take one.");
        Grid.Field("Speed", Theme.Row(_barSpeed, _barSpeedValue), "0-9, same as Redragon's app.");
        Grid.Field("Brightness", Theme.Row(_barBright, _barBrightValue), "0-9, same as Redragon's app.");
        Grid.Field("", _moveOff);
        Grid.Field("Lights off after (s)", _offTimer,
            "Idle time before every light turns off, in 10 s steps up to 2550 s. Redragon's app only offers 11 fixed choices.");

        Grid.Section("DPI indicator light", "The small light that shows the current DPI stage in that stage's colour.");
        foreach (var m in Limits.DpiLedModes) _dpiMode.Items.Add(m.Name);
        Grid.Field("", _dpiOn);
        Grid.Field("Effect", _dpiMode);
        Grid.Field("Brightness", Theme.Row(_dpiBright, _dpiBrightValue), "Full 1-255 range. Redragon's app has 10 steps.");
        Grid.Field("Flicker speed", _dpiSpeed, "Redragon's app: 1-5.");

        _barMode.SelectedIndexChanged += (_, _) => BarEdited();
        _barColor.ColorChanged += BarEdited;
        _barSpeed.ValueChanged += (_, _) => { _barSpeedValue.Text = _barSpeed.Value.ToString(); BarEdited(); };
        _barBright.ValueChanged += (_, _) => { _barBrightValue.Text = _barBright.Value.ToString(); BarEdited(); };
        _moveOff.CheckedChanged += (_, _) => { if (!Loading) { Img.SetPair(FlashLayout.MoveOffLed, (byte)(_moveOff.Checked ? 1 : 0)); Edited(); } };
        _offTimer.ValueChanged += (_, _) => { if (!Loading) { Img.SetPair(FlashLayout.LedOffTime, (byte)Math.Clamp((int)_offTimer.Value / 10, 1, 255)); Edited(); } };

        _dpiOn.CheckedChanged += (_, _) => { if (!Loading) { Img.SetPair(FlashLayout.DpiLedEnable, (byte)(_dpiOn.Checked ? 1 : 0)); Edited(); } };
        _dpiMode.SelectedIndexChanged += (_, _) => { if (!Loading && _dpiMode.SelectedIndex >= 0) { Img.SetPair(FlashLayout.DpiLedMode, Limits.DpiLedModes[_dpiMode.SelectedIndex].Value); Edited(); } };
        _dpiBright.ValueChanged += (_, _) => { _dpiBrightValue.Text = _dpiBright.Value.ToString(); if (!Loading) { Img.SetPair(FlashLayout.DpiLedBrightness, (byte)_dpiBright.Value); Edited(); } };
        _dpiSpeed.ValueChanged += (_, _) => { if (!Loading) { Img.SetPair(FlashLayout.DpiLedSpeed, (byte)_dpiSpeed.Value); Edited(); } };
    }

    private void BarEdited()
    {
        if (Loading) return;
        var c = _barColor.Value;
        // An effect not on the list (set by another program) is kept as it is, never replaced by a guess.
        byte mode = _barMode.SelectedIndex >= 0 ? Limits.LedBarModes[_barMode.SelectedIndex].Value
            : Img.LedBarValid ? Img.Data[FlashLayout.LedBar] : (byte)1;
        Img.SetLedBar(mode, c.R, c.G, c.B, (byte)_barSpeed.Value, (byte)_barBright.Value);
        Img.SetPair(FlashLayout.LedBarEnable, (byte)(mode == 0 ? 0 : 1)); // same rule as Redragon's app
        Edited();
    }

    protected override void LoadValues()
    {
        var a = FlashLayout.LedBar;
        var d = Img.Data;
        bool valid = Img.LedBarValid;
        byte mode = valid ? d[a] : (byte)1;
        if (Img.GetPair(FlashLayout.LedBarEnable, 1) == 0) mode = 0;
        SelectValue(_barMode, mode, Limits.LedBarModes);
        _barColor.Value = valid ? Color.FromArgb(d[a + 1], d[a + 2], d[a + 3]) : Color.Red;
        _barSpeed.Value = Math.Clamp(valid ? d[a + 4] : 8, 0, Limits.LedBarLevelMax);
        _barBright.Value = Math.Clamp(valid ? d[a + 5] : 9, 0, Limits.LedBarLevelMax);
        _barSpeedValue.Text = _barSpeed.Value.ToString();
        _barBrightValue.Text = _barBright.Value.ToString();
        _moveOff.Checked = Img.GetPair(FlashLayout.MoveOffLed, 0) != 0;
        SetNumber(_offTimer, Img.GetPair(FlashLayout.LedOffTime, 6) * 10);

        _dpiOn.Checked = Img.GetPair(FlashLayout.DpiLedEnable, 1) != 0;
        SelectValue(_dpiMode, Img.GetPair(FlashLayout.DpiLedMode, 2), Limits.DpiLedModes);
        _dpiBright.Value = Math.Clamp((int)Img.GetPair(FlashLayout.DpiLedBrightness, 0x80), 1, 255);
        _dpiBrightValue.Text = _dpiBright.Value.ToString();
        SetNumber(_dpiSpeed, Img.GetPair(FlashLayout.DpiLedSpeed, 3));
    }
}
