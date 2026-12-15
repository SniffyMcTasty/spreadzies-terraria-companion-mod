using System.Collections.Immutable;

namespace SpreadziesTerrariaCompanion.Bridge;

public sealed record CatalogItem(int Type, string Key, string Name, int Rarity, int MaxStack, int Value,
    bool Consumable, bool Material, bool Accessory, int Defense, int Damage, string DamageClass,
    int Crit, int UseTime, int Mana, int Pick, int Axe, int Hammer);

public sealed record ItemPage(int Protocol, int Page, int Total, ImmutableArray<CatalogItem> Items);

internal sealed class Catalog(ImmutableArray<CatalogItem> items)
{
    public const int PageSize = 256;
    public const int MaxItems = 131072;
    private const string Prefix = "/api/v1/items/";

    public static bool TryRoute(string path, out int page)
    {
        page = 0;
        if (!path.StartsWith(Prefix, StringComparison.Ordinal)) return false;
        var digits = path.AsSpan(Prefix.Length);
        return digits.Length is > 0 and <= 3 && (digits.Length == 1 || digits[0] != '0')
            && int.TryParse(digits, System.Globalization.NumberStyles.None, null, out page)
            && page < MaxItems / PageSize;
    }

    public ItemPage? Read(int page)
    {
        int start = page * PageSize;
        if (page != 0 && start >= items.Length) return null;
        return new(State.Protocol, page, items.Length, items.Slice(start, Math.Min(PageSize, items.Length - start)));
    }
}
