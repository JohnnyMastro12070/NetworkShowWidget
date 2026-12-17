namespace NetworkShow;

/// <summary>The Size setting: how big the widget is, in percent, on top of Windows display scaling.</summary>
internal static class WidgetSizes
{
    public const int Default = 125;

    /// <summary>The choices in the tray menu. settings.json also accepts any value from 75 to 300.</summary>
    public static readonly int[] Presets = { 100, 125, 150, 175 };

    public static int Normalize(int percent) => percent is >= 75 and <= 300 ? percent : Default;
}
