using M612Tuner.Device;

namespace M612Tuner.Model;

/// <summary>Example settings for demo mode and the README screenshots (close to the factory defaults, nothing personal).</summary>
internal static class DemoSettings
{
    public static FlashImage Image()
    {
        var img = new FlashImage();
        img.SetPair(FlashLayout.ReportRate, 8);
        img.SetPair(FlashLayout.StageCount, 5);
        img.SetPair(FlashLayout.CurrentStage, 1);
        img.SetPair(FlashLayout.XSpindown, 0);
        img.SetPair(FlashLayout.YSpindown, 0);
        img.SetPair(FlashLayout.SilenceHeight, 1);
        int[] dpi = { 800, 1600, 2400, 3200, 6400, 8000, 8000, 8000 };
        (byte, byte, byte)[] colors =
        {
            (255, 0, 0), (0, 0, 255), (0, 255, 0), (0, 255, 255), (255, 0, 255), (255, 255, 0), (255, 85, 125), (0, 255, 255),
        };
        for (int i = 0; i < FlashLayout.StageMax; i++)
        {
            int d = dpi[i];
            if (d > 4000)
                img.SetQuad(FlashLayout.DpiAddress(i), Sensor3104.DpiToCode(d / 2), Sensor3104.DpiToCode(d / 2), Sensor3104.ExDouble);
            else
                img.SetQuad(FlashLayout.DpiAddress(i), Sensor3104.DpiToCode(d), Sensor3104.DpiToCode(d), Sensor3104.ExNative);
            var (r, g, b) = colors[i];
            img.SetQuad(FlashLayout.DpiColorAddress(i), r, g, b);
        }
        img.SetPair(FlashLayout.DpiLedMode, 2);
        img.SetPair(FlashLayout.DpiLedBrightness, 0x80);
        img.SetPair(FlashLayout.DpiLedSpeed, 3);
        img.SetPair(FlashLayout.DpiLedEnable, 1);
        for (int i = 0; i < FlashLayout.KeySlots; i++)
            img.SetQuad(FlashLayout.KeyAddress(i), ButtonTypes.Disabled, 0, 0);
        img.SetQuad(FlashLayout.KeyAddress(0), ButtonTypes.MouseClick, 0x01, 0);
        img.SetQuad(FlashLayout.KeyAddress(1), ButtonTypes.MouseClick, 0x02, 0);
        img.SetQuad(FlashLayout.KeyAddress(2), ButtonTypes.MouseClick, 0x04, 0);
        img.SetQuad(FlashLayout.KeyAddress(3), ButtonTypes.MouseClick, 0x08, 0);
        img.SetQuad(FlashLayout.KeyAddress(4), ButtonTypes.MouseClick, 0x10, 0);
        img.SetQuad(FlashLayout.KeyAddress(5), ButtonTypes.RapidFire, 10, 3);
        img.SetQuad(FlashLayout.KeyAddress(8), ButtonTypes.Shortcut, 0, 0);
        img.SetQuad(FlashLayout.KeyAddress(10), ButtonTypes.Dpi, 2, 0);
        img.SetQuad(FlashLayout.KeyAddress(11), ButtonTypes.Dpi, 3, 0);
        img.SetLedBar(1, 255, 0, 0, 7, 9);
        img.SetPair(FlashLayout.LedBarEnable, 1);
        img.SetPair(FlashLayout.Debounce, 4);
        img.SetPair(FlashLayout.MotionSync, 1);
        img.SetPair(FlashLayout.LedOffTime, 6);
        img.SetPair(FlashLayout.LinearCorrection, 0);
        img.SetPair(FlashLayout.Ripple, 0);
        img.SetPair(FlashLayout.MoveOffLed, 0);
        img.SetPair(FlashLayout.SensorSleepEnable, 0);
        img.SetPair(FlashLayout.SensorSleepTime, 6);
        img.SetPair(FlashLayout.PowerSaving, 1);
        for (int i = 0; i < FlashLayout.KeySlots; i++)
            img.SetShortcut(i, Array.Empty<MacroEvent>());
        img.SetShortcut(8, new[]
        {
            // Left Ctrl + Left Shift + M
            new MacroEvent(KeyState.Down, EventKind.Modifier, 0x03, 0), new MacroEvent(KeyState.Down, EventKind.Key, 0x10, 0),
            new MacroEvent(KeyState.Up, EventKind.Key, 0x10, 0), new MacroEvent(KeyState.Up, EventKind.Modifier, 0x03, 0),
        });
        for (int i = 0; i < FlashLayout.MacroSlots; i++)
            img.SetMacro(i, "", Array.Empty<MacroEvent>());
        Array.Fill(img.Known, true);
        return img;
    }
}
