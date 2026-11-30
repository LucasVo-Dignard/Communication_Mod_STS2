using HarmonyLib;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Rewards;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Rewards;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace Communication_Mod.Communication_ModCode;

[HarmonyPatch(typeof(NRewardsScreen), "_Ready")]
public static class LootScanner
{
    public static NRewardsScreen? CurrentRewardsScreen = null;

    private static readonly HttpClient _httpClient = new HttpClient();
    private static readonly string _aiServerUrl = "http://127.0.0.1:5000/update_state";

    private static async Task SendDataToAI(string jsonPayload)
    {
        try
        {
            var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");
            HttpResponseMessage response = await _httpClient.PostAsync(_aiServerUrl, content);

            if (response.IsSuccessStatusCode)
            {
                string aiResponse = await response.Content.ReadAsStringAsync();
                if (!string.IsNullOrWhiteSpace(aiResponse) && aiResponse.Trim() != "OK")
                {
                    await Task.Delay(MainFile.ScaledDelay(250, 90));
                    Godot.Callable.From(() => NonCombatActionExecutor.Execute(aiResponse)).CallDeferred();
                }
            }
            else
            {
                Log.Info($"[WARNING - AI SERVER ERROR (LOOT)]: {response.StatusCode}");
            }
        }
        catch (Exception ex)
        {
            Log.Info($"[ERROR - AI NETWORK (LOOT)]: Could not connect. Is the AI running? ({ex.Message})");
        }
    }

    private static int GetCardValue(CardModel card, Func<CardModel, int> selector)
    {
        try { return card.DynamicVars == null ? 0 : selector(card); }
        catch { return 0; }
    }

    private static int _scanSeq = 0;
    private static int _postCombatProceedSeq = 0;

    private static void ScheduleScan(NRewardsScreen screen, int delayMs = 350)
    {
        if (screen == null || !Godot.GodotObject.IsInstanceValid(screen)) return;
        int seq = System.Threading.Interlocked.Increment(ref _scanSeq);
        if (delayMs <= 0)
        {
            Godot.Callable.From(() =>
            {
                if (seq == _scanSeq && Godot.GodotObject.IsInstanceValid(screen))
                {
                    ScanRewardsScreen(screen);
                }
            }).CallDeferred();
            return;
        }
        Task.Run(async () =>
        {
            await Task.Delay(MainFile.ScaledDelay(delayMs, 90));
            Godot.Callable.From(() =>
            {
                if (seq == _scanSeq && Godot.GodotObject.IsInstanceValid(screen))
                {
                    ScanRewardsScreen(screen);
                }
            }).CallDeferred();
        });
    }

    private static bool IsCardSelectionOverlayVisible()
    {
        return (NonCombatScanner.CurrentCardRewardScreen != null &&
                Godot.GodotObject.IsInstanceValid(NonCombatScanner.CurrentCardRewardScreen) &&
                NonCombatScanner.CurrentCardRewardScreen.Visible) ||
               (NonCombatScanner.CurrentChooseCardScreen != null &&
                Godot.GodotObject.IsInstanceValid(NonCombatScanner.CurrentChooseCardScreen) &&
                NonCombatScanner.CurrentChooseCardScreen.Visible);
    }

    private static void SendLootPayload(bool canSkip, object proceedButton, object rewards)
    {
        var lootData = new
        {
            Trigger = "Loot",
            CanSkip = canSkip,
            ProceedButton = proceedButton,
            Rewards = rewards
        };
        string jsonOutput = JsonSerializer.Serialize(lootData, new JsonSerializerOptions { WriteIndented = true });
        Task.Run(() => SendDataToAI(jsonOutput));
    }

    private static void EmitLootProceed(object? proceedButton = null)
    {
        proceedButton ??= new
        {
            Exists = true,
            Visible = true,
            Disabled = false
        };
        SendLootPayload(true, proceedButton, Array.Empty<object>());
    }

    private static bool IsAnyCardOrRewardsOverlayOpen()
    {
        var overlayStack = NOverlayStack.Instance;
        return overlayStack != null && Godot.GodotObject.IsInstanceValid(overlayStack) && overlayStack.ScreenCount > 0;
    }

    public static void SchedulePostCombatProceedCheckPublic(int delayMs = 350) => SchedulePostCombatProceedCheck(delayMs);

