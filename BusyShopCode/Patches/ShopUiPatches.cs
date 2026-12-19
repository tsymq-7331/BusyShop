using BusyShop.BusyShopCode.Runtime;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;

namespace BusyShop.BusyShopCode.Patches;

[HarmonyPatch]
internal static class ShopUiPatches
{
    private const string HudBarName = "BusyShopHudBar";
    private const string SpendingPanelName = "BusyShopSpendingPanel";
    private const string SpendingLabelName = "BusyShopSpendingLabel";
    private const string RefreshButtonName = "BusyShopRefreshButton";
    private const string ConfirmOverlayName = "BusyShopConfirmOverlay";
    private const string ConfirmMessageName = "BusyShopConfirmMessage";

    [HarmonyPatch(typeof(NMerchantInventory), nameof(NMerchantInventory.Initialize))]
    [HarmonyPostfix]
    private static void AttachHudAfterInitialize(NMerchantInventory __instance)
    {
        EnsureHudNodes(__instance);
        RefreshShopUi(__instance);
    }

    [HarmonyPatch(typeof(NMerchantInventory), nameof(NMerchantInventory.Open))]
    [HarmonyPostfix]
    private static void RefreshHudOnOpen(NMerchantInventory __instance)
    {
        EnsureHudNodes(__instance);
        RefreshShopUi(__instance);
    }

    [HarmonyPatch(typeof(NMerchantInventory), "OnPurchaseCompleted")]
    [HarmonyPostfix]
    private static void RefreshHudAfterPurchase(NMerchantInventory __instance)
    {
        RefreshShopUi(__instance);
    }

    internal static void RefreshActiveShopUi()
    {
        NMerchantInventory? ui = NMerchantRoom.Instance?.Inventory;
        if (ui != null && GodotObject.IsInstanceValid(ui))
        {
            RefreshShopUi(ui);
        }
    }

    internal static void RefreshShopUi(NMerchantInventory ui)
    {
        if (!GodotObject.IsInstanceValid(ui))
            return;

        HBoxContainer? hudBar = ui.GetNodeOrNull<HBoxContainer>(HudBarName);
        if (hudBar == null)
            return;

        MerchantInventory? inventory = ui.Inventory;
        if (inventory == null || inventory.IsBlitzShop || !MainFile.RuntimeMode.GameplayChangesAllowed)
        {
            hudBar.Visible = false;
            HideConfirmOverlay(ui);
            return;
        }

        // 消费进度显示
        PanelContainer? spendingPanel = hudBar.GetNodeOrNull<PanelContainer>(SpendingPanelName);
        Label? spendingLabel = spendingPanel?.GetNodeOrNull<Label>(SpendingLabelName);
        string? progressText = ShopSpendingRewardService.GetProgressText(inventory.Player);
        bool showSpending = !string.IsNullOrEmpty(progressText);
        if (spendingPanel != null && spendingLabel != null)
        {
            spendingPanel.Visible = showSpending;
            if (showSpending)
                spendingLabel.Text = progressText!;
        }

        // 商店刷新按钮
        Button? refreshButton = hudBar.GetNodeOrNull<Button>(RefreshButtonName);
        bool showRefresh = ShopRefreshService.IsNormalShopSupported(inventory);
        if (refreshButton != null)
        {
            refreshButton.Visible = showRefresh;
            if (showRefresh)
            {
                bool canRefresh = ShopRefreshService.CanRefresh(inventory, out int cost, out bool isFree);
                refreshButton.Disabled = !canRefresh;
                refreshButton.Text = isFree
                    ? ShopSpendingRewardService.GetLocText("BUSYSHOP.refresh.free", "免费刷新")
                    : $"{ShopSpendingRewardService.GetLocText("BUSYSHOP.refresh.button", "刷新商品")} ({cost}G)";
            }
        }

        hudBar.Visible = showSpending || showRefresh;
    }

    private static void EnsureHudNodes(NMerchantInventory ui)
    {
        if (ui.GetNodeOrNull<HBoxContainer>(HudBarName) != null)
            return;

        HBoxContainer hudBar = new()
        {
            Name = HudBarName,
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            GrowHorizontal = Control.GrowDirection.Both,
            OffsetTop = 18f,
            OffsetBottom = 64f,
            Alignment = BoxContainer.AlignmentMode.Center,
            ZIndex = 20
        };
        hudBar.AddThemeConstantOverride("separation", 16);

        // 消费里程进度标签
        PanelContainer spendingPanel = new()
        {
            Name = SpendingPanelName
        };
        spendingPanel.AddThemeStyleboxOverride("panel", CreateBadgeStyle(new Color(0.10f, 0.12f, 0.16f, 0.88f), new Color(0.75f, 0.62f, 0.30f, 0.90f)));

        Label spendingLabel = new()
        {
            Name = SpendingLabelName,
            VerticalAlignment = VerticalAlignment.Center
        };
        spendingLabel.AddThemeFontSizeOverride("font_size", 20);
        spendingLabel.AddThemeColorOverride("font_color", new Color(0.98f, 0.92f, 0.72f));
        spendingPanel.AddChild(spendingLabel);
        hudBar.AddChild(spendingPanel);

        // 刷新按钮
        Button refreshButton = new()
        {
            Name = RefreshButtonName,
            CustomMinimumSize = new Vector2(180f, 42f),
            FocusMode = Control.FocusModeEnum.All
        };
        refreshButton.AddThemeFontSizeOverride("font_size", 20);
        refreshButton.AddThemeStyleboxOverride("normal", CreateBadgeStyle(new Color(0.16f, 0.25f, 0.36f, 0.94f), new Color(0.50f, 0.72f, 0.92f, 0.95f)));
        refreshButton.AddThemeStyleboxOverride("hover", CreateBadgeStyle(new Color(0.22f, 0.34f, 0.48f, 0.98f), new Color(0.75f, 0.88f, 1.0f, 1.0f)));
        refreshButton.AddThemeStyleboxOverride("disabled", CreateBadgeStyle(new Color(0.14f, 0.14f, 0.16f, 0.75f), new Color(0.35f, 0.35f, 0.38f, 0.70f)));
        refreshButton.Pressed += () => OnRefreshButtonPressed(ui);
        hudBar.AddChild(refreshButton);

        ui.AddChild(hudBar);
        EnsureConfirmOverlay(ui);
    }

