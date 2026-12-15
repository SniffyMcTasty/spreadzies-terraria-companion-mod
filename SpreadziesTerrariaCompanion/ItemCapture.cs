using System.Diagnostics;
using SpreadziesTerrariaCompanion.Bridge;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;

namespace SpreadziesTerrariaCompanion;

// Read default samples only on the game thread. Never retain an Item or run
// SetDefaults on behalf of a browser request.
internal sealed class ItemCapture
{
    private readonly List<CatalogItem> items = [];
    private int next = 1;
    private readonly GameCulture language = Language.ActiveCulture;

    public Catalog? Advance()
    {
        if (language != Language.ActiveCulture) throw new InvalidOperationException("Item language changed.");
        long start = Stopwatch.GetTimestamp();
        int limit = Math.Min(next + 256, ItemLoader.ItemCount);
        while (next < limit)
        {
            Capture(next++);
            if (Stopwatch.GetElapsedTime(start).TotalMilliseconds >= 1.5) break;
        }
        return next == ItemLoader.ItemCount ? new Catalog([.. items]) : null;
    }

    private void Capture(int type)
    {
        if (!ContentSamples.ItemsByType.TryGetValue(type, out var item) || item.IsAir ||
            ItemID.Sets.Deprecated[type]) return;
        string id = ItemID.Search.GetName(type);
        string key = type < ItemID.Count ? "Terraria/" + id : id;
        string name = item.Name;
        string damageClass = item.DamageType.FullName;
        if (items.Count >= Catalog.MaxItems || key.Length is 0 or > 512 || damageClass.Length > 512)
            throw new InvalidOperationException("Item metadata outside catalog limits.");
        if (string.IsNullOrWhiteSpace(name)) name = id;
        if (name.Length > 512) name = name[..(char.IsHighSurrogate(name[511]) ? 511 : 512)];
        items.Add(new(type, key, name, item.rare, item.maxStack, item.value,
            item.consumable, item.material, item.accessory, item.defense, item.damage, damageClass,
            item.crit, item.useTime, item.mana, item.pick, item.axe, item.hammer));
    }
}
