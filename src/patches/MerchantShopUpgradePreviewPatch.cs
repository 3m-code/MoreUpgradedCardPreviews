using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Godot;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MoreUpgradedCardPreviews.Core;
using MoreUpgradedCardPreviews.Settings.Configs;
using MoreUpgradedCardPreviews.UI;
using STS2RitsuLib.Patching.Core;
using STS2RitsuLib.Patching.Models;

namespace MoreUpgradedCardPreviews.Patches;

public sealed class MerchantShopUpgradePreviewPatch : UpgradePreviewPatch<NMerchantInventory>
{
    private static readonly ConditionalWeakTable<NMerchantInventory, MerchantShopUpgradePreviewPatch> ActiveInventories = new();
    private static readonly ConditionalWeakTable<NMerchantCard, MerchantShopUpgradePreviewPatch> ActiveCardSlots = new();

    private readonly Dictionary<NCard, (CardModel Original, CardModel Upgraded)> _previewCards = new();
    private readonly List<NMerchantCard> _cardSlots = new();
    private readonly List<(MerchantEntry Entry, Action<PurchaseStatus> Handler)> _purchaseFailureHandlers = new();

    private bool _purchaseInProgress;

    private MerchantShopUpgradePreviewPatch(NMerchantInventory inventory) : base(inventory)
    {
    }

    public static void AddTo(ModPatcher patcher)
    {
        patcher.RegisterPatch(new ModPatchInfo(
            $"{ModInfo.Id}.merchant_shop_initialize",
            typeof(NMerchantInventory),
            nameof(NMerchantInventory.Initialize),
            typeof(MerchantShopUpgradePreviewPatch),
            false,
            "Creates the merchant shop upgrade-preview toggle."));

        patcher.RegisterPatch(new ModPatchInfo(
            $"{ModInfo.Id}.merchant_shop_open",
            typeof(NMerchantInventory),
            nameof(NMerchantInventory.Open),
            typeof(InventoryOpenedHook),
            false,
            "Shows the upgrade-preview toggle when the merchant inventory opens."));

        patcher.RegisterPatch(new ModPatchInfo(
            $"{ModInfo.Id}.merchant_shop_close",
            typeof(NMerchantInventory),
            "Close",
            typeof(InventoryClosedHook),
            false,
            "Restores shop cards and hides the toggle when the merchant inventory closes."));

        patcher.RegisterPatch(new ModPatchInfo(
            $"{ModInfo.Id}.merchant_shop_purchase_started",
            typeof(NMerchantSlot),
            "OnSelected",
            typeof(CardPurchaseStartedHook),
            false,
            "Restores original card models before a shop purchase."));

        patcher.RegisterPatch(new ModPatchInfo(
            $"{ModInfo.Id}.merchant_shop_card_updated",
            typeof(NMerchantCard),
            "UpdateVisual",
            typeof(CardVisualUpdatedHook),
            false,
            "Reapplies previews when the merchant refreshes a card slot."));

        patcher.RegisterPatch(new ModPatchInfo(
            $"{ModInfo.Id}.merchant_shop_purchase_completed",
            typeof(NMerchantCard),
            "OnSuccessfulPurchase",
            typeof(CardPurchaseCompletedHook),
            false,
            "Reapplies previews after a card purchase completes."));
    }

    public static void Postfix(NMerchantInventory __instance)
    {
        try
        {
            var inventory = __instance.Inventory;
            if (inventory == null)
                return;
            
            if (inventory.CharacterCardEntries.Count + inventory.ColorlessCardEntries.Count == 0)
                return;

            if (ActiveInventories.TryGetValue(__instance, out _))
                return;

            var patch = new MerchantShopUpgradePreviewPatch(__instance);
            ActiveInventories.Add(__instance, patch);

            foreach (var slot in patch.GetCardSlots())
                patch.RegisterCardSlot(slot);

            __instance.TreeExiting += patch.OnInventoryExiting;
            patch.Attach();
        }
        catch (Exception ex)
        {
            Main.Logger.Error($"Failed to attach merchant shop upgrade preview: {ex}");
        }
    }