    private static void SchedulePostCombatProceedCheck(int delayMs = 350)
    {
        int seq = System.Threading.Interlocked.Increment(ref _postCombatProceedSeq);
        Task.Run(async () =>
        {
            for (int attempt = 0; attempt < 8; attempt++)
            {
                await Task.Delay(MainFile.ScaledDelay(delayMs, 90));
                if (seq != _postCombatProceedSeq) return;

                var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                Godot.Callable.From(() =>
                {
                    bool done = false;
                    try
                    {
                        if (seq != _postCombatProceedSeq)
                        {
                            done = true;
                            return;
                        }
                        if (NMapScreen.Instance != null && Godot.GodotObject.IsInstanceValid(NMapScreen.Instance) && NMapScreen.Instance.IsOpen)
                        {
                            done = true;
                            return;
                        }
                        if (CurrentRewardsScreen != null && Godot.GodotObject.IsInstanceValid(CurrentRewardsScreen) && CurrentRewardsScreen.Visible)
                        {
                            var overlayStack = NOverlayStack.Instance;
                            bool isTopOrSingleOverlay = overlayStack == null ||
                                                        !Godot.GodotObject.IsInstanceValid(overlayStack) ||
                                                        overlayStack.ScreenCount <= 1 ||
                                                        ReferenceEquals(overlayStack.Peek(), CurrentRewardsScreen);
                            if (!IsCardSelectionOverlayVisible() && isTopOrSingleOverlay)
                            {
                                var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
                                var rewardsProceed = CurrentRewardsScreen.GetType().GetField("_proceedButton", flags)?.GetValue(CurrentRewardsScreen) as NProceedButton;
                                var rewardButtons = CurrentRewardsScreen.GetType().GetField("_rewardButtons", flags)?.GetValue(CurrentRewardsScreen) as System.Collections.ICollection;
                                if ((CurrentRewardsScreen.IsComplete || (rewardButtons != null && rewardButtons.Count == 0)) &&
                                    rewardsProceed != null && Godot.GodotObject.IsInstanceValid(rewardsProceed) &&
                                    rewardsProceed.Visible && rewardsProceed.IsEnabled)
                                {
                                    Log.Info("[LOOT] Terminal RewardsScreen ProceedButton ready -> sending Loot Proceed.");
                                    EmitLootProceed();
                                    done = true;
                                    return;
                                }
                            }
                        }
                        var combatRoom = NCombatRoom.Instance;
                        if (combatRoom == null || !Godot.GodotObject.IsInstanceValid(combatRoom))
                        {
                            done = true;
                            return;
                        }
                        if (IsAnyCardOrRewardsOverlayOpen())
                        {
                            done = false;
                            return;
                        }

                        NProceedButton? proceedBtn = combatRoom.ProceedButton;
                        if (proceedBtn == null || !Godot.GodotObject.IsInstanceValid(proceedBtn) || !proceedBtn.Visible || !proceedBtn.IsEnabled)
                        {
                            done = false;
                            return;
                        }

                        Log.Info("[LOOT] Post-combat ProceedButton ready -> sending Loot Proceed.");
                        EmitLootProceed();
                        done = true;
                    }
                    finally
                    {
                        tcs.TrySetResult(done);
                    }
                }).CallDeferred();

                bool shouldStop = await tcs.Task;
                if (shouldStop) return;
            }
        });
    }

