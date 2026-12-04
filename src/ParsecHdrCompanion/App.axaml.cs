using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace ParsecHdrCompanion;

internal static class SettingsApplication
{
    internal static int Run()
    {
        using var instance = new Mutex(true, @"Local\ParsecSdrAvaloniaSettings", out var created);
        if (!created)
            return 0;
        return AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .With(new Win32PlatformOptions
            {
                RenderingMode = [Win32RenderingMode.Software],
                CompositionMode = [Win32CompositionMode.RedirectionSurface]
            })
            .StartWithClassicDesktopLifetime([], ShutdownMode.OnMainWindowClose);
    }
}

public sealed partial class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
            lifetime.MainWindow = new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }

    internal void ChangeTheme(int preference) => RequestedThemeVariant = preference switch
    {
        1 => ThemeVariant.Light,
        2 => ThemeVariant.Dark,
        _ => ThemeVariant.Default
    };
}
