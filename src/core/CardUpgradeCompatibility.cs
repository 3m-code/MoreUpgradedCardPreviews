using System;
using System.Reflection;
using MegaCrit.Sts2.Core.Models;

namespace MoreUpgradedCardPreviews.Core;

public static class CardUpgradeCompatibility
{
    private static readonly MethodInfo? UpgradeInternalWithoutArguments = typeof(CardModel).GetMethod(
        "UpgradeInternal",
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
        binder: null,
        types: Type.EmptyTypes,
        modifiers: null);

    private static readonly MethodInfo? UpgradeInternalWithSilentArgument = typeof(CardModel).GetMethod(
        "UpgradeInternal",
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
        binder: null,
        types: new[] { typeof(bool) },
        modifiers: null);

    public static void UpgradeForPreview(CardModel card)
    {
        ArgumentNullException.ThrowIfNull(card);

        if (UpgradeInternalWithoutArguments != null)
        {
            UpgradeInternalWithoutArguments.Invoke(card, null);
            return;
        }

        if (UpgradeInternalWithSilentArgument != null)
        {
            UpgradeInternalWithSilentArgument.Invoke(card, new object[] { false });
            return;
        }

        throw new MissingMethodException(
            typeof(CardModel).FullName,
            "UpgradeInternal() or UpgradeInternal(bool)");
    }
}
