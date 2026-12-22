namespace Devolutions.Todomark.Tests;

using System.Reflection;
using Avalonia.Media.TextFormatting;
using AvaloniaEdit.Rendering;

// The notes view reaches two members that are not public. Renamed by an update of AvaloniaEdit or Avalonia, they would
// fail on the phone only: this says so at the update.
public sealed class TodoHangingFormatterTests
{
    [Fact]
    public void TheMembersItReachesStillExist()
    {
        Assert.Equal(typeof(TextFormatter), typeof(TextView).GetField("_formatter", BindingFlags.Instance | BindingFlags.NonPublic)?.FieldType);
        Assert.NotNull(typeof(TextBounds).GetProperty(nameof(TextBounds.Rectangle))?.GetSetMethod(nonPublic: true));
    }
}
