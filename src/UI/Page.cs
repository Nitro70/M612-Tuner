using M612Tuner.Model;

namespace M612Tuner.UI;

/// <summary>One page of settings: a scrolling stack of cards. Edits go straight into the session's working image.</summary>
internal abstract class Page : Panel
{
    protected bool Loading;
    protected FlashImage Img = new();
    protected readonly CardStack Grid = new();

    public event Action? Changed;

    public abstract string Title { get; }

    /// <summary>Icon for the side navigation (a Segoe Fluent Icons / MDL2 code point).</summary>
    public abstract string Glyph { get; }

    protected Page()
    {
        Dock = DockStyle.Fill;
        AutoScroll = true;
        BackColor = Theme.Back;
        Padding = new Padding(26, 22, 26, 22);
        Grid.Location = new Point(Padding.Left, Padding.Top);
        Controls.Add(Grid);
        Resize += (_, _) => Grid.FitWidth(ClientSize.Width - Padding.Horizontal);
    }

    public void Bind(FlashImage image)
    {
        Img = image;
        Loading = true;
        try { LoadValues(); }
        finally { Loading = false; }
    }

    protected abstract void LoadValues();

    protected void Edited()
    {
        if (!Loading)
            Changed?.Invoke();
    }

    protected static void SetNumber(NumericUpDown n, int value) =>
        n.Value = Math.Clamp(value, (int)n.Minimum, (int)n.Maximum);

    protected static void SelectValue(ComboBox combo, byte value, IReadOnlyList<(byte Value, string Name)> options)
    {
        for (int i = 0; i < options.Count; i++)
            if (options[i].Value == value) { combo.SelectedIndex = i; return; }
        combo.SelectedIndex = -1;
    }
}
