using System.Globalization;

namespace ShopSphere.Web;

/// <summary>
/// ToString("C") renders using the ambient culture, and the container sets none, so
/// InvariantCulture's generic currency sign (¤) shows up instead of a real symbol. ShopSphere
/// prices in euros, so format explicitly against that culture rather than the machine's.
/// </summary>
public static class MoneyFormat
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("de-DE");

    public static string ToDisplay(decimal amount) => amount.ToString("C", Culture);
}