    [HarmonyPatch(typeof(NProceedButton), "OnEnable")]
    public static class CombatProceedEnabledPatch
    {
        public static void Postfix(NProceedButton __instance)
        {
            if (__instance == null || !Godot.GodotObject.IsInstanceValid(__instance)) return;

            var combatRoom = NCombatRoom.Instance;
            if (combatRoom != null && Godot.GodotObject.IsInstanceValid(combatRoom) && ReferenceEquals(__instance, combatRoom.ProceedButton))
            {
                SchedulePostCombatProceedCheck(300);
                return;
            }

            if (CurrentRewardsScreen != null && Godot.GodotObject.IsInstanceValid(CurrentRewardsScreen))
            {
                var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
                var rewardsProceed = CurrentRewardsScreen.GetType().GetField("_proceedButton", flags)?.GetValue(CurrentRewardsScreen) as NProceedButton;
                if (ReferenceEquals(__instance, rewardsProceed))
                {
                    if ((NOverlayStack.Instance?.ScreenCount ?? 0) <= 1)
                    {
                        ScanCurrentRewards();
                    }
                    return;
                }
            }

            var restRoom = NonCombatScanner.CurrentRestRoom ?? NRestSiteRoom.Instance;
            if (restRoom != null && Godot.GodotObject.IsInstanceValid(restRoom) && ReferenceEquals(__instance, restRoom.ProceedButton))
            {
                NonCombatScanner.ScheduleOverlayFreeAction(restRoom, () => NonCombatScanner.RescanRestRoom(restRoom), 350, 6);
                return;
            }

            var treasureRoom = NonCombatScanner.CurrentTreasureRoom;
            if (treasureRoom != null && Godot.GodotObject.IsInstanceValid(treasureRoom) && ReferenceEquals(__instance, treasureRoom.ProceedButton))
            {
                NonCombatScanner.ScheduleOverlayFreeAction(treasureRoom, () => NonCombatScanner.RescanTreasureRoom(treasureRoom), 350, 6);
                return;
            }

            var shop = NonCombatScanner.ShopManager.CurrentShopRoom ?? NMerchantRoom.Instance;
            if (shop != null && Godot.GodotObject.IsInstanceValid(shop) && ReferenceEquals(__instance, shop.ProceedButton))
            {
                if (NonCombatScanner.ShopManager.HasOpenedInventoryThisVisit && shop.Inventory?.IsOpen == false)
                {
                    Task.Run(async () =>
                    {
                        await Task.Delay(MainFile.ScaledDelay(300, 90));
                        Godot.Callable.From(() =>
                        {
                            if (Godot.GodotObject.IsInstanceValid(shop) && shop.Inventory?.IsOpen == false)
                            {
                                NonCombatScanner.ShopManager.ExecuteShopScan(shop, "SHOP_UPDATE");
                            }
                        }).CallDeferred();
                    });
                }
                return;
            }

            var btn = __instance;
            Task.Run(async () =>
            {
                await Task.Delay(MainFile.ScaledDelay(350, 90));
                Godot.Callable.From(() =>
                {
                    if (!Godot.GodotObject.IsInstanceValid(btn) || !btn.Visible || !btn.IsEnabled) return;
                    if ((NOverlayStack.Instance?.ScreenCount ?? 0) != 0) return;
                    if (NMapScreen.Instance != null && Godot.GodotObject.IsInstanceValid(NMapScreen.Instance) && NMapScreen.Instance.IsOpen) return;

                    NonCombatScanner.EmitProceedPrompt(btn);
                }).CallDeferred();
            });
        }
    }

    public static void Postfix(NRewardsScreen __instance)
    {
        if (__instance == null) return;
        CurrentRewardsScreen = __instance;
        ScheduleScan(__instance, 250);
    }

    [HarmonyPatch(typeof(NRewardsScreen), "AfterOverlayShown")]
    public static class RewardsOverlayShownPatch
    {
        public static void Postfix(NRewardsScreen __instance)
        {
            if (__instance == null) return;
            CurrentRewardsScreen = __instance;
            ScheduleScan(__instance, 350);
        }
    }

    [HarmonyPatch(typeof(NRewardsScreen), "AfterOverlayClosed")]
    public static class RewardsOverlayClosedPatch
    {
        public static void Postfix(NRewardsScreen __instance)
        {
            if (__instance != null && ReferenceEquals(CurrentRewardsScreen, __instance))
            {
                CurrentRewardsScreen = null;
            }
            SchedulePostCombatProceedCheck(400);
        }
    }

    [HarmonyPatch(typeof(NRewardsScreen), "UpdateScreenState")]
    public static class RewardsUpdateStatePatch
    {
        public static void Postfix(NRewardsScreen __instance)
        {
            if (__instance != null && Godot.GodotObject.IsInstanceValid(__instance) && __instance.IsComplete)
            {
                SchedulePostCombatProceedCheck(250);
            }
        }
    }

    public static void ScanCurrentRewards()
    {
        if (CurrentRewardsScreen != null && Godot.GodotObject.IsInstanceValid(CurrentRewardsScreen))
        {
            ScheduleScan(CurrentRewardsScreen, 0);
        }
    }

    public static void ScanRewardsScreen(NRewardsScreen screen)
    {
        if (screen == null || !Godot.GodotObject.IsInstanceValid(screen)) return;
        if (!screen.Visible) return;
        if (IsCardSelectionOverlayVisible())
        {
            return;
        }
        if (screen.IsComplete)
        {
            var completeProceedBtn = NonCombatScanner.ReadProceedButtonPublic(screen);
            bool exists = completeProceedBtn.TryGetValue("Exists", out var ex) && ex is bool exB && exB;
            bool visible = completeProceedBtn.TryGetValue("Visible", out var vis) && vis is bool visB && visB;
            bool disabled = completeProceedBtn.TryGetValue("Disabled", out var dis) && dis is bool disB && disB;
            if (exists && visible && !disabled)
            {
                EmitLootProceed(completeProceedBtn);
            }
            return;
        }
        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;

        var buttons = screen.GetType().GetField("_rewardButtons", flags)?.GetValue(screen) as System.Collections.IEnumerable;
        var rewardsList = new List<object>();

        if (buttons != null)
        {
            int idx = 0;
            foreach (var btn in buttons)
            {
                if (btn is NRewardButton rb && rb.Reward != null && Godot.GodotObject.IsInstanceValid(rb))
                {
                    rewardsList.Add(ExtractReward(rb.Reward, idx));
                }
                idx++;
            }
        }

        var proceedBtn = NonCombatScanner.ReadProceedButtonPublic(screen);
        bool skipDisallowed = screen.GetType().GetField("_skipDisallowed", flags)?.GetValue(screen) as bool? ?? false;

        SendLootPayload(!skipDisallowed, proceedBtn, rewardsList);
    }

