using MudBlazor;

namespace Flowchemy.Web.Client.Layout;

/// <summary>
/// Flowchemy's own look: its colours and the system font stack. No web fonts are loaded, so the strict CSP holds and
/// nothing calls out to a font service.
/// </summary>
public static class FlowchemyTheme
{
    /// <summary>The theme every page uses.</summary>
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
        Typography = new Typography
        {
            Default = new DefaultTypography
            {
                FontFamily = ["system-ui", "-apple-system", "Segoe UI", "Roboto", "Helvetica Neue", "Arial", "sans-serif"],
            },
        },
    };
}