    protected override bool IsEnabled() => MerchantShopSettingsConfig.Instance.IsUpgradePreviewEnabled();

    protected override void SubscribeToSettingChanges(Action<bool> handler) =>
        MerchantShopSettingsConfig.Instance.SubscribeToUpgradePreviewChanges(handler);

    protected override void UnsubscribeFromSettingChanges(Action<bool> handler) =>
        MerchantShopSettingsConfig.Instance.UnsubscribeFromUpgradePreviewChanges(handler);

    protected override void OnToggleCreated(UpgradePreviewToggle toggle)
    {
        toggle.Container.Visible = Screen.IsOpen;
    }

    protected override void ApplyPreview(bool showingUpgrades)
    {
        if (!showingUpgrades)
        {
            RestoreOriginalCards();
            return;
        }

        if (!Screen.IsOpen || _purchaseInProgress)
            return;

        foreach (var slot in GetCardSlots())
            ApplyPreviewToSlot(slot);
    }

    private IEnumerable<NMerchantCard> GetCardSlots()
    {
        var characterCards = Screen.GetNodeOrNull<Control>("%CharacterCards");
        if (characterCards != null)
        {
            foreach (var slot in characterCards.GetChildren().OfType<NMerchantCard>())
                yield return slot;
        }

        var colorlessCards = Screen.GetNodeOrNull<Control>("%ColorlessCards");
        if (colorlessCards != null)
        {
            foreach (var slot in colorlessCards.GetChildren().OfType<NMerchantCard>())
                yield return slot;
        }
    }

    private void RegisterCardSlot(NMerchantCard slot)
    {
        if (_cardSlots.Contains(slot) || slot.Entry is not MerchantCardEntry entry)
            return;

        ActiveCardSlots.Remove(slot);
        ActiveCardSlots.Add(slot, this);
        _cardSlots.Add(slot);

        Action<PurchaseStatus> handler = _ => OnCardPurchaseFailed();
        entry.PurchaseFailed += handler;
        _purchaseFailureHandlers.Add((entry, handler));
    }

    private void OnInventoryOpened()
    {
        var toggle = Screen.GetNodeOrNull<Control>("UpgradePreviewToggleContainer");
        if (toggle != null)
            toggle.Visible = true;

        if (UpgradePreviewManager.Instance.IsShowingUpgrades)
            ApplyPreview(true);
    }

    private void OnInventoryClosing()
    {
        _purchaseInProgress = false;
        RestoreOriginalCards();

        var toggle = Screen.GetNodeOrNull<Control>("UpgradePreviewToggleContainer");
        if (toggle != null)
            toggle.Visible = false;
    }

    private void OnCardPurchaseStarted()
    {
        if (!Screen.IsOpen || !UpgradePreviewManager.Instance.IsShowingUpgrades)
            return;

        _purchaseInProgress = true;
        RestoreOriginalCards();
    }

    private void OnCardPurchaseFailed()
    {
        if (!_purchaseInProgress)
            return;

        _purchaseInProgress = false;
        if (Screen.IsOpen && UpgradePreviewManager.Instance.IsShowingUpgrades)
            ApplyPreview(true);
    }

    private void OnCardPurchaseCompleted()
    {
        _purchaseInProgress = false;
        if (Screen.IsOpen && UpgradePreviewManager.Instance.IsShowingUpgrades)
            ApplyPreview(true);
    }

    private void OnCardVisualUpdated(NMerchantCard slot)
    {
        if (_purchaseInProgress || !Screen.IsOpen || !UpgradePreviewManager.Instance.IsShowingUpgrades)
            return;

        ApplyPreviewToSlot(slot);
    }

