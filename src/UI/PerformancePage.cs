using M612Tuner.Device;
using M612Tuner.Model;

namespace M612Tuner.UI;

internal sealed class PerformancePage : Page
{
    public override string Title => "Performance";
    public override string Glyph => "\uEC4A";

    private readonly NumericUpDown _debounce = Theme.Number(0, Limits.DebounceMax);
    private readonly ComboBox _rate = Theme.Combo(140);
    private readonly ComboBox _lod = Theme.Combo(140);
    private readonly ToggleSwitch _motionSync = Theme.Toggle("Motion sync");
    private readonly ToggleSwitch _angleSnap = Theme.Toggle("Angle snapping (straightens lines)");
    private readonly ToggleSwitch _ripple = Theme.Toggle("Ripple control (smooths jitter at high DPI)");
    private readonly ComboBox _power = Theme.Combo(220);
    private readonly ToggleSwitch _sleepEnable = Theme.Toggle("Use a custom sensor sleep time");
    private readonly ComboBox _sleepTime = Theme.Combo(100);

    private static readonly (byte Value, string Name)[] LodOptions = { (1, "Low (1)"), (2, "High (2)") };
    private static readonly (byte Value, string Name)[] PowerOptions = { (0, "Low power (LP)"), (1, "High performance (HP)") };

    public PerformancePage()
    {
        Grid.Section("Clicks");
        Grid.Field("Click debounce (ms)", _debounce,
            "Redragon's app: 0-20 and warns below 8. Lower = faster click registration; too low can cause accidental double clicks on worn switches.");

        Grid.Section("Report rate",
            "Over the USB cable this mouse always reports at 125 Hz: the firmware's USB descriptor fixes it and no setting changes it. The stored value may still matter for the 2.4 GHz receiver.");
        foreach (var r in Limits.ReportRates) _rate.Items.Add(r.Name);
        Grid.Field("Stored report rate", _rate);

        Grid.Section("Hidden sensor options",
            "Redragon's app hides these for this mouse's PMW3104 sensor, so the firmware may ignore them. " +
            "Only the values Redragon's own app uses are offered, so nothing unknown gets stored.");
        foreach (var o in LodOptions) _lod.Items.Add(o.Name);
        foreach (var o in PowerOptions) _power.Items.Add(o.Name);
        foreach (var o in Limits.SleepTimes) _sleepTime.Items.Add(o.Name);
        Grid.Field("Lift-off distance", _lod);
        Grid.Field("", _motionSync);
        Grid.Field("", _angleSnap);
        Grid.Field("", _ripple);
        Grid.Field("Sensor power mode", _power);
        Grid.Field("", _sleepEnable);
        Grid.Field("Sensor sleep time", _sleepTime, "Units as Redragon's app uses them.");

        _debounce.ValueChanged += (_, _) => { if (!Loading) { Img.SetPair(FlashLayout.Debounce, (byte)_debounce.Value); Edited(); } };
        _rate.SelectedIndexChanged += (_, _) => PickPair(_rate, FlashLayout.ReportRate, Limits.ReportRates);
        _lod.SelectedIndexChanged += (_, _) => PickPair(_lod, FlashLayout.SilenceHeight, LodOptions);
        _power.SelectedIndexChanged += (_, _) => PickPair(_power, FlashLayout.PowerSaving, PowerOptions);
        _sleepTime.SelectedIndexChanged += (_, _) => PickPair(_sleepTime, FlashLayout.SensorSleepTime, Limits.SleepTimes);
        Toggle(_motionSync, FlashLayout.MotionSync);
        Toggle(_angleSnap, FlashLayout.LinearCorrection);
        Toggle(_ripple, FlashLayout.Ripple);
        Toggle(_sleepEnable, FlashLayout.SensorSleepEnable);
    }

    private void PickPair(ComboBox combo, int address, IReadOnlyList<(byte Value, string Name)> options)
    {
        if (Loading || combo.SelectedIndex < 0) return;
        Img.SetPair(address, options[combo.SelectedIndex].Value);
        Edited();
    }

    private void Toggle(CheckBox box, int address) =>
        box.CheckedChanged += (_, _) => { if (!Loading) { Img.SetPair(address, box.Checked ? (byte)1 : (byte)0); Edited(); } };

    protected override void LoadValues()
    {
        SetNumber(_debounce, Img.GetPair(FlashLayout.Debounce, 8));
        SelectValue(_rate, Img.GetPair(FlashLayout.ReportRate, 1), Limits.ReportRates);
        SelectValue(_lod, Img.GetPair(FlashLayout.SilenceHeight, 0), LodOptions);
        SelectValue(_power, Img.GetPair(FlashLayout.PowerSaving, 0), PowerOptions);
        SelectValue(_sleepTime, Img.GetPair(FlashLayout.SensorSleepTime, 6), Limits.SleepTimes);
        _motionSync.Checked = Img.GetPair(FlashLayout.MotionSync, 1) != 0;
        _angleSnap.Checked = Img.GetPair(FlashLayout.LinearCorrection, 0) != 0;
        _ripple.Checked = Img.GetPair(FlashLayout.Ripple, 0) != 0;
        _sleepEnable.Checked = Img.GetPair(FlashLayout.SensorSleepEnable, 0) != 0;
    }
}
