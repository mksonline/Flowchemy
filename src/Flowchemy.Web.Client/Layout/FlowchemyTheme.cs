using MudBlazor;

namespace Flowchemy.Web.Client.Layout;

/// <summary>
/// Flowchemy's own look: its colours in a light and a dark palette, and the system font stack. No web fonts are
/// loaded, so the strict CSP holds and nothing calls out to a font service.
/// </summary>
public static class FlowchemyTheme
{
    /// <summary>The theme every page uses; <see cref="MainLayout"/> picks the light or dark palette.</summary>
    public static MudTheme Theme { get; } = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#5B3FD1",
            Secondary = "#0F9D8A",
            AppbarBackground = "#FFFFFF",
            AppbarText = "#1F2335",
            Background = "#F7F7FB",
        },
        PaletteDark = new PaletteDark
        {
            Primary = "#9D8CF2",
            Secondary = "#3CC7B4",
            AppbarBackground = "#1B1D2A",
            AppbarText = "#E6E7EF",
            DrawerBackground = "#1B1D2A",
            Background = "#12131C",
            Surface = "#1E2030",
        },
        Typography = new Typography
        {
            Default = new DefaultTypography
            {
                FontFamily = ["system-ui", "-apple-system", "Segoe UI", "Roboto", "Helvetica Neue", "Arial", "sans-serif"],
            },
        },
    };
}
