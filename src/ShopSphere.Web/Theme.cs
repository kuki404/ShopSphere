using MudBlazor;

namespace ShopSphere.Web;

/// <summary>Custom emerald/coral theme — deliberately distinct from BookIt's teal/indigo and TaskFlow's violet/amber palettes.</summary>
public static class AppTheme
{
    public static readonly MudTheme Theme = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#059669",
            Secondary = "#F97362",
            AppbarBackground = "#059669",
            Background = "#FAFAFA",
            Surface = "#FFFFFF"
        },
        PaletteDark = new PaletteDark
        {
            Primary = "#34D399",
            Secondary = "#FB923C",
            AppbarBackground = "#0B1F19",
            Background = "#0F1512",
            Surface = "#17211C"
        },
        LayoutProperties = new LayoutProperties
        {
            DefaultBorderRadius = "8px"
        }
    };
}
