using System.Reflection;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Modding;
using MoreUpgradedCardPreviews.Compatibility;
using MoreUpgradedCardPreviews.Patches;
using MoreUpgradedCardPreviews.Settings;
using STS2RitsuLib;
using STS2RitsuLib.Interop;

namespace MoreUpgradedCardPreviews;

[ModInitializer(nameof(Initialize))]
public static class Main
{
    public static Logger Logger { get; private set; } = null!;

    public static void Initialize()
    {
        var assembly = Assembly.GetExecutingAssembly();

        Logger = RitsuLibFramework.CreateLogger(ModInfo.Id);
        ModTypeDiscoveryHub.RegisterModAssembly(ModInfo.Id, assembly);
        RitsuLibFramework.EnsureGodotScriptsRegistered(assembly, Logger);

        ModSettingsRegistry.Register();

        var patcher = RitsuLibFramework.CreatePatcher(ModInfo.Id, "main");
        //In-combat
        GameCompatibility.RegisterPatch<CombatPileScreenPatch>(patcher, CombatPileScreenPatch.AddTo);
        GameCompatibility.RegisterPatch<CardGeneratorSelectionScreenPatch>(patcher, CardGeneratorSelectionScreenPatch.AddTo);

        //Post-combat
        GameCompatibility.RegisterPatch<CardRewardSelectionScreenPatch>(patcher, CardRewardSelectionScreenPatch.AddTo);

        //Vanilla card selection screens
        GameCompatibility.RegisterPatch<CardUpgradeSelectionScreenPatch>(patcher, CardUpgradeSelectionScreenPatch.AddTo);
        GameCompatibility.RegisterPatch<CardTransformSelectionScreenPatch>(patcher, CardTransformSelectionScreenPatch.AddTo);

        //Card selection screens
        GameCompatibility.RegisterPatch<CardRemovalSelectionScreenPatch>(patcher, CardRemovalSelectionScreenPatch.AddTo);
        GameCompatibility.RegisterPatch<CardDuplicateSelectionScreenPatch>(patcher, CardDuplicateSelectionScreenPatch.AddTo);
        GameCompatibility.RegisterPatch<CardEnchantSelectionScreenPatch>(patcher, CardEnchantSelectionScreenPatch.AddTo);
        GameCompatibility.RegisterPatch<CardBundleSelectionScreenPatch>(patcher, CardBundleSelectionScreenPatch.AddTo);
        GameCompatibility.RegisterPatch<BlitzStartingCardSelectionScreenPatch>(patcher, BlitzStartingCardSelectionScreenPatch.AddTo);

        // Merchant shop
        GameCompatibility.RegisterPatch<MerchantShopUpgradePreviewPatch>(patcher, MerchantShopUpgradePreviewPatch.AddTo);

        RitsuLibFramework.ApplyRequiredPatcher(patcher, DisableMod);
    }

    private static void DisableMod()
    {
        Logger.Error("Failed to apply required patches. Disabling mod.");
    }
}