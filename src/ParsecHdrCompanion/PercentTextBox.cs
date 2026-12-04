using System.Globalization;
using Avalonia.Controls;

namespace ParsecHdrCompanion;

public sealed class PercentTextBox : TextBox
{
    protected override Type StyleKeyOverride => typeof(TextBox);

    protected override string? CoerceText(string? value) =>
        base.CoerceText(string.IsNullOrEmpty(value) || TryRead(value, out _) ? value : Text);

    internal static bool TryRead(string? text, out int percent)
    {
        percent = 0;
        return text is { Length: > 0 and <= 3 } &&
               text.AsSpan().IndexOfAnyExceptInRange('0', '9') < 0 &&
               int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out percent) &&
               percent <= 100;
    }
}
