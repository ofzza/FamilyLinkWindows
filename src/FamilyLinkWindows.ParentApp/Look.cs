using System.Windows;
using System.Windows.Media.Imaging;

namespace FamilyLinkWindows.ParentApp;

/// <summary>What all windows of the app have in common.</summary>
internal static class Look
{
  /// <summary>The modern theme is known to fail together with high contrast.</summary>
  public static ThemeMode Theme => SystemParameters.HighContrast ? ThemeMode.None : ThemeMode.System;

  public static void Prepare(Application app, ThemeMode theme)
  {
    app.ThemeMode = theme;
    app.Resources.MergedDictionaries.Add(new() { Source = new("pack://application:,,,/FamilyLinkWindows.ParentApp;component/Styles.xaml") });
  }

  public static BitmapFrame Icon
  {
    get
    {
      using var icon = typeof(Look).Assembly.GetManifestResourceStream("icon.ico")!;
      return BitmapFrame.Create(icon, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
    }
  }

  public static Visibility If(bool isVisible) => isVisible ? Visibility.Visible : Visibility.Collapsed;

  /// <summary>Shows a text, or nothing at all, without a gap where it would be.</summary>
  public static void Set(System.Windows.Controls.TextBlock block, string? text)
  {
    block.Text = text ?? "";
    block.Visibility = If(!string.IsNullOrEmpty(text));
  }
}
