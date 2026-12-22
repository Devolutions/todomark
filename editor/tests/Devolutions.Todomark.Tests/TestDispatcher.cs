namespace Devolutions.Todomark.Tests;

using System.Runtime.CompilerServices;
using Avalonia.Threading;

// Avalonia makes its dispatcher when first asked for it. Two test classes asking at the same moment could get one still
// being made, and fail; made here, before any test runs.
internal static class TestDispatcher
{
    [ModuleInitializer]
    internal static void Initialize() => _ = Dispatcher.UIThread;
}
