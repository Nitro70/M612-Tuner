using System.Text;
using M612Tuner.Device;

namespace M612Tuner.Model;

/// <summary>Plain-text summary of a settings image (for --dump, the log and the Info page).</summary>
internal static class Describe
{
    public static string ButtonFunction(FlashImage img, int slot)
    {
        int a = FlashLayout.KeyAddress(slot);
        if (!img.QuadValid(a))
            return "(empty: firmware default)";
        var (type, p1, p2) = img.GetQuad(a);
        return type switch
        {
            ButtonTypes.Disabled => "Disabled",
            ButtonTypes.MouseClick => KeyCatalog.MouseButtonsName(p1),
            ButtonTypes.Dpi => p1 switch { 1 => "DPI cycle", 2 => "DPI up", 3 => "DPI down", _ => $"DPI ({p1})" },
            ButtonTypes.HScroll => p1 == 1 ? "Scroll left" : p1 == 2 ? "Scroll right" : $"Horizontal scroll ({p1})",
            ButtonTypes.VScroll => p1 == 1 ? "Scroll up" : p1 == 2 ? "Scroll down" : $"Vertical scroll ({p1})",
            ButtonTypes.RapidFire => $"Rapid fire every {p1} ms, " + (p2 == 0 ? "while held" : $"{p2} shots per press"),
            ButtonTypes.Shortcut => "Key combo: " + Combo(img.GetShortcut(slot)),
            ButtonTypes.Macro => $"Macro \"{img.GetMacroName(p1 < 16 ? p1 : slot)}\" ({RepeatName(p2)})",
            ButtonTypes.ReportRateSwitch => "Report-rate switch",
            ButtonTypes.DpiLock => $"DPI lock at {Sensor3104.CodeToDpi(p1)} while held",
            _ => $"Type {type} ({p1}, {p2})",
        };
    }

    /// <summary>"Left Ctrl + Left Shift + M" for a plain press-then-release combo; every step otherwise.</summary>
    public static string Combo(IReadOnlyList<MacroEvent> events)
    {
        if (events.Count == 0) return "(empty)";
        var downs = events.Where(e => e.State == KeyState.Down).ToList();
        bool plain = downs.Count * 2 == events.Count && events.Take(downs.Count).All(e => e.State == KeyState.Down)
                     && events.All(e => e.Kind is EventKind.Modifier or EventKind.Key or EventKind.Media);
        if (!plain) return string.Join(", ", events.Select(e => e.Describe()));
        return string.Join(" + ", downs.Select(e => e.Kind switch
        {
            EventKind.Modifier => KeyCatalog.ModifierName((byte)e.Code).Replace("+", " + "),
            EventKind.Key => KeyCatalog.KeyName((byte)e.Code),
            _ => KeyCatalog.MediaName(e.Code),
        }));
    }

    public static string RepeatName(byte p2) => p2 switch
    {
        ButtonTypes.RepeatUntilPressedAgain => "repeat until pressed again",
        ButtonTypes.RepeatWhileHeld => "repeat while held",
        ButtonTypes.RepeatUntilAnyKey => "repeat until any key",
        0 => "once",
        1 => "once",
        _ => $"{p2} times",
    };

    public static string Summary(FlashImage img)
    {
        var sb = new StringBuilder();
        byte rate = img.GetPair(FlashLayout.ReportRate, 1);
        sb.AppendLine($"Report rate setting: {Limits.ReportRates.FirstOrDefault(r => r.Value == rate).Name ?? $"0x{rate:X2}"} (USB cable is fixed at 125 Hz by firmware)");
        int count = img.GetPair(FlashLayout.StageCount, 6);
        int current = img.GetPair(FlashLayout.CurrentStage, 2);
        sb.AppendLine($"DPI stages: {count}, active stage {current + 1}");
        for (int i = 0; i < FlashLayout.StageMax; i++)
        {
            var (x, y, ex) = img.GetQuad(FlashLayout.DpiAddress(i));
            var (r, g, b) = img.GetQuad(FlashLayout.DpiColorAddress(i));
            string valid = img.QuadValid(FlashLayout.DpiAddress(i)) ? "" : " (invalid, firmware default)";
            sb.AppendLine($"  {(i < count ? " " : "-")}stage {i + 1}: X {Sensor3104.Describe(x, ex)} / Y {Sensor3104.Describe(y, ex)} DPI (codes {x}/{y}, ex 0x{ex:X2}), colour #{r:X2}{g:X2}{b:X2}{valid}");
        }
        sb.AppendLine($"Click debounce: {img.GetPair(FlashLayout.Debounce, 8)} ms");
        sb.AppendLine($"Lights-off timer: {img.GetPair(FlashLayout.LedOffTime, 6) * 10} s, off while moving: {OnOff(img.GetPair(FlashLayout.MoveOffLed, 0))}");
        var lb = FlashLayout.LedBar;
        byte mode = img.Data[lb];
        sb.AppendLine($"Light bar: {(img.LedBarValid ? (Limits.LedBarModes.FirstOrDefault(m => m.Value == mode).Name ?? $"mode {mode}") : "default")}, colour #{img.Data[lb + 1]:X2}{img.Data[lb + 2]:X2}{img.Data[lb + 3]:X2}, speed {img.Data[lb + 4]}, brightness {img.Data[lb + 5]}, on: {OnOff(img.GetPair(FlashLayout.LedBarEnable, 1))}");
        sb.AppendLine($"DPI light: mode {img.GetPair(FlashLayout.DpiLedMode, 2)}, brightness {img.GetPair(FlashLayout.DpiLedBrightness, 0x80)}, speed {img.GetPair(FlashLayout.DpiLedSpeed, 3)}, on: {OnOff(img.GetPair(FlashLayout.DpiLedEnable, 1))}");
        sb.AppendLine($"Sensor extras: lift-off {img.GetPair(FlashLayout.SilenceHeight, 0)}, motion sync {OnOff(img.GetPair(FlashLayout.MotionSync, 1))}, angle snapping {OnOff(img.GetPair(FlashLayout.LinearCorrection, 0))}, ripple {OnOff(img.GetPair(FlashLayout.Ripple, 0))}, custom sleep {OnOff(img.GetPair(FlashLayout.SensorSleepEnable, 0))} ({img.GetPair(FlashLayout.SensorSleepTime, 6)}), power mode {img.GetPair(FlashLayout.PowerSaving, 0)}");
        sb.AppendLine("Buttons:");
        foreach (var (slot, name) in PhysicalButtons.All)
            sb.AppendLine($"  {name}: {ButtonFunction(img, slot)}");
        for (int s = 0; s < FlashLayout.KeySlots; s++)
        {
            if (PhysicalButtons.All.Any(b => b.Slot == s)) continue;
            var (t, _, _) = img.GetQuad(FlashLayout.KeyAddress(s));
            if (img.QuadValid(FlashLayout.KeyAddress(s)) && t != 0)
                sb.AppendLine($"  (slot {s}, no physical button): {ButtonFunction(img, s)}");
        }
        for (int m = 0; m < FlashLayout.MacroSlots; m++)
            if (img.MacroEventCount(m) > 0)
                sb.AppendLine($"Macro slot {m}: \"{img.GetMacroName(m)}\", {img.MacroEventCount(m)} events");
        return sb.ToString();
    }

    private static string OnOff(byte v) => v != 0 ? "on" : "off";
}
