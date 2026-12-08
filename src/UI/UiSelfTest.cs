using System.Reflection;
using M612Tuner.Device;
using M612Tuner.Model;

namespace M612Tuner.UI;

/// <summary>
/// Drives the real page controls offline (no mouse, no window shown) and checks the exact bytes
/// each edit would write. Run with --ui-selftest.
/// </summary>
internal static class UiSelfTest
{
    private static T Field<T>(object owner, string name) =>
        (T)owner.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(owner)!;

    public static int Run(Action<string> say, FlashImage real)
    {
        int failures = 0;
        void Check(bool ok, string what)
        {
            say((ok ? "pass  " : "FAIL  ") + what);
            if (!ok) failures++;
        }
        string Hex(FlashImage img, int a, int n) => Protocol.Hex(img.Data.AsSpan(a, n));

        using var host = new Form { ShowInTaskbar = false, Opacity = 0 };

        // DPI page
        var img = real.Clone();
        var dpi = new DpiPage();
        host.Controls.Add(dpi);
        int changes = 0;
        dpi.Changed += () => changes++;
        dpi.Bind(img);
        Check(changes == 0 && Session.Diff(img, real).Count == 0, "binding the DPI page changes nothing");
        var x = Field<NumericUpDown[]>(dpi, "_x");
        var y = Field<NumericUpDown[]>(dpi, "_y");
        var link = Field<CheckBox[]>(dpi, "_link");
        x[1].Value = 1600;
        Check(Hex(img, FlashLayout.DpiAddress(1), 4) == "2a 2a 00 01", "stage 2 to 1600 DPI writes codes 42/42 (Y follows X)");
        x[1].Value = 6000;
        Check(Hex(img, FlashLayout.DpiAddress(1), 3) == "4f 4f 11", "stage 2 to 6000 DPI uses the doubled mode (3000 x 2)");
        link[2].Checked = false;
        x[2].Value = 1200; y[2].Value = 800;
        var (sx, sy, sex) = img.GetQuad(FlashLayout.DpiAddress(2));
        Check(sx == 31 && sy == 21 && sex == 0 && img.QuadValid(FlashLayout.DpiAddress(2)), "separate X 1200 / Y 800 on stage 3");
        var count = Field<NumericUpDown>(dpi, "_count");
        count.Value = 2;
        Check(img.GetPair(FlashLayout.StageCount, 0) == 2 && img.GetPair(FlashLayout.CurrentStage, 9) == 1, "shrinking to 2 stages moves the active stage to stage 2");
        count.Value = 8;
        Check(img.GetPair(FlashLayout.StageCount, 0) == 8 && Session.Validate(img).Count == 0, "8 stages validate");

        // Buttons page
        img = real.Clone();
        var buttons = new ButtonsPage();
        host.Controls.Add(buttons);
        buttons.Bind(img);
        Check(Session.Diff(img, real).Count == 0, "binding the Buttons page changes nothing");
        var function = Field<ComboBox>(buttons, "_function");
        int Index(byte type) => Array.FindIndex(ButtonTypes.Offered, o => o.Type == type);
        buttons.SelectSlotForPreview(11);
        function.SelectedIndex = Index(ButtonTypes.RapidFire);
        Field<NumericUpDown>(buttons, "_fireInterval").Value = 5;
        Field<NumericUpDown>(buttons, "_fireCount").Value = 3;
        Check(Hex(img, FlashLayout.KeyAddress(11), 4) == "04 05 03 49", "DPI - button: rapid fire 5 ms, 3 shots");
        buttons.SelectSlotForPreview(3);
        function.SelectedIndex = Index(ButtonTypes.Shortcut);
        Field<RadioButton>(buttons, "_comboKeys").Checked = true;
        var mods = Field<CheckBox[]>(buttons, "_modBits");
        mods[0].Checked = true; mods[1].Checked = true;
        Field<ComboBox>(buttons, "_key1").SelectedIndex = 3; // (none), A, B, C
        var sc = img.GetShortcut(3);
        Check(sc.Count == 4 && sc[0].Kind == EventKind.Modifier && sc[0].Code == 0x03 && sc[1].Code == 0x06 && sc[3].State == KeyState.Up,
            "back button: Ctrl+Shift+C as 4 events");
        Check(img.GetQuad(FlashLayout.KeyAddress(3)).Item1 == ButtonTypes.Shortcut, "back button type is key combo");
        buttons.SelectSlotForPreview(4);
        function.SelectedIndex = Index(ButtonTypes.MouseClick);
        var clicks = Field<CheckBox[]>(buttons, "_clickBits");
        clicks[1].Checked = true; // + Right
        Check(Hex(img, FlashLayout.KeyAddress(4), 3) == "01 12 00", "forward button: Right + Forward together");
        buttons.SelectSlotForPreview(0);
        function.SelectedIndex = Index(ButtonTypes.Disabled);
        Check(Session.Validate(img).Any(p => p.Contains("left-click")), "disabling the left button is caught before apply");
        function.SelectedIndex = Index(ButtonTypes.MouseClick);
        Check(Hex(img, FlashLayout.KeyAddress(0), 3) == "01 01 00", "left button back to left click");
        buttons.SelectSlotForPreview(2);
        function.SelectedIndex = Index(ButtonTypes.Macro);
        Check(Session.Validate(img).Any(p => p.Contains("macro is empty")), "an empty macro is caught before apply");
        img.SetMacro(2, "Hello", new[] { new MacroEvent(KeyState.Down, EventKind.Key, 0x0B, 20), new MacroEvent(KeyState.Up, EventKind.Key, 0x0B, 20) });
        Check(Session.Validate(img).Count == 0, "with a recorded macro it validates");
        buttons.SelectSlotForPreview(8);
        function.SelectedIndex = Index(ButtonTypes.DpiLock);
        Field<NumericUpDown>(buttons, "_lockDpi").Value = 2000;
        Check(Hex(img, FlashLayout.KeyAddress(8), 3) == "0a 34 00", "top button: DPI lock at 2000 (code 52)");
        var diff = Session.Diff(img, real);
        Check(diff.All(g => g.Address < 0x300 || g.Label.StartsWith("Macro")) && diff.Any(g => g.Label.StartsWith("Macro")) && diff[0].Label.StartsWith("Macro"),
            "the macro is written first, then key combos, then buttons");

        // Lighting page
        img = real.Clone();
        var light = new LightingPage();
        host.Controls.Add(light);
        light.Bind(img);
        Check(Session.Diff(img, real).Count == 0, "binding the Lighting page changes nothing");
        var mode = Field<ComboBox>(light, "_barMode");
        mode.SelectedIndex = Array.FindIndex(Limits.LedBarModes, m => m.Value == 0);
        Check(img.Data[FlashLayout.LedBar] == 0 && img.GetPair(FlashLayout.LedBarEnable, 1) == 0, "light bar off writes mode 0 and enable 0");
        mode.SelectedIndex = Array.FindIndex(Limits.LedBarModes, m => m.Value == 2);
        Check(img.Data[FlashLayout.LedBar] == 2 && img.GetPair(FlashLayout.LedBarEnable, 0) == 1 && img.LedBarValid, "single colour turns it back on with a valid checksum");
        Field<NumericUpDown>(light, "_offTimer").Value = 600;
        Check(img.GetPair(FlashLayout.LedOffTime, 0) == 60, "lights off after 600 s stores 60");
        Field<FlatSlider>(light, "_dpiBright").Value = 200;
        Check(img.GetPair(FlashLayout.DpiLedBrightness, 0) == 200, "DPI light brightness 200");

        // Performance page
        img = real.Clone();
        var perf = new PerformancePage();
        host.Controls.Add(perf);
        perf.Bind(img);
        Check(Session.Diff(img, real).Count == 0, "binding the Performance page changes nothing");
        Field<NumericUpDown>(perf, "_debounce").Value = 0;
        Check(Hex(img, FlashLayout.Debounce, 2) == "00 55", "debounce 0 ms");
        Field<CheckBox>(perf, "_angleSnap").Checked = true;
        Check(Hex(img, FlashLayout.LinearCorrection, 2) == "01 54", "angle snapping on");
        var all = Session.Diff(img, real);
        Check(all.Count == 2 && all.All(g => FlashLayout.IsWritable(g.Address, g.Bytes.Length)), "exactly the two edited groups are pending, both in writable zones");

        say(failures == 0 ? "ALL UI CHECKS PASSED" : $"{failures} UI CHECK(S) FAILED");
        return failures == 0 ? 0 : 1;
    }
}