    private static object ExtractReward(Reward reward, int index)
    {
        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
        string typeName = reward.GetType().Name;
        string instanceId = reward.GetHashCode().ToString();

        switch (reward)
        {
            case GoldReward gold:
                object? goldVal = gold.GetType().GetProperty("Amount", flags)?.GetValue(gold) ??
                                  gold.GetType().GetField("Amount", flags)?.GetValue(gold) ??
                                  gold.GetType().GetField("_amount", flags)?.GetValue(gold) ??
                                  gold.GetType().GetField("amount", flags)?.GetValue(gold);
                int goldAmount = goldVal != null ? Convert.ToInt32(goldVal) : 0;
                return new { Index = index, InstanceId = instanceId, Type = "Gold", Amount = goldAmount };

            case PotionReward potion:
                object? pModel = potion.GetType().GetProperty("Potion", flags)?.GetValue(potion) ??
                                 potion.GetType().GetField("Potion", flags)?.GetValue(potion) ??
                                 potion.GetType().GetField("_potion", flags)?.GetValue(potion);
                string pId = ExtractId(pModel) ?? "UnknownPotion";
                return new { Index = index, InstanceId = instanceId, Type = "Potion", PotionId = pId };

            case RelicReward relic:
                object? rModel = relic.GetType().GetProperty("Relic", flags)?.GetValue(relic) ??
                                 relic.GetType().GetField("Relic", flags)?.GetValue(relic) ??
                                 relic.GetType().GetField("_relic", flags)?.GetValue(relic);
                string rId = ExtractId(rModel) ?? "UnknownRelic";
                return new { Index = index, InstanceId = instanceId, Type = "Relic", RelicId = rId };

            case CardReward card:
                return new
                {
                    Index = index,
                    InstanceId = instanceId,
                    Type = "Card",
                    CanSkip = card.CanSkip,
                    Options = card.Cards.Select(k => new
                    {
                        CardId = k.Id.Entry,
                        Type = k.Type.ToString(),
                        Rarity = k.Rarity.ToString(),
                        IsUpgraded = k.IsUpgraded,
                        Cost = k.EnergyCost.CostsX ? "X" : k.EnergyCost.GetResolved().ToString(),
                        Enchantment = k.Enchantment?.Id.Entry ?? "",
                        EnchantmentAmount = k.Enchantment?.Amount ?? 0,
                        EnchantmentActive = k.Enchantment != null && k.Enchantment.Status.ToString() != "Disabled",
                        Damage = GetCardValue(k, x => x.DynamicVars.Damage.IntValue),
                        Block = GetCardValue(k, x => x.DynamicVars.Block.IntValue),
                        DrawsCards = GetCardValue(k, x => x.DynamicVars.Cards.IntValue),
                        GivesEnergy = GetCardValue(k, x => x.DynamicVars.Energy.IntValue),
                        AppliesVulnerable = GetCardValue(k, x => x.DynamicVars.Vulnerable.IntValue),
                        AppliesWeak = GetCardValue(k, x => x.DynamicVars.Weak.IntValue),
                        AppliesPoison = GetCardValue(k, x => x.DynamicVars.Poison.IntValue),
                        GivesStrength = GetCardValue(k, x => x.DynamicVars.Strength.IntValue),
                        GivesDexterity = GetCardValue(k, x => x.DynamicVars.Dexterity.IntValue),
                    }).ToList()
                };

            default:
                return new { Index = index, InstanceId = instanceId, Type = typeName };
        }
    }

    private static string? ExtractId(object? model)
    {
        if (model == null) return null;
        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
        var idObj = model.GetType().GetProperty("Id", flags)?.GetValue(model) ??
                    model.GetType().GetField("Id", flags)?.GetValue(model) ??
                    model.GetType().GetField("_id", flags)?.GetValue(model);
        if (idObj == null) return null;
        var entryProp = idObj.GetType().GetProperty("Entry", flags);
        if (entryProp != null) return entryProp.GetValue(idObj)?.ToString();
        return idObj.ToString();
    }
}