    private void ApplyPreviewToSlot(NMerchantCard slot)
    {
        if (!GodotObject.IsInstanceValid(slot) || !slot.Visible)
            return;
        if (slot.Entry is not MerchantCardEntry entry || entry.CreationResult == null)
            return;

        var cardHolder = slot.GetNodeOrNull<Control>("%CardHolder");
        var card = cardHolder?.GetChildren().OfType<NCard>().FirstOrDefault();
        if (card == null || !GodotObject.IsInstanceValid(card))
            return;

        if (_previewCards.TryGetValue(card, out var existing))
        {
            if (ReferenceEquals(card.Model, existing.Upgraded))
                return;

            if (!ReferenceEquals(card.Model, existing.Original))
                _previewCards.Remove(card);
        }

        var original = card.Model;
        if (original == null || !original.IsUpgradable)
            return;

        try
        {
            var upgraded = (CardModel)original.MutableClone();
            CardUpgradeCompatibility.UpgradeForPreview(upgraded);

            _previewCards[card] = (original, upgraded);
            card.Model = upgraded;
            card.ShowUpgradePreview();
        }
        catch (Exception ex)
        {
            card.Model = original;
            _previewCards.Remove(card);
            Main.Logger.Error($"Could not display merchant shop upgrade preview for {original.Id}: {ex}");
        }
    }

    private void RestoreOriginalCards()
    {
        foreach (var (card, models) in _previewCards.ToArray())
        {
            if (!GodotObject.IsInstanceValid(card))
                continue;

            try
            {
                if (!ReferenceEquals(card.Model, models.Upgraded))
                    continue;

                card.Model = models.Original;
                card.UpdateVisuals(PileType.None, CardPreviewMode.Normal);
            }
            catch (Exception ex)
            {
                Main.Logger.Error($"Could not restore merchant shop card preview: {ex}");
            }
        }

        _previewCards.Clear();
    }

    private void OnInventoryExiting()
    {
        _purchaseInProgress = false;
        RestoreOriginalCards();

        foreach (var (entry, handler) in _purchaseFailureHandlers)
            entry.PurchaseFailed -= handler;
        _purchaseFailureHandlers.Clear();

        foreach (var slot in _cardSlots)
            ActiveCardSlots.Remove(slot);
        _cardSlots.Clear();

        ActiveInventories.Remove(Screen);
        Screen.TreeExiting -= OnInventoryExiting;
    }

    private static bool TryGet(NMerchantInventory inventory, out MerchantShopUpgradePreviewPatch patch) =>
        ActiveInventories.TryGetValue(inventory, out patch!);

    private static bool TryGet(NMerchantCard slot, out MerchantShopUpgradePreviewPatch patch) =>
        ActiveCardSlots.TryGetValue(slot, out patch!);

    private static class InventoryOpenedHook
    {
        public static void Postfix(NMerchantInventory __instance)
        {
            if (TryGet(__instance, out var patch))
                patch.OnInventoryOpened();
        }
    }

    private static class InventoryClosedHook
    {
        public static void Prefix(NMerchantInventory __instance)
        {
            if (TryGet(__instance, out var patch))
                patch.OnInventoryClosing();
        }
    }

    private static class CardPurchaseStartedHook
    {
        public static void Prefix(NMerchantSlot __instance)
        {
            if (__instance is NMerchantCard slot && TryGet(slot, out var patch))
                patch.OnCardPurchaseStarted();
        }
    }

    private static class CardVisualUpdatedHook
    {
        public static void Postfix(NMerchantCard __instance)
        {
            if (TryGet(__instance, out var patch))
                patch.OnCardVisualUpdated(__instance);
        }
    }

    private static class CardPurchaseCompletedHook
    {
        public static void Postfix(NMerchantCard __instance)
        {
            if (TryGet(__instance, out var patch))
                patch.OnCardPurchaseCompleted();
        }
    }
}