    private static void EnsureConfirmOverlay(NMerchantInventory ui)
    {
        if (ui.GetNodeOrNull<ColorRect>(ConfirmOverlayName) != null)
            return;

        ColorRect overlay = new()
        {
            Name = ConfirmOverlayName,
            Visible = false,
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 1f,
            Color = new Color(0f, 0f, 0f, 0.55f),
            MouseFilter = Control.MouseFilterEnum.Stop,
            ZIndex = 40
        };

        CenterContainer center = new()
        {
            AnchorLeft = 0f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 1f
        };

        PanelContainer dialog = new()
        {
            CustomMinimumSize = new Vector2(520f, 180f)
        };
        dialog.AddThemeStyleboxOverride("panel", CreateBadgeStyle(new Color(0.10f, 0.12f, 0.17f, 0.96f), new Color(0.85f, 0.68f, 0.32f, 0.95f), 16));

        VBoxContainer vbox = new()
        {
            Alignment = BoxContainer.AlignmentMode.Center
        };
        vbox.AddThemeConstantOverride("separation", 18);

        Label message = new()
        {
            Name = ConfirmMessageName,
            HorizontalAlignment = HorizontalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        message.AddThemeFontSizeOverride("font_size", 22);
        message.AddThemeColorOverride("font_color", Colors.White);
        vbox.AddChild(message);

        HBoxContainer buttons = new()
        {
            Alignment = BoxContainer.AlignmentMode.Center
        };
        buttons.AddThemeConstantOverride("separation", 24);

        Button confirmBtn = new()
        {
            Text = "OK",
            CustomMinimumSize = new Vector2(120f, 40f)
        };
        confirmBtn.AddThemeFontSizeOverride("font_size", 20);
        confirmBtn.Pressed += () =>
        {
            overlay.Visible = false;
            _ = ShopRefreshService.TryRefreshAsync(ui);
        };

        Button cancelBtn = new()
        {
            Text = "Cancel",
            CustomMinimumSize = new Vector2(120f, 40f)
        };
        cancelBtn.AddThemeFontSizeOverride("font_size", 20);
        cancelBtn.Pressed += () => overlay.Visible = false;

        buttons.AddChild(confirmBtn);
        buttons.AddChild(cancelBtn);
        vbox.AddChild(buttons);
        dialog.AddChild(vbox);
        center.AddChild(dialog);
        overlay.AddChild(center);
        ui.AddChild(overlay);
    }

    private static void OnRefreshButtonPressed(NMerchantInventory ui)
    {
        MerchantInventory? inventory = ui.Inventory;
        if (!ShopRefreshService.CanRefresh(inventory, out _, out _))
            return;

        if (ShopRefreshService.NeedsRefreshConfirmation(inventory!.Player))
        {
            ShowConfirmOverlay(ui);
            return;
        }

        _ = ShopRefreshService.TryRefreshAsync(ui);
    }

    private static void ShowConfirmOverlay(NMerchantInventory ui)
    {
        ColorRect? overlay = ui.GetNodeOrNull<ColorRect>(ConfirmOverlayName);
        if (overlay == null)
            return;

        Label? message = overlay.FindChild(ConfirmMessageName, true, false) as Label;
        if (message != null)
        {
            message.Text = ShopSpendingRewardService.GetLocText(
                "BUSYSHOP.refresh.confirm",
                "当前商店仍有免费遗物或已砍价商品，确定要刷新吗？");
        }
        overlay.Visible = true;
    }

    private static void HideConfirmOverlay(NMerchantInventory ui)
    {
        ColorRect? overlay = ui.GetNodeOrNull<ColorRect>(ConfirmOverlayName);
        if (overlay != null)
            overlay.Visible = false;
    }

    private static StyleBoxFlat CreateBadgeStyle(Color bg, Color border, int padding = 10)
    {
        return new StyleBoxFlat
        {
            BgColor = bg,
            BorderColor = border,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            ContentMarginLeft = padding + 4,
            ContentMarginRight = padding + 4,
            ContentMarginTop = padding - 2,
            ContentMarginBottom = padding - 2
        };
    }
}
