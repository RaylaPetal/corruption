using System;
using System.Linq;
using Corruption.Core;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Utility;

namespace Corruption.Windows;

/// The shop: Sins, what's for sale, what's owned and what's working.
public sealed partial class MainWindow
{
    private string? shopMessage;

    private void DrawShop(SceneEngine engine)
    {
        var save = engine.Save;
        var now = DateTime.UtcNow;

        Theme.CardBox("wallet", () =>
        {
            Theme.Icon(FontAwesomeIcon.Gem, Theme.Pink);
            ImGui.SameLine();
            ImGui.SetWindowFontScale(1.25f);
            ImGui.TextColored(Theme.PinkSoft, $"{save.Wallet.Sins} Sins");
            ImGui.SetWindowFontScale(1f);
            Theme.MutedText("Earned from your daily check-in, scenes, levels, goals and achievements.");
            if (shopMessage is { } message) ImGui.TextColored(Theme.Warning, message);
        }, stripe: Theme.Pink);

        DrawActiveEffects(save, now);
        DrawInventory(engine, now);

        foreach (var (category, name) in ItemCatalog.Categories)
        {
            var items = ItemBook.Offered(save).Where(i => ItemCatalog.CategoryOf(i) == category).ToList();
            if (items.Count == 0) continue;
            if (!ImGui.CollapsingHeader($"{name}###shop{category}", ImGuiTreeNodeFlags.DefaultOpen)) continue;
            foreach (var item in items) DrawShopItem(engine, item);
        }
        if (!save.Pregnancy.Enabled) Theme.MutedWrapped("Turn pregnancy on in Settings for fertility and pregnancy items.");

        if (ImGui.CollapsingHeader("Indulgences and Absolution###shopSinks", ImGuiTreeNodeFlags.DefaultOpen))
        {
            DrawIndulgences(engine);
            if (Absolution.Offered(save)) DrawAbsolution(engine, now);
        }

        DrawShopTitles(engine);
    }

    /// The next Indulgence rank: what it costs and what it adds, until the next prestige.
    private void DrawIndulgences(SceneEngine engine)
    {
        var save = engine.Save;
        Theme.CardBox("indulgences", () =>
        {
            Theme.Icon(FontAwesomeIcon.Fire, Theme.Pink);
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Indulgence");
            ImGui.SameLine();
            Theme.Pill(save.IndulgenceRank > 0 ? $"Rank {save.IndulgenceRank}" : "None yet", Theme.Muted);
            var price = Indulgences.PriceFor(save);
            var label = $"{price} Sins";
            Theme.AlignRight(Theme.IconButtonWidth(FontAwesomeIcon.ShoppingCart, label));
            var afford = save.Wallet.Sins >= price;
            if (!afford) ImGui.BeginDisabled();
            if (Theme.PrimaryButton(FontAwesomeIcon.ShoppingCart, $"{label}##buyIndulgence"))
                shopMessage = engine.BuyIndulgence() ?? $"You're at Indulgence rank {save.IndulgenceRank}.";
            if (!afford) ImGui.EndDisabled();
            if (!afford && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip($"You need {price - save.Wallet.Sins} more Sins.");
            var now = Indulgences.Factor(save.IndulgenceRank);
            var next = Indulgences.Factor(save.IndulgenceRank + 1);
            Theme.MutedWrapped(save.IndulgenceRank > 0
                ? $"Scene XP ×{now:0.00} now, ×{next:0.00} with the next rank. Each rank costs more, and prestige starts them over."
                : $"Each rank adds 2% scene XP: ×{next:0.00} with the first. Each rank costs more, and prestige starts them over.");
        }, stripe: Theme.Pink);
    }

    private void DrawShopItem(SceneEngine engine, ItemDef item)
    {
        var save = engine.Save;
        Theme.CardBox($"item{item.Id}", () =>
        {
            Theme.Icon(ItemIcons.Of(item.Id), item.Role == ItemRole.Anyone ? Theme.Violet : Theme.Pink);
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(item.Name);
            ImGui.SameLine();
            Theme.Pill(ItemIcons.Lasts(item), Theme.Muted);
            var price = ItemBook.PriceFor(save, item);
            var label = $"{price} Sins";
            Theme.AlignRight(Theme.IconButtonWidth(FontAwesomeIcon.ShoppingCart, label));
            var afford = save.Wallet.Sins >= price;
            if (!afford) ImGui.BeginDisabled();
            if (Theme.PrimaryButton(FontAwesomeIcon.ShoppingCart, $"{label}##buy{item.Id}"))
                shopMessage = engine.BuyItem(item.Id) ?? $"Bought {item.Name}. It's in your inventory.";
            if (!afford) ImGui.EndDisabled();
            if (!afford && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                ImGui.SetTooltip($"You need {price - save.Wallet.Sins} more Sins.");
            Theme.MutedText(item.Effect);
        });
    }

    /// Titles for sale: bought once and kept, worn from Profile.
    private void DrawShopTitles(SceneEngine engine)
    {
        var save = engine.Save;
        if (!ImGui.CollapsingHeader("Titles###shopTitles", ImGuiTreeNodeFlags.DefaultOpen)) return;
        Theme.MutedWrapped("Yours for good once bought. Wear one from the title picker on Profile: only the one you wear gives its bonus.");
        foreach (var title in TitleCatalog.All.Where(t => t.Source == TitleSource.Shop).OrderBy(t => t.Price))
        {
            var color = new System.Numerics.Vector4(PlateComposer.TitleColor(title), 1f);
            Theme.CardBox($"title{title.Id}", () =>
            {
                Theme.Icon(FontAwesomeIcon.Crown, color);
                ImGui.SameLine();
                ImGui.AlignTextToFramePadding();
                ImGui.TextColored(color, title.Name);
                if (TitleBook.IsUnlocked(save, title.Id))
                {
                    var state = TitleBook.Equipped(save)?.Id == title.Id ? "Wearing" : "Owned";
                    Theme.AlignRight(Theme.PillWidth(state));
                    Theme.Pill(state, Theme.Good);
                }
                else
                {
                    var label = $"{title.Price} Sins";
                    Theme.AlignRight(Theme.IconButtonWidth(FontAwesomeIcon.ShoppingCart, label));
                    var refusal = TitleBook.BuyRefusal(save, title);
                    if (refusal is not null) ImGui.BeginDisabled();
                    if (Theme.PrimaryButton(FontAwesomeIcon.ShoppingCart, $"{label}##buy{title.Id}"))
                        shopMessage = engine.BuyTitle(title.Id) ?? $"Bought the {title.Name} title. Wear it from Profile.";
                    if (refusal is not null)
                    {
                        ImGui.EndDisabled();
                        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip(refusal);
                    }
                }
                Theme.MutedText(title.IsCosmetic ? "Just for show, in a colour of its own" : title.Effect);
            }, stripe: color);
        }
    }

    /// Three more days with nothing fading, for a break away from scenes.
    private void DrawAbsolution(SceneEngine engine, DateTime now)
    {
        var save = engine.Save;
        Theme.CardBox("absolution", () =>
        {
            Theme.Icon(FontAwesomeIcon.Dove, Theme.Violet);
            ImGui.SameLine();
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted("Absolution");
            ImGui.SameLine();
            Theme.Pill(Absolution.IsActive(save, now) ? $"{ProfileTimers.Describe(save.AbsolvedUntilUtc - now)} left" : "+3 days", Theme.Muted);
            var label = $"{Absolution.Price} Sins";
            Theme.AlignRight(Theme.IconButtonWidth(FontAwesomeIcon.ShoppingCart, label));
            var refusal = Absolution.Refusal(save, now);
            if (refusal is not null) ImGui.BeginDisabled();
            if (Theme.PrimaryButton(FontAwesomeIcon.ShoppingCart, $"{label}##buyAbsolution"))
                shopMessage = engine.BuyAbsolution(now) ?? $"Absolved for {ProfileTimers.Describe(save.AbsolvedUntilUtc - now)}.";
            if (refusal is not null)
            {
                ImGui.EndDisabled();
                if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) ImGui.SetTooltip(refusal);
            }
            Theme.MutedWrapped("Nothing fades while you're absolved, and decay waits its usual time after it ends. Buy it before a break: each adds 3 days, up to 14.");
        }, stripe: Theme.Violet);
    }

    private static void DrawActiveEffects(CharacterSave save, DateTime now)
    {
        var active = save.Effects.Where(e => ItemBook.IsActive(save, e.Key, now)).ToList();
        if (active.Count == 0) return;
        Theme.CardBox("effects", () =>
        {
            Theme.Heading(FontAwesomeIcon.Magic, "Working now");
            foreach (var (id, effect) in active)
            {
                if (ItemCatalog.Find(id) is not { } item) continue;
                Theme.Icon(ItemIcons.Of(id), Theme.Pink);
                ImGui.SameLine();
                ImGui.TextUnformatted(item.Name);
                ImGui.SameLine();
                Theme.MutedWrapped($"{ItemIcons.Remaining(effect, now)}: {item.Effect}");
            }
        }, stripe: Theme.Violet);
    }

    private void DrawInventory(SceneEngine engine, DateTime now)
    {
        var owned = engine.Save.Inventory.Where(i => i.Value > 0).ToList();
        if (owned.Count == 0) return;
        Theme.CardBox("inventory", () =>
        {
            Theme.Heading(FontAwesomeIcon.Box, "Your items");
            foreach (var (id, count) in owned)
            {
                if (ItemCatalog.Find(id) is not { } item) continue;
                Theme.Icon(ItemIcons.Of(id), Theme.Violet);
                ImGui.SameLine();
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(count > 1 ? $"{item.Name} ×{count}" : item.Name);
                Theme.AlignRight(Theme.IconButtonWidth(FontAwesomeIcon.HandSparkles, "Use"));
                if (Theme.PrimaryButton(FontAwesomeIcon.HandSparkles, $"Use##use{id}"))
                    shopMessage = engine.UseItem(id, now);
            }
        });
        ImGuiHelpers.ScaledDummy(2f);
    }
}
