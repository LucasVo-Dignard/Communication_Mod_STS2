using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.CardRewardAlternatives;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Events;
using MegaCrit.Sts2.Core.Nodes.Ftue;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.RestSite;
using MegaCrit.Sts2.Core.Nodes.Rewards;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Nodes.Screens.GameOverScreen;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using MegaCrit.Sts2.Core.Nodes.Screens.TreasureRoomRelic;
using MegaCrit.Sts2.Core.Runs;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Communication_Mod.Communication_ModCode;

public static class NonCombatActionExecutor
{
    public static void Execute(string json)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            string actionType = root.GetProperty("Type").GetString() ?? "";
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;

            Log.Info($"[NON-COMBAT ACTION] Received {actionType}: {json}");

            switch (actionType)
            {
                case "ChooseEventOption":
                {
                    int index = root.TryGetProperty("Index", out var idxEl) ? idxEl.GetInt32() : 0;
                    var room = NonCombatScanner.CurrentEventRoom;
                    if (room == null || !Godot.GodotObject.IsInstanceValid(room))
                    {
                        Log.Warn("[NON-COMBAT ACTION] CurrentEventRoom is null/invalid.");
                        return;
                    }
                    var opts = room.GetType().GetField("_connectedOptions", flags)?.GetValue(room) as System.Collections.IList;
                    if (opts == null || opts.Count == 0)
                    {
                        Log.Warn("[NON-COMBAT ACTION] No connected event options.");
                        return;
                    }
                    if (index < 0 || index >= opts.Count)
                    {
                        Log.Warn($"[NON-COMBAT ACTION] Event option [{index}] out of range (count={opts.Count}).");
                        return;
                    }
                    if (opts[index] is not EventOption eventOption)
                    {
                        Log.Warn($"[NON-COMBAT ACTION] Connected option [{index}] is not an EventOption.");
                        return;
                    }

                    string textKey = eventOption.TextKey ?? "No Key";
                    var layout = room.Layout;
                    if (layout is NAncientEventLayout ancientLayout && Godot.GodotObject.IsInstanceValid(ancientLayout))
                    {
                        var hitbox = ancientLayout.GetType().GetField("_dialogueHitbox", flags)?.GetValue(ancientLayout) as NClickableControl;
                        for (int step = 0; step < 20; step++)
                        {
                            bool isOnLastLine = ancientLayout.GetType().GetProperty("IsDialogueOnLastLine", flags)?.GetValue(ancientLayout) as bool? ?? true;
                            bool hasActiveHitbox = hitbox != null && Godot.GodotObject.IsInstanceValid(hitbox) && hitbox.Visible && hitbox.IsEnabled;
                            bool anyButtonReady = ancientLayout.OptionButtons?.Any(b => b != null && Godot.GodotObject.IsInstanceValid(b) && b.Visible && b.IsEnabled) ?? false;
                            if ((isOnLastLine && !hasActiveHitbox) || anyButtonReady)
                            {
                                break;
                            }

                            int prevLine = ancientLayout.GetType().GetField("_currentDialogueLine", flags)?.GetValue(ancientLayout) as int? ?? -1;
                            if (hasActiveHitbox && hitbox != null)
                            {
                                hitbox.ForceClick();
                                Log.Info($"[NON-COMBAT ACTION] Advanced ancient dialogue via _dialogueHitbox.ForceClick() (line={prevLine}).");
                            }
                            else
                            {
                                ancientLayout.GetType().GetMethod("OnDialogueHitboxClicked", flags)?.Invoke(ancientLayout, new object?[] { hitbox });
                                Log.Info($"[NON-COMBAT ACTION] Advanced ancient dialogue via OnDialogueHitboxClicked (line={prevLine}).");
                            }

                            int nextLine = ancientLayout.GetType().GetField("_currentDialogueLine", flags)?.GetValue(ancientLayout) as int? ?? -1;
                            if (nextLine == prevLine && step >= 1)
                            {
                                break;
                            }
                        }
                    }

                    NEventOptionButton? targetBtn = null;
                    if (layout != null && Godot.GodotObject.IsInstanceValid(layout) && layout.OptionButtons != null)
                    {
                        targetBtn = layout.OptionButtons.FirstOrDefault(b =>
                            b != null && Godot.GodotObject.IsInstanceValid(b) && ReferenceEquals(b.Option, eventOption));
                        if (targetBtn == null)
                        {
                            targetBtn = layout.OptionButtons.FirstOrDefault(b =>
                                b != null && Godot.GodotObject.IsInstanceValid(b) &&
                                (b.GetType().GetProperty("Index", flags)?.GetValue(b) as int? ?? -1) == index);
                        }
                    }

                    if (targetBtn != null && Godot.GodotObject.IsInstanceValid(targetBtn) && targetBtn.Visible && targetBtn.IsEnabled)
                    {
                        targetBtn.ForceClick();
                        Log.Info($"[NON-COMBAT ACTION] ChooseEventOption [{index}] ({textKey}) executed via ForceClick.");
                    }
                    else
                    {
                        room.GetType().GetMethod("OptionButtonClicked", flags)?.Invoke(room, new object[] { eventOption, index });
                        Log.Info($"[NON-COMBAT ACTION] ChooseEventOption [{index}] ({textKey}) executed via OptionButtonClicked fallback.");
                    }
                    break;
                }

                case "ChooseMapNode":
                {
                    int x = root.GetProperty("X").GetInt32();
                    int y = root.GetProperty("Y").GetInt32();
                    var mapScreen = NonCombatScanner.CurrentMapScreen ?? NMapScreen.Instance;
                    if (mapScreen == null || !Godot.GodotObject.IsInstanceValid(mapScreen))
                    {
                        Log.Warn("[NON-COMBAT ACTION] NMapScreen is null/invalid.");
                        return;
                    }
                    var dictObj = mapScreen.GetType().GetField("_mapPointDictionary", flags)?.GetValue(mapScreen) as System.Collections.IDictionary;
                    NMapPoint? targetPoint = null;
                    if (dictObj != null)
                    {
                        foreach (System.Collections.DictionaryEntry de in dictObj)
                        {
                            if (de.Value is NMapPoint mp && Godot.GodotObject.IsInstanceValid(mp) && mp.Point != null)
                            {
                                if (mp.Point.coord.col == x && mp.Point.coord.row == y)
                                {
                                    targetPoint = mp;
                                    break;
                                }
                            }
                        }
                    }
                    if (targetPoint != null)
                    {
                        bool isInputDisabled = mapScreen.GetType().GetField("_isInputDisabled", flags)?.GetValue(mapScreen) as bool? ?? false;
                        if (isInputDisabled)
                        {
                            mapScreen.GetType().GetMethod("TryCancelStartOfActAnim", flags)?.Invoke(mapScreen, null);
                            Log.Info("[NON-COMBAT ACTION] Cancelled start-of-act map animation via TryCancelStartOfActAnim().");
                            isInputDisabled = mapScreen.GetType().GetField("_isInputDisabled", flags)?.GetValue(mapScreen) as bool? ?? false;
                        }
                        if (!isInputDisabled && targetPoint.Visible && targetPoint.IsEnabled)
                        {
                            targetPoint.ForceClick();
                            Log.Info($"[NON-COMBAT ACTION] Clicked map node ({x},{y}) via ForceClick.");
                        }
                        else
                        {
                            mapScreen.GetType().GetMethod("OnMapPointSelectedLocally", flags)?.Invoke(mapScreen, new object[] { targetPoint });
                            Log.Info($"[NON-COMBAT ACTION] Selected map node ({x},{y}) via OnMapPointSelectedLocally fallback.");
                        }
                    }
                    else
                    {
                        Log.Warn($"[NON-COMBAT ACTION] Map node ({x},{y}) not found.");
                    }
                    break;
                }

                case "ClaimReward":
                {
                    int index = root.GetProperty("Index").GetInt32();
                    var screen = LootScanner.CurrentRewardsScreen;
                    if (screen == null || !Godot.GodotObject.IsInstanceValid(screen))
                    {
                        Log.Warn("[NON-COMBAT ACTION] CurrentRewardsScreen is null/invalid.");
                        return;
                    }
                    var buttons = screen.GetType().GetField("_rewardButtons", flags)?.GetValue(screen) as System.Collections.IList;
                    if (buttons != null && index >= 0 && index < buttons.Count && buttons[index] is NClickableControl clickable && Godot.GodotObject.IsInstanceValid(clickable))
                    {
                        bool isCardReward = buttons[index] is NRewardButton rb && rb.Reward is MegaCrit.Sts2.Core.Rewards.CardReward;
                        clickable.ForceClick();
                        Log.Info($"[NON-COMBAT ACTION] Claimed reward [{index}] (isCardReward={isCardReward}).");
                        if (!isCardReward)
                        {
                            Task.Run(async () =>
                            {
                                await Task.Delay(MainFile.ScaledDelay(450, 90));
                                Godot.Callable.From(() => LootScanner.ScanCurrentRewards()).CallDeferred();
                            });
                        }
                    }
                    else
                    {
                        Log.Warn($"[NON-COMBAT ACTION] Reward button [{index}] not found.");
                    }
                    break;
                }

                case "ProceedRewards":
                {
                    var screen = LootScanner.CurrentRewardsScreen;
                    bool screenValid = screen != null && Godot.GodotObject.IsInstanceValid(screen) && screen.Visible;
                    if (screenValid)
                    {
                        var proceedBtn = screen!.GetType().GetField("_proceedButton", flags)?.GetValue(screen) as NProceedButton;
                        bool btnValid = proceedBtn != null && Godot.GodotObject.IsInstanceValid(proceedBtn);
                        Log.Info($"[NON-COMBAT ACTION] ProceedRewards (RewardsScreen): btnValid={btnValid}, Visible={(btnValid ? proceedBtn!.Visible : false)}, IsEnabled={(btnValid ? proceedBtn!.IsEnabled : false)}.");
                        if (btnValid && proceedBtn!.IsEnabled)
                        {
                            proceedBtn.ForceClick();
                            Log.Info("[NON-COMBAT ACTION] Clicked Proceed on rewards screen.");
                            break;
                        }
                    }

                    var combatRoom = NCombatRoom.Instance;
                    if (combatRoom != null && Godot.GodotObject.IsInstanceValid(combatRoom))
                    {
                        var combatProceedBtn = combatRoom.ProceedButton;
                        bool combatBtnValid = combatProceedBtn != null && Godot.GodotObject.IsInstanceValid(combatProceedBtn);
                        Log.Info($"[NON-COMBAT ACTION] ProceedRewards (CombatRoom): btnValid={combatBtnValid}, Visible={(combatBtnValid ? combatProceedBtn!.Visible : false)}, IsEnabled={(combatBtnValid ? combatProceedBtn!.IsEnabled : false)}.");
                        if (combatBtnValid && combatProceedBtn!.Visible && combatProceedBtn.IsEnabled)
                        {
                            combatProceedBtn.ForceClick();
                            Log.Info($"[NON-COMBAT ACTION] Clicked Proceed on combat room (Visible={combatProceedBtn.Visible}, IsEnabled={combatProceedBtn.IsEnabled}).");
                            break;
                        }
                    }

                    if (screenValid)
                    {
                        screen!.GetType().GetMethod("OnProceedButtonPressed", flags)?.Invoke(screen, new object?[] { null });
                        Log.Info("[NON-COMBAT ACTION] Invoked OnProceedButtonPressed fallback on rewards screen.");
                    }
                    else
                    {
                        Log.Warn("[NON-COMBAT ACTION] ProceedRewards: no active rewards screen or combat room ProceedButton found.");
                    }
                    break;
                }

                case "PickCardReward":
                {
                    int index = root.GetProperty("Index").GetInt32();
                    var chooseScreen = NonCombatScanner.CurrentChooseCardScreen;
                    var rewardScreen = NonCombatScanner.CurrentCardRewardScreen;

                    bool useChooseScreen = chooseScreen != null && Godot.GodotObject.IsInstanceValid(chooseScreen) &&
                                           (chooseScreen.Visible || rewardScreen == null || !Godot.GodotObject.IsInstanceValid(rewardScreen) || !rewardScreen.Visible);

                    bool handled = false;
                    if (useChooseScreen && chooseScreen != null)
                    {
                        chooseScreen.GetType().GetField("_noSelectionTimeMsec", flags)?.SetValue(chooseScreen, 0UL);
                        if (index < 0)
                        {
                            bool canSkip = chooseScreen.GetType().GetField("_canSkip", flags)?.GetValue(chooseScreen) as bool? ?? false;
                            if (canSkip)
                            {
                                chooseScreen.GetType().GetMethod("OnSkipButtonReleased", flags)?.Invoke(chooseScreen, new object?[] { null });
                                Log.Info("[NON-COMBAT ACTION] Skipped choose-a-card selection.");
                                handled = true;
                            }
                            else
                            {
                                Log.Warn("[NON-COMBAT ACTION] Choose-a-card screen cannot be skipped.");
                            }
                        }
                        else
                        {
                            var cards = chooseScreen.GetType().GetField("_cards", flags)?.GetValue(chooseScreen) as System.Collections.IList;
                            var cardRow = chooseScreen.GetType().GetField("_cardRow", flags)?.GetValue(chooseScreen) as Godot.Control;
                            if (cards != null && index >= 0 && index < cards.Count && cards[index] is CardModel targetCard && cardRow != null && Godot.GodotObject.IsInstanceValid(cardRow))
                            {
                                NCardHolder? holder = null;
                                foreach (var child in cardRow.GetChildren())
                                {
                                    if (child is NCardHolder h && Godot.GodotObject.IsInstanceValid(h) && ReferenceEquals(h.CardModel, targetCard))
                                    {
                                        holder = h;
                                        break;
                                    }
                                }
                                if (holder == null && index < cardRow.GetChildCount())
                                {
                                    holder = cardRow.GetChild(index) as NCardHolder;
                                }
                                if (holder != null && Godot.GodotObject.IsInstanceValid(holder))
                                {
                                    chooseScreen.GetType().GetMethod("SelectHolder", flags)?.Invoke(chooseScreen, new object[] { holder });
                                    Log.Info($"[NON-COMBAT ACTION] Picked choose-a-card [{index}] {targetCard.Id.Entry}.");
                                    handled = true;
                                }
                            }
                        }
                        if (handled)
                        {
                            NonCombatScanner.CurrentChooseCardScreen = null;
                        }
                    }
                    else
                    {
                        if (rewardScreen == null || !Godot.GodotObject.IsInstanceValid(rewardScreen))
                        {
                            Log.Warn("[NON-COMBAT ACTION] CurrentCardRewardScreen and CurrentChooseCardScreen are null/invalid.");
                            return;
                        }
                        rewardScreen.GetType().GetField("_noSelectionTimeMsec", flags)?.SetValue(rewardScreen, 0UL);
                        if (index < 0)
                        {
                            var extraOptions = rewardScreen.GetType().GetField("_extraOptions", flags)?.GetValue(rewardScreen) as IReadOnlyList<CardRewardAlternative>;
                            int skipAltIdx = -1;
                            if (extraOptions != null)
                            {
                                for (int i = 0; i < extraOptions.Count; i++)
                                {
                                    var alt = extraOptions[i];
                                    if (alt == null) continue;
                                    if (string.Equals(alt.OptionId, "Skip", StringComparison.OrdinalIgnoreCase) ||
                                        alt.AfterSelected.ToString() == "EndSelectionAndDoNotCompleteReward")
                                    {
                                        skipAltIdx = i;
                                        break;
                                    }
                                }
                            }
                            if (skipAltIdx >= 0)
                            {
                                rewardScreen.GetType().GetMethod("OnAlternateRewardSelected", flags)?.Invoke(rewardScreen, new object[] { skipAltIdx });
                                NonCombatScanner.CurrentCardRewardScreen = null;
                                Log.Info($"[NON-COMBAT ACTION] Skipped card reward via alternative [{skipAltIdx}].");
                                handled = true;
                            }
                            else
                            {
                                Log.Warn("[NON-COMBAT ACTION] Card reward screen has no Skip alternative.");
                            }
                        }
                        else
                        {
                            var options = rewardScreen.GetType().GetField("_options", flags)?.GetValue(rewardScreen) as System.Collections.IList;
                            if (options != null && index >= 0 && index < options.Count)
                            {
                                var opt = options[index];
                                CardModel? cm = opt as CardModel ?? (opt as CardCreationResult)?.Card;
                                if (cm != null)
                                {
                                    var holder = rewardScreen.GetCardHolder(cm);
                                    if (holder != null && Godot.GodotObject.IsInstanceValid(holder))
                                    {
                                        rewardScreen.GetType().GetMethod("SelectCard", flags)?.Invoke(rewardScreen, new object[] { holder });
                                        Log.Info($"[NON-COMBAT ACTION] Picked card reward [{index}] {cm.Id.Entry}.");
                                        handled = true;
                                    }
                                }
                            }
                        }
                    }

                    if (handled)
                    {
                        Task.Run(async () =>
                        {
                            await Task.Delay(MainFile.ScaledDelay(550, 90));
                            Godot.Callable.From(() => LootScanner.ScanCurrentRewards()).CallDeferred();
                        });
                        LootScanner.SchedulePostCombatProceedCheckPublic(650);
                    }
                    else
                    {
                        Log.Warn($"[NON-COMBAT ACTION] Could not pick card reward [{index}].");
                    }
                    break;
                }

                case "PickBundle":
                {
                    int index = root.GetProperty("Index").GetInt32();
                    var bundleScreen = NonCombatScanner.CurrentBundleSelectScreen;
                    if (bundleScreen == null || !Godot.GodotObject.IsInstanceValid(bundleScreen))
                    {
                        Log.Warn("[NON-COMBAT ACTION] CurrentBundleSelectScreen is null/invalid.");
                        return;
                    }

                    if (index < 0)
                    {
                        bool canSkip = bundleScreen.GetType().GetField("_canSkip", flags)?.GetValue(bundleScreen) as bool? ?? false;
                        if (canSkip)
                        {
                            ClickFieldOrInvokeFallback(bundleScreen, "_skipButton", "OnSkipButtonReleased", flags, "NChooseABundleSelectionScreen");
                            NonCombatScanner.CurrentBundleSelectScreen = null;
                        }
                        else
                        {
                            Log.Warn("[NON-COMBAT ACTION] Choose-a-bundle screen cannot be skipped.");
                        }
                        break;
                    }

                    var bundles = NonCombatScanner.GetBundleNodes(bundleScreen);
                    if (index >= bundles.Count)
                    {
                        Log.Warn($"[NON-COMBAT ACTION] Bundle index {index} out of range (count={bundles.Count}).");
                        break;
                    }

                    var target = bundles[index];
                    var onBundleClicked = bundleScreen.GetType().GetMethod("OnBundleClicked", flags);
                    if (onBundleClicked != null)
                    {
                        onBundleClicked.Invoke(bundleScreen, new object[] { target });
                        Log.Info($"[NON-COMBAT ACTION] Selected bundle [{index}] via OnBundleClicked.");
                    }
                    else if (target.Hitbox != null && Godot.GodotObject.IsInstanceValid(target.Hitbox))
                    {
                        target.Hitbox.ForceClick();
                        Log.Info($"[NON-COMBAT ACTION] Selected bundle [{index}] via Hitbox.ForceClick().");
                    }

                    NonCombatScanner.CurrentBundleSelectScreen = null;
                    Task.Run(async () =>
                    {
                        await Task.Delay(MainFile.ScaledDelay(250, 90));
                        Godot.Callable.From(() =>
                        {
                            if (Godot.GodotObject.IsInstanceValid(bundleScreen))
                            {
                                ClickFieldOrInvokeFallback(bundleScreen, "_previewConfirmButton", "ConfirmSelection", flags, "NChooseABundleSelectionScreen");
                            }
                        }).CallDeferred();
                    });
                    break;
                }

                case "ChooseRestOption":
                {
                    int index = root.GetProperty("Index").GetInt32();
                    var room = NonCombatScanner.CurrentRestRoom;
                    if (room == null || !Godot.GodotObject.IsInstanceValid(room) || room.Options == null) return;
                    if (index >= 0 && index < room.Options.Count)
                    {
                        var opt = room.Options[index];
                        var btn = room.GetButtonForOption(opt);
                        if (btn != null && Godot.GodotObject.IsInstanceValid(btn))
                        {
                            btn.ForceClick();
                            Log.Info($"[NON-COMBAT ACTION] Selected rest option [{index}] {opt.GetType().Name}.");
                            Task.Run(async () =>
                            {
                                await Task.Delay(MainFile.ScaledDelay(700, 90));
                                Godot.Callable.From(() => NonCombatScanner.RescanRestRoom(room)).CallDeferred();
                            });
                        }
                    }
                    break;
                }

                case "ProceedRest":
                {
                    var room = NonCombatScanner.CurrentRestRoom;
                    if (room == null || !Godot.GodotObject.IsInstanceValid(room)) return;
                    if (room.ProceedButton != null && Godot.GodotObject.IsInstanceValid(room.ProceedButton))
                    {
                        room.ProceedButton.ForceClick();
                        Log.Info("[NON-COMBAT ACTION] Clicked Proceed on campfire.");
                    }
                    break;
                }

                case "SelectDeckCard":
                {
                    if (NonCombatScanner.CurrentHandSelect != null &&
                        Godot.GodotObject.IsInstanceValid(NonCombatScanner.CurrentHandSelect) &&
                        NonCombatScanner.CurrentHandSelect.IsInCardSelection &&
                        (NonCombatScanner.CurrentDeckSelectScreen == null || !Godot.GodotObject.IsInstanceValid(NonCombatScanner.CurrentDeckSelectScreen)))
                    {
                        var hand = NonCombatScanner.CurrentHandSelect;
                        var handCards = new List<CardModel>(NonCombatScanner.CurrentHandSelectCards);
                        var onHolderPressed = hand.GetType().GetMethod("OnHolderPressed", flags);

                        if (root.TryGetProperty("Indices", out var handIdxArr) && handIdxArr.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var el in handIdxArr.EnumerateArray())
                            {
                                int idx = el.GetInt32();
                                if (idx >= 0 && idx < handCards.Count)
                                {
                                    var target = handCards[idx];
                                    var holder = hand.ActiveHolders.FirstOrDefault(h => ReferenceEquals(h.CardNode?.Model, target))
                                              ?? hand.ActiveHolders.FirstOrDefault(h => h.CardNode?.Model?.Id.Entry == target.Id.Entry);
                                    if (holder != null)
                                    {
                                        onHolderPressed?.Invoke(hand, new object[] { holder });
                                        Log.Info($"[NON-COMBAT ACTION] Selected hand card [{idx}] {target.Id.Entry}.");
                                    }
                                }
                            }
                        }

                        Task.Run(async () =>
                        {
                            await Task.Delay(MainFile.ScaledDelay(200, 90));
                            Godot.Callable.From(() =>
                            {
                                if (Godot.GodotObject.IsInstanceValid(hand) && hand.IsInCardSelection)
                                {
                                    NonCombatScanner.ConfirmHandSelect(hand, flags);
                                }
                            }).CallDeferred();
                        });

                        NonCombatScanner.CurrentHandSelect = null;
                        NonCombatScanner.CurrentHandSelectCards.Clear();
                        break;
                    }

                    var screen = NonCombatScanner.CurrentDeckSelectScreen;
                    if (screen == null || !Godot.GodotObject.IsInstanceValid(screen))
                    {
                        Log.Warn("[NON-COMBAT ACTION] CurrentDeckSelectScreen is null/invalid.");
                        return;
                    }
                    var cards = NonCombatScanner.DeckSelectScanner.GetDeckSelectCards(screen);
                    if (cards.Count == 0) return;

                    var onCardClicked = screen.GetType().GetMethod("OnCardClicked", flags);
                    if (root.TryGetProperty("Indices", out var idxArr) && idxArr.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var el in idxArr.EnumerateArray())
                        {
                            int idx = el.GetInt32();
                            if (idx >= 0 && idx < cards.Count)
                            {
                                var cm = cards[idx];
                                onCardClicked?.Invoke(screen, new object[] { cm });
                                Log.Info($"[NON-COMBAT ACTION] Selected deck card [{idx}] {cm.Id.Entry}.");
                            }
                        }
                    }

                    var previewButtons = new[] { "_singlePreviewConfirmButton", "_multiPreviewConfirmButton", "_previewConfirmButton" };
                    Task.Run(async () =>
                    {
                        await Task.Delay(MainFile.ScaledDelay(200, 90));
                        Godot.Callable.From(() =>
                        {
                            if (!Godot.GodotObject.IsInstanceValid(screen))
                            {
                                FinishDeckSelect();
                                return;
                            }

                            if (TryClickFirstButton(screen, flags, previewButtons))
                            {
                                FinishDeckSelect();
                                return;
                            }

                            if (TryClickFirstButton(screen, flags, "_confirmButton"))
                            {
                                Task.Run(async () =>
                                {
                                    await Task.Delay(MainFile.ScaledDelay(220, 90));
                                    Godot.Callable.From(() =>
                                    {
                                        if (Godot.GodotObject.IsInstanceValid(screen))
                                        {
                                            TryClickFirstButton(screen, flags, previewButtons);
                                        }
                                        FinishDeckSelect();
                                    }).CallDeferred();
                                });
                                return;
                            }

                            var confirmMethod = screen.GetType().GetMethod("ConfirmSelection", flags)
                                             ?? screen.GetType().GetMethod("CompleteSelection", flags);
                            if (confirmMethod != null)
                            {
                                var paramArgs = confirmMethod.GetParameters().Length == 1 ? new object?[] { null } : null;
                                confirmMethod.Invoke(screen, paramArgs);
                                Log.Info($"[NON-COMBAT ACTION] Confirmed deck selection via {confirmMethod.Name}.");
                            }
                            FinishDeckSelect();
                        }).CallDeferred();
                    });
                    break;
                }

                case "ShopOpen":
                {
                    var shop = NonCombatScanner.ShopManager.CurrentShopRoom;
                    if (shop == null || !Godot.GodotObject.IsInstanceValid(shop)) return;
                    NonCombatScanner.ShopManager.HasOpenedInventoryThisVisit = true;
                    shop.OpenInventory();
                    Log.Info("[NON-COMBAT ACTION] Opened shop inventory.");
                    NonCombatScanner.ShopManager.ScheduleShopScan(shop, "SHOP_UPDATE", 500);
                    break;
                }

                case "ShopBuy":
                {
                    int entryId = root.GetProperty("EntryId").GetInt32();
                    var shop = NonCombatScanner.ShopManager.CurrentShopRoom;
                    if (shop == null || !Godot.GodotObject.IsInstanceValid(shop)) return;
                    if (NonCombatScanner.ShopManager.SlotByEntryId.TryGetValue(entryId, out var slot) && Godot.GodotObject.IsInstanceValid(slot))
                    {
                        var entry = slot.Entry;
                        bool isCardRemoval = entry is MerchantCardRemovalEntry ||
                                             (entry?.GetType().Name.Contains("Removal") == true);
                        string entryType = entry?.GetType().Name ?? "null";
                        bool isStocked = entry?.IsStocked ?? false;
                        Log.Info($"[NON-COMBAT ACTION] Buying shop entry {entryId} (type={entryType}, isStocked={isStocked}, isCardRemoval={isCardRemoval}).");

                        var onSelected = slot.GetType().GetMethod("OnSelected", flags) ??
                                         typeof(NMerchantSlot).GetMethod("OnSelected", flags);
                        if (onSelected != null)
                        {
                            var res = onSelected.Invoke(slot, null);
                            if (res is Task task)
                            {
                                _ = task.ContinueWith(
                                    t => Log.Error($"[NON-COMBAT ACTION] ShopBuy OnSelected failed: {t.Exception}"),
                                    TaskContinuationOptions.OnlyOnFaulted);
                            }
                            if (!isCardRemoval)
                            {
                                NonCombatScanner.ShopManager.ScheduleShopScan(shop, "SHOP_UPDATE", 450);
                            }
                        }
                        else
                        {
                            Log.Warn($"[NON-COMBAT ACTION] OnSelected method not found on {slot.GetType().Name}.");
                        }
                    }
                    else
                    {
                        Log.Warn($"[NON-COMBAT ACTION] Shop EntryId {entryId} not found.");
                    }
                    break;
                }

                case "ShopProceed":
                {
                    var shop = NonCombatScanner.ShopManager.CurrentShopRoom;
                    if (shop == null || !Godot.GodotObject.IsInstanceValid(shop)) return;

                    void ClickShopProceed()
                    {
                        if (!Godot.GodotObject.IsInstanceValid(shop)) return;
                        if (shop.ProceedButton != null && Godot.GodotObject.IsInstanceValid(shop.ProceedButton) && shop.ProceedButton.IsEnabled)
                        {
                            shop.ProceedButton.ForceClick();
                            Log.Info("[NON-COMBAT ACTION] Proceeded from shop.");
                        }
                        else
                        {
                            shop.GetType().GetMethod("OnProceedButtonReleased", flags)?.Invoke(shop, new object?[] { null });
                            Log.Info("[NON-COMBAT ACTION] Proceeded from shop via OnProceedButtonReleased fallback.");
                        }
                    }

                    if (shop.Inventory != null && Godot.GodotObject.IsInstanceValid(shop.Inventory) && shop.Inventory.IsOpen)
                    {
                        shop.Inventory.Close();
                        Log.Info("[NON-COMBAT ACTION] Closed shop inventory before proceeding.");
                        Task.Run(async () =>
                        {
                            await Task.Delay(MainFile.ScaledDelay(450, 90));
                            Godot.Callable.From(ClickShopProceed).CallDeferred();
                        });
                    }
                    else
                    {
                        ClickShopProceed();
                    }
                    break;
                }

                case "OpenChest":
                {
                    var room = NonCombatScanner.CurrentTreasureRoom;
                    if (room == null || !Godot.GodotObject.IsInstanceValid(room)) return;
                    var chestBtn = room.GetType().GetField("_chestButton", flags)?.GetValue(room) as NClickableControl;
                    if (chestBtn != null && Godot.GodotObject.IsInstanceValid(chestBtn))
                    {
                        chestBtn.ForceClick();
                        Log.Info("[NON-COMBAT ACTION] Opened treasure chest.");
                    }
                    else
                    {
                        room.GetType().GetMethod("OpenChest", flags)?.Invoke(room, null);
                        Log.Info("[NON-COMBAT ACTION] Opened treasure chest via OpenChest().");
                    }
                    break;
                }

                case "ProceedTreasure":
                {
                    var room = NonCombatScanner.CurrentTreasureRoom;
                    if (room == null || !Godot.GodotObject.IsInstanceValid(room)) return;
                    if (room.ProceedButton != null && Godot.GodotObject.IsInstanceValid(room.ProceedButton))
                    {
                        room.ProceedButton.ForceClick();
                        Log.Info("[NON-COMBAT ACTION] Proceeded from treasure room.");
                    }
                    break;
                }

                case "PickTreasureRelic":
                {
                    int idx = root.TryGetProperty("Index", out var idxEl) ? idxEl.GetInt32() : 0;
                    var col = NonCombatScanner.CurrentTreasureRelicCollection;
                    if (col == null || !Godot.GodotObject.IsInstanceValid(col))
                    {
                        Log.Warn("[NON-COMBAT ACTION] CurrentTreasureRelicCollection is null/invalid.");
                        return;
                    }
                    var holders = col.GetType().GetField("_holdersInUse", flags)?.GetValue(col) as List<NTreasureRoomRelicHolder>;
                    if (holders == null || holders.Count == 0)
                    {
                        Log.Warn("[NON-COMBAT ACTION] PickTreasureRelic: _holdersInUse is empty.");
                        return;
                    }
                    if (idx < 0 || idx >= holders.Count)
                    {
                        Log.Warn($"[NON-COMBAT ACTION] PickTreasureRelic: index {idx} out of range (count={holders.Count}).");
                        return;
                    }
                    var holder = holders[idx];
                    col.GetType().GetField("_noSelectionTimeMsec", flags)?.SetValue(col, 0UL);

                    var pickMethod = col.GetType().GetMethod("PickRelic", flags);
                    if (pickMethod != null)
                    {
                        pickMethod.Invoke(col, new object[] { holder });
                        Log.Info($"[NON-COMBAT ACTION] Picked treasure relic [{idx}] via PickRelic.");
                    }
                    else if (Godot.GodotObject.IsInstanceValid(holder))
                    {
                        holder.ForceClick();
                        Log.Info($"[NON-COMBAT ACTION] Picked treasure relic [{idx}] via ForceClick fallback.");
                    }

                    NonCombatScanner.CurrentTreasureRelicCollection = null;
                    var treasureRoom = NonCombatScanner.CurrentTreasureRoom;
                    if (treasureRoom != null && Godot.GodotObject.IsInstanceValid(treasureRoom))
                    {
                        Task.Run(async () =>
                        {
                            await Task.Delay(MainFile.ScaledDelay(600, 90));
                            Godot.Callable.From(() => NonCombatScanner.RescanTreasureRoom(treasureRoom)).CallDeferred();
                        });
                    }
                    break;
                }

                case "ClickProceed":
                {
                    var btn = NonCombatScanner.CurrentGenericProceedButton;
                    if (btn != null && Godot.GodotObject.IsInstanceValid(btn) && btn.Visible && btn.IsEnabled)
                    {
                        btn.ForceClick();
                        NonCombatScanner.CurrentGenericProceedButton = null;
                        Log.Info("[NON-COMBAT ACTION] Clicked generic ProceedButton.");
                    }
                    else
                    {
                        Log.Warn("[NON-COMBAT ACTION] ClickProceed: CurrentGenericProceedButton is null/invalid/disabled.");
                    }
                    break;
                }

                case "GameOverContinue":
                {
                    var screen = NonCombatScanner.CurrentGameOverScreen;
                    if (screen == null || !Godot.GodotObject.IsInstanceValid(screen))
                    {
                        Log.Warn("[NON-COMBAT ACTION] CurrentGameOverScreen is null/invalid.");
                        return;
                    }
                    var mainMenuBtn = screen.GetType().GetField("_mainMenuButton", flags)?.GetValue(screen) as NClickableControl;
                    if (mainMenuBtn != null && Godot.GodotObject.IsInstanceValid(mainMenuBtn) && mainMenuBtn.Visible && mainMenuBtn.IsEnabled)
                    {
                        screen.GetType().GetMethod("ReturnToMainMenu", flags)?.Invoke(screen, null);
                        NonCombatScanner.CurrentGameOverScreen = null;
                        Log.Info("[NON-COMBAT ACTION] Invoked ReturnToMainMenu() on GameOverScreen.");
                        break;
                    }

                    var continueBtn = screen.GetType().GetField("_continueButton", flags)?.GetValue(screen) as NGameOverContinueButton;
                    if (continueBtn != null && Godot.GodotObject.IsInstanceValid(continueBtn) && continueBtn.Visible && continueBtn.IsEnabled)
                    {
                        continueBtn.ForceClick();
                        Log.Info("[NON-COMBAT ACTION] Clicked _continueButton on GameOverScreen.");
                    }
                    else
                    {
                        screen.GetType().GetMethod("OpenSummaryScreen", flags)?.Invoke(screen, new object?[] { null });
                        Log.Info("[NON-COMBAT ACTION] Invoked OpenSummaryScreen(null) fallback on GameOverScreen.");
                    }

                    Task.Run(async () =>
                    {
                        for (int attempt = 0; attempt < 20; attempt++)
                        {
                            await Task.Delay(MainFile.ScaledDelay(600, 90));
                            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                            Godot.Callable.From(() =>
                            {
                                bool done = false;
                                try
                                {
                                    if (!Godot.GodotObject.IsInstanceValid(screen))
                                    {
                                        if (ReferenceEquals(NonCombatScanner.CurrentGameOverScreen, screen))
                                        {
                                            NonCombatScanner.CurrentGameOverScreen = null;
                                        }
                                        done = true;
                                        return;
                                    }

                                    var mmBtn = screen.GetType().GetField("_mainMenuButton", flags)?.GetValue(screen) as NClickableControl;
                                    bool mmReady = mmBtn != null && Godot.GodotObject.IsInstanceValid(mmBtn) && mmBtn.Visible && mmBtn.IsEnabled;
                                    bool isAnimating = screen.GetType().GetField("_isAnimatingSummary", flags)?.GetValue(screen) as bool? ?? false;

                                    if (mmReady || (attempt >= 4 && !isAnimating))
                                    {
                                        screen.GetType().GetMethod("ReturnToMainMenu", flags)?.Invoke(screen, null);
                                        if (ReferenceEquals(NonCombatScanner.CurrentGameOverScreen, screen))
                                        {
                                            NonCombatScanner.CurrentGameOverScreen = null;
                                        }
                                        Log.Info($"[NON-COMBAT ACTION] GameOver poll invoked ReturnToMainMenu() (attempt={attempt}, mmReady={mmReady}, isAnimating={isAnimating}).");
                                        done = true;
                                    }
                                }
                                catch (Exception ex)
                                {
                                    Log.Warn($"[NON-COMBAT ACTION] GameOver poll error: {ex.Message}");
                                    done = true;
                                }
                                finally
                                {
                                    tcs.TrySetResult(done);
                                }
                            }).CallDeferred();

                            if (await tcs.Task) return;
                        }
                    });
                    break;
                }

                case "MainMenuContinue":
                {
                    var menu = NonCombatScanner.CurrentMainMenu;
                    if (menu == null || !Godot.GodotObject.IsInstanceValid(menu))
                    {
                        Log.Warn("[NON-COMBAT ACTION] CurrentMainMenu is null/invalid.");
                        return;
                    }
                    ClickFieldOrInvokeFallback(menu, "_continueButton", "OnContinueButtonPressed", flags, "MainMenu");
                    break;
                }

                case "MainMenuStartRun":
                {
                    var menu = NonCombatScanner.CurrentMainMenu;
                    if (menu == null || !Godot.GodotObject.IsInstanceValid(menu))
                    {
                        Log.Warn("[NON-COMBAT ACTION] CurrentMainMenu is null/invalid.");
                        return;
                    }
                    ClickFieldOrInvokeFallback(menu, "_singleplayerButton", "SingleplayerButtonPressed", flags, "MainMenu");
                    break;
                }

                case "SelectStandardMode":
                {
                    var sp = NonCombatScanner.CurrentSingleplayerSubmenu;
                    if (sp == null || !Godot.GodotObject.IsInstanceValid(sp))
                    {
                        Log.Warn("[NON-COMBAT ACTION] CurrentSingleplayerSubmenu is null/invalid.");
                        return;
                    }
                    ClickFieldOrInvokeFallback(sp, "_standardButton", "OpenCharacterSelect", flags, "SingleplayerSubmenu");
                    break;
                }

                case "EmbarkRun":
                {
                    string targetChar = "IRONCLAD";
                    if (root.TryGetProperty("Character", out var charEl) && charEl.ValueKind == JsonValueKind.String)
                    {
                        string? val = charEl.GetString();
                        if (!string.IsNullOrWhiteSpace(val)) targetChar = val.Trim();
                    }

                    int targetAscension = 0;
                    if (root.TryGetProperty("Ascension", out var ascProp) && ascProp.ValueKind == JsonValueKind.Number && ascProp.TryGetInt32(out int parsedAsc))
                    {
                        targetAscension = parsedAsc;
                    }

                    var cs = NonCombatScanner.CurrentCharacterSelectScreen;
                    if (cs == null || !Godot.GodotObject.IsInstanceValid(cs))
                    {
                        Log.Warn("[NON-COMBAT ACTION] CurrentCharacterSelectScreen is null/invalid.");
                        return;
                    }

                    var container = cs.GetType().GetField("_charButtonContainer", flags)?.GetValue(cs) as Godot.Control;
                    var unlockedButtons = new List<NCharacterSelectButton>();
                    if (container != null && Godot.GodotObject.IsInstanceValid(container))
                    {
                        foreach (var child in container.GetChildren())
                        {
                            if (child is NCharacterSelectButton charBtn && Godot.GodotObject.IsInstanceValid(charBtn) && !charBtn.IsLocked && !charBtn.IsRandom)
                            {
                                unlockedButtons.Add(charBtn);
                            }
                        }
                    }

                    var chosenBtn = unlockedButtons.FirstOrDefault(b => string.Equals(b.Character?.Id.Entry, targetChar, StringComparison.OrdinalIgnoreCase))
                                 ?? unlockedButtons.FirstOrDefault();
                    if (chosenBtn != null && !chosenBtn.IsSelected)
                    {
                        cs.GetType().GetMethod("SelectCharacter", flags)?.Invoke(cs, new object[] { chosenBtn });
                        Log.Info($"[NON-COMBAT ACTION] Selected character {chosenBtn.Character?.Id.Entry ?? "unknown"}.");
                    }
                    SetCharacterSelectAscension(cs, targetAscension, flags);

                    Task.Run(async () =>
                    {
                        await Task.Delay(MainFile.ScaledDelay(250, 90));
                        Godot.Callable.From(() =>
                        {
                            if (!Godot.GodotObject.IsInstanceValid(cs)) return;
                            SetCharacterSelectAscension(cs, targetAscension, flags);
                            ClickFieldOrInvokeFallback(cs, "_embarkButton", "OnEmbarkPressed", flags, "CharacterSelectScreen");
                        }).CallDeferred();

                        await Task.Delay(MainFile.ScaledDelay(400, 90));
                        Godot.Callable.From(() =>
                        {
                            var modalContainer = NModalContainer.Instance;
                            if (modalContainer == null || !Godot.GodotObject.IsInstanceValid(modalContainer)) return;
                            if (modalContainer.OpenModal is NAcceptTutorialsFtue ftue && Godot.GodotObject.IsInstanceValid(ftue))
                            {
                                var popup = ftue.GetType().GetField("_verticalPopup", flags)?.GetValue(ftue) as NVerticalPopup;
                                var yesBtn = popup?.YesButton as NClickableControl;
                                var noBtn = popup?.NoButton as NClickableControl;
                                if (yesBtn != null && Godot.GodotObject.IsInstanceValid(yesBtn) && yesBtn.Visible && yesBtn.IsEnabled)
                                {
                                    yesBtn.ForceClick();
                                    Log.Info("[NON-COMBAT ACTION] Clicked YesButton on NAcceptTutorialsFtue.");
                                }
                                else if (noBtn != null && Godot.GodotObject.IsInstanceValid(noBtn) && noBtn.Visible && noBtn.IsEnabled)
                                {
                                    noBtn.ForceClick();
                                    Log.Info("[NON-COMBAT ACTION] Clicked NoButton on NAcceptTutorialsFtue.");
                                }
                                else
                                {
                                    var yesMethod = ftue.GetType().GetMethod("YesTutorials", flags);
                                    if (yesMethod != null)
                                    {
                                        yesMethod.Invoke(ftue, new object?[] { null });
                                        Log.Info("[NON-COMBAT ACTION] Invoked YesTutorials fallback on NAcceptTutorialsFtue.");
                                    }
                                    else
                                    {
                                        modalContainer.Clear();
                                        Log.Info("[NON-COMBAT ACTION] Cleared NAcceptTutorialsFtue modal.");
                                    }
                                }
                            }
                        }).CallDeferred();
                    });
                    break;
                }

                default:
                    Log.Warn($"[NON-COMBAT ACTION] Unknown command: {actionType}");
                    break;
            }
        }
        catch (Exception ex)
        {
            Log.Error($"[NON-COMBAT ACTION ERROR]: {ex.Message}");
        }
    }

    private static void SetCharacterSelectAscension(NCharacterSelectScreen screen, int level, BindingFlags flags)
    {
        if (screen == null || !Godot.GodotObject.IsInstanceValid(screen)) return;

        var ascPanel = screen.GetType().GetField("_ascensionPanel", flags)?.GetValue(screen);
        if (ascPanel != null && (!(ascPanel is Godot.GodotObject gObj) || Godot.GodotObject.IsInstanceValid(gObj)))
        {
            ascPanel.GetType().GetMethod("SetAscensionLevel", flags)?.Invoke(ascPanel, new object[] { level });
        }

        object? lobby = (object?)screen.Lobby ?? screen.GetType().GetField("_lobby", flags)?.GetValue(screen);
        if (lobby != null)
        {
            lobby.GetType().GetMethod("SyncAscensionChange", flags)?.Invoke(lobby, new object[] { level });
        }

        Log.Info($"[NON-COMBAT ACTION] Set ascension to {level}.");
    }

    private static void ClickFieldOrInvokeFallback(object target, string fieldName, string fallbackMethod, BindingFlags flags, string label)
    {
        var btn = target.GetType().GetField(fieldName, flags)?.GetValue(target) as NClickableControl;
        if (btn != null && Godot.GodotObject.IsInstanceValid(btn) && btn.Visible && btn.IsEnabled)
        {
            btn.ForceClick();
            Log.Info($"[NON-COMBAT ACTION] Clicked {fieldName} on {label}.");
        }
        else
        {
            target.GetType().GetMethod(fallbackMethod, flags)?.Invoke(target, new object?[] { null });
            Log.Info($"[NON-COMBAT ACTION] Invoked {fallbackMethod} fallback on {label}.");
        }
    }

    private static bool TryClickFirstButton(Godot.Control screen, BindingFlags flags, params string[] buttonNames)
    {
        foreach (var btnName in buttonNames)
        {
            var btn = screen.GetType().GetField(btnName, flags)?.GetValue(screen) as NClickableControl;
            if (btn != null && Godot.GodotObject.IsInstanceValid(btn) && btn.Visible && btn.IsEnabled)
            {
                btn.ForceClick();
                Log.Info($"[NON-COMBAT ACTION] Confirmed deck selection via {btnName}.");
                return true;
            }
        }
        return false;
    }

    private static void FinishDeckSelect()
    {
        NonCombatScanner.CurrentDeckSelectScreen = null;
        var shopRoom = NonCombatScanner.ShopManager.CurrentShopRoom;
        if (shopRoom != null && Godot.GodotObject.IsInstanceValid(shopRoom) && shopRoom.Inventory?.IsOpen == true)
        {
            NonCombatScanner.ShopManager.ScheduleShopScan(shopRoom, "SHOP_UPDATE", 600);
        }
        var restRoom = NonCombatScanner.CurrentRestRoom;
        if (restRoom != null && Godot.GodotObject.IsInstanceValid(restRoom) && restRoom.Visible)
        {
            NonCombatScanner.ScheduleOverlayFreeAction(restRoom, () =>
            {
                if (restRoom.Visible) NonCombatScanner.RescanRestRoom(restRoom);
            }, 450, 6);
        }
    }
}

public static class NonCombatScanner
{
    public static NEventRoom? CurrentEventRoom = null;
    public static NMapScreen? CurrentMapScreen = null;
    public static NCardRewardSelectionScreen? CurrentCardRewardScreen = null;
    public static NChooseACardSelectionScreen? CurrentChooseCardScreen = null;
    public static NChooseABundleSelectionScreen? CurrentBundleSelectScreen = null;
    public static NRestSiteRoom? CurrentRestRoom = null;
    public static NTreasureRoom? CurrentTreasureRoom = null;
    public static NTreasureRoomRelicCollection? CurrentTreasureRelicCollection = null;
    public static Godot.Control? CurrentDeckSelectScreen = null;
    public static NPlayerHand? CurrentHandSelect = null;
    public static List<CardModel> CurrentHandSelectCards = new();
    public static NGameOverScreen? CurrentGameOverScreen = null;
    public static NMainMenu? CurrentMainMenu = null;
    public static NSingleplayerSubmenu? CurrentSingleplayerSubmenu = null;
    public static NCharacterSelectScreen? CurrentCharacterSelectScreen = null;
    public static NProceedButton? CurrentGenericProceedButton = null;
    private static long _lastMainMenuEmitMs = 0;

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
                    await Task.Delay(MainFile.ScaledDelay(450, 90));
                    Godot.Callable.From(() => NonCombatActionExecutor.Execute(aiResponse)).CallDeferred();
                }
            }
            else
            {
                Log.Info($"[WARNING - AI SERVER ERROR]: {response.StatusCode}");
            }
        }
        catch (Exception ex)
        {
            Log.Info($"[ERROR - AI NETWORK]: Could not connect. Is the AI running? ({ex.Message})");
        }
    }

    public static Dictionary<string, object> ReadProceedButtonPublic(object roomInstance) => ReadProceedButton(roomInstance);

    private static Dictionary<string, object> ReadProceedButton(object roomInstance)
    {
        var result = new Dictionary<string, object>
        {
            { "Exists", false },
            { "Visible", false },
            { "Disabled", false }
        };

        if (roomInstance == null) return result;

        try
        {
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
            var btnObj = roomInstance.GetType().GetProperty("ProceedButton", flags)?.GetValue(roomInstance) ??
                         roomInstance.GetType().GetField("ProceedButton", flags)?.GetValue(roomInstance) ??
                         roomInstance.GetType().GetField("_proceedButton", flags)?.GetValue(roomInstance);
            if (btnObj == null) return result;

            bool isEnabled = btnObj.GetType().GetProperty("IsEnabled", flags)?.GetValue(btnObj) as bool? ?? true;
            bool visible = btnObj.GetType().GetProperty("Visible", flags)?.GetValue(btnObj) as bool? ?? true;

            result["Exists"] = true;
            result["Visible"] = visible;
            result["Disabled"] = !isEnabled;
        }
        catch
        {
            result["Error"] = true;
        }

        return result;
    }

    public static void ScheduleOverlayFreeAction(Godot.GodotObject target, Action action, int delayMs = 350, int maxAttempts = 6)
    {
        if (target == null || !Godot.GodotObject.IsInstanceValid(target)) return;
        Task.Run(async () =>
        {
            for (int attempt = 0; attempt < maxAttempts; attempt++)
            {
                await Task.Delay(MainFile.ScaledDelay(delayMs, 90));
                var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                Godot.Callable.From(() =>
                {
                    bool done = false;
                    try
                    {
                        if (!Godot.GodotObject.IsInstanceValid(target))
                        {
                            done = true;
                            return;
                        }
                        if ((NOverlayStack.Instance?.ScreenCount ?? 0) > 0)
                        {
                            done = false;
                            return;
                        }
                        action();
                        done = true;
                    }
                    finally
                    {
                        tcs.TrySetResult(done);
                    }
                }).CallDeferred();

                if (await tcs.Task) return;
            }
        });
    }

    public static void EmitProceedPrompt(NProceedButton btn)
    {
        if (btn == null || !Godot.GodotObject.IsInstanceValid(btn) || !btn.Visible || !btn.IsEnabled) return;
        CurrentGenericProceedButton = btn;
        var payload = new
        {
            Trigger = "ProceedPrompt",
            ProceedButton = new
            {
                Exists = true,
                Visible = true,
                Disabled = false
            }
        };
        string jsonOutput = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
        Task.Run(() => SendDataToAI(jsonOutput));
    }

    public static void RescanTreasureRoom(NTreasureRoom room)
    {
        if (room == null || !Godot.GodotObject.IsInstanceValid(room)) return;
        CurrentTreasureRoom = room;
        var treasureData = new
        {
            Trigger = "Treasure_Update",
            RoomType = "Treasure",
            ProceedButton = ReadProceedButton(room)
        };
        string jsonOutput = JsonSerializer.Serialize(treasureData, new JsonSerializerOptions { WriteIndented = true });
        Task.Run(() => SendDataToAI(jsonOutput));
    }

    public static void RescanRestRoom(NRestSiteRoom room)
    {
        if (room == null || !Godot.GodotObject.IsInstanceValid(room) || room.Options == null) return;
        CurrentRestRoom = room;
        var options = room.Options.Select((opt, index) => new
        {
            CampfireIndex = index,
            InstanceId = opt.GetHashCode().ToString(),
            Type = opt.GetType().Name,
            IsEnabled = opt.IsEnabled
        }).ToList();

        var campfireData = new
        {
            Trigger = "Campfire",
            RoomType = "Campfire",
            Status = ReadPlayerAndRoomStatus(room),
            ProceedButton = ReadProceedButton(room),
            AvailableOptions = options
        };

        string jsonOutput = JsonSerializer.Serialize(campfireData, new JsonSerializerOptions { WriteIndented = true });
        Task.Run(() => SendDataToAI(jsonOutput));
    }

    // --- 1. CAMPFIRE SCANNER ---
    [HarmonyPatch(typeof(NRestSiteRoom), "_Ready")]
    public static class CampfireScanner
    {
        public static void Postfix(NRestSiteRoom __instance)
        {
            if (__instance == null || __instance.Options == null) return;
            CurrentRestRoom = __instance;
            Task.Run(async () =>
            {
                await Task.Delay(MainFile.ScaledDelay(250, 90));
                Godot.Callable.From(() => RescanRestRoom(__instance)).CallDeferred();
            });
        }
    }

    // --- 2. SHOP SCANNER ---
    public static class ShopManager
    {
        public static NMerchantRoom? CurrentShopRoom = null;
        public static bool HasOpenedInventoryThisVisit = false;
        public static readonly Dictionary<int, NMerchantSlot> SlotByEntryId = new Dictionary<int, NMerchantSlot>();
        private static int _shopScanSeq = 0;

        public static void ScheduleShopScan(NMerchantRoom? shop, string trigger, int delayMs = 450)
        {
            int seq = Interlocked.Increment(ref _shopScanSeq);
            Task.Run(async () =>
            {
                await Task.Delay(MainFile.ScaledDelay(delayMs, 90));
                if (seq != _shopScanSeq) return;
                Godot.Callable.From(() =>
                {
                    if (seq != _shopScanSeq) return;
                    if (shop == null || !Godot.GodotObject.IsInstanceValid(shop)) return;
                    if (shop.Inventory == null || !Godot.GodotObject.IsInstanceValid(shop.Inventory) || !shop.Inventory.IsOpen) return;
                    if ((NOverlayStack.Instance?.ScreenCount ?? 0) != 0) return;
                    ExecuteShopScan(shop, trigger);
                }).CallDeferred();
            });
        }

        [HarmonyPatch(typeof(NMerchantRoom), "AfterRoomIsLoaded")]
        public static class ShopScannerInitial
        {
            public static void Postfix(NMerchantRoom __instance)
            {
                CurrentShopRoom = __instance;
                HasOpenedInventoryThisVisit = false;
                ExecuteShopScan(__instance, "SHOP_INITIAL");
            }
        }

        [HarmonyPatch(typeof(MerchantEntry), "InvokePurchaseCompleted")]
        public static class ShopScannerUpdate
        {
            public static void Postfix()
            {
                if (CurrentShopRoom != null && Godot.GodotObject.IsInstanceValid(CurrentShopRoom))
                {
                    ExecuteShopScan(CurrentShopRoom, "SHOP_UPDATE");
                }
            }
        }

        [HarmonyPatch(typeof(NMerchantInventory), "OnPurchaseCompleted")]
        public static class ShopInventoryPurchaseCompletedPatch
        {
            public static void Postfix()
            {
                ScheduleShopScan(CurrentShopRoom, "SHOP_UPDATE", 450);
            }
        }

        public static void ExecuteShopScan(NMerchantRoom __instance, string trigger)
        {
            if (__instance == null || !Godot.GodotObject.IsInstanceValid(__instance)) return;

            SlotByEntryId.Clear();
            var inventoryDetails = new Dictionary<string, object>();

            bool isInvOpen = __instance.Inventory?.IsOpen ?? false;
            if (isInvOpen)
            {
                HasOpenedInventoryThisVisit = true;
            }
            if (__instance.Inventory != null && Godot.GodotObject.IsInstanceValid(__instance.Inventory))
            {
                foreach (var slot in __instance.Inventory.GetAllSlots())
                {
                    if (slot?.Entry != null)
                    {
                        SlotByEntryId[slot.Entry.GetHashCode()] = slot;
                    }
                }
            }

            var coreInventory = __instance.Inventory?.Inventory;
            if (coreInventory != null)
            {
                ScanShopLists(coreInventory, inventoryDetails);

                if (coreInventory.CardRemovalEntry != null)
                {
                    inventoryDetails["CardRemovalEntry"] = ExtractShopItem(coreInventory.CardRemovalEntry);
                }
            }

            if (inventoryDetails.Count == 0 && __instance.Inventory != null && Godot.GodotObject.IsInstanceValid(__instance.Inventory))
            {
                var fallbackSlots = new List<object>();
                foreach (var slot in __instance.Inventory.GetAllSlots())
                {
                    if (slot?.Entry != null)
                    {
                        fallbackSlots.Add(ExtractShopItem(slot.Entry));
                    }
                }
                if (fallbackSlots.Count > 0)
                {
                    inventoryDetails["AllSlots"] = fallbackSlots;
                }
            }

            Log.Info($"[SHOP] Scanned {trigger}: isOpen={isInvOpen}, slots={SlotByEntryId.Count}, groups={inventoryDetails.Count}");

            var shopData = new
            {
                Trigger = trigger,
                RoomType = "Shop",
                IsInventoryOpen = isInvOpen,
                Status = ReadPlayerAndRoomStatus(__instance),
                ProceedButton = ReadProceedButton(__instance),
                Offerings = inventoryDetails
            };

            string jsonOutput = JsonSerializer.Serialize(shopData, new JsonSerializerOptions { WriteIndented = true });
            Task.Run(() => SendDataToAI(jsonOutput));
        }

        private static void ScanShopLists(object obj, Dictionary<string, object> target)
        {
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            foreach (var prop in obj.GetType().GetProperties(flags))
            {
                try
                {
                    if (prop.Name == "AllEntries" || prop.Name == "CardEntries") continue;
                    if (prop.Name.Contains("Entries") && prop.GetIndexParameters().Length == 0)
                    {
                        ProcessShopList(prop.Name, prop.GetValue(obj), target);
                    }
                }
                catch { }
            }
        }

        private static void ProcessShopList(string name, object? val, Dictionary<string, object> target)
        {
            if (val is System.Collections.IEnumerable list && !(val is string))
            {
                var itemList = new List<object>();
                int index = 0;
                foreach (var item in list)
                {
                    if (item == null) continue;
                    if (ExtractShopItem(item) is Dictionary<string, object> details)
                    {
                        details["ShopIndex"] = index;
                        itemList.Add(details);
                    }
                    index++;
                }
                if (itemList.Count > 0) target[name] = itemList;
            }
        }

        private static object ExtractShopItem(object item)
        {
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
            var details = new Dictionary<string, object>();
            details["RawType"] = item.GetType().Name;
            details["EntryId"] = item.GetHashCode();

            if (item.GetType().Name.Contains("Removal"))
            {
                details["Id"] = "Service_CardRemoval";
            }
            else
            {
                object? model = null;
                var creationResultProp = item.GetType().GetProperty("CreationResult", flags);
                if (creationResultProp != null) model = creationResultProp.GetValue(item);

                if (model == null)
                {
                    string[] targetNames = { "Card", "_card", "card", "Relic", "_relic", "relic", "Potion", "_potion", "potion", "Model", "_model" };
                    foreach (var name in targetNames)
                    {
                        var prop = item.GetType().GetProperty(name, flags);
                        if (prop != null) { model = prop.GetValue(item); if (model != null) break; }
                    }
                    if (model == null)
                    {
                        foreach (var name in targetNames)
                        {
                            var field = item.GetType().GetField(name, flags);
                            if (field != null) { model = field.GetValue(item); if (model != null) break; }
                        }
                    }
                }

                if (model != null && model.GetType().Name.Contains("CreationResult"))
                {
                    object? realCard = model.GetType().GetProperty("Card", flags)?.GetValue(model) ??
                                       model.GetType().GetProperty("Model", flags)?.GetValue(model) ??
                                       model.GetType().GetField("_card", flags)?.GetValue(model) ??
                                       model.GetType().GetField("card", flags)?.GetValue(model);
                    if (realCard != null) model = realCard;
                }

                if (model != null)
                {
                    details["ModelType"] = model.GetType().Name;
                    object? idVal = model.GetType().GetProperty("Id", flags)?.GetValue(model) ??
                                    model.GetType().GetField("Id", flags)?.GetValue(model) ??
                                    model.GetType().GetField("_id", flags)?.GetValue(model);
                    if (idVal != null)
                    {
                        details["Id"] = idVal.GetType().GetProperty("Entry", flags)?.GetValue(idVal)?.ToString() ?? idVal.ToString() ?? "";
                    }
                    else
                    {
                        details["Id"] = model.GetType().GetProperty("Name", flags)?.GetValue(model)?.ToString() ?? model.GetType().Name;
                    }

                    if (model is CardModel cm)
                    {
                        details["Cost"] = cm.EnergyCost.CostsX ? "X" : cm.EnergyCost.GetResolved().ToString();
                        details["Type"] = cm.Type.ToString();
                        details["Rarity"] = cm.Rarity.ToString();
                        try { details["Damage"] = cm.DynamicVars?.Damage.IntValue ?? 0; } catch { }
                        try { details["Block"] = cm.DynamicVars?.Block.IntValue ?? 0; } catch { }
                    }
                }
            }

            if (item is MerchantEntry me)
            {
                details["Price"] = me.Cost;
                details["IsSold"] = !me.IsStocked;
            }
            else
            {
                var costProp = item.GetType().GetProperty("Cost", flags) ?? item.GetType().GetProperty("Price", flags);
                if (costProp != null) details["Price"] = costProp.GetValue(item) ?? 0;
                var stockedProp = item.GetType().GetProperty("IsStocked", flags);
                if (stockedProp != null) details["IsSold"] = !(bool)(stockedProp.GetValue(item) ?? true);
            }

            return details;
        }
    }

    // --- 3. EVENT SCANNER ---
    [HarmonyPatch(typeof(NEventRoom), "SetOptions")]
    public static class EventScanner
    {
        public static void Postfix(NEventRoom __instance, EventModel eventModel, object ____connectedOptions)
        {
            if (__instance == null || eventModel == null) return;
            CurrentEventRoom = __instance;

            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
            Player? roomPlayer = eventModel.Owner;
            if (roomPlayer == null)
            {
                roomPlayer = (__instance.GetType().GetField("_runState", flags)?.GetValue(__instance) as IRunState)?.Players?.FirstOrDefault();
            }

            var optionsList = ____connectedOptions as System.Collections.IEnumerable;
            var opts = new List<object>();
            if (optionsList != null)
            {
                int idx = 0;
                foreach (var opt in optionsList)
                {
                    if (opt == null) continue;
                    opts.Add(ReadOption(opt, idx, roomPlayer));
                    idx++;
                }
            }

            if (opts.Count == 0) return;

            var eventData = new
            {
                Trigger = "Event",
                RoomType = "Event",
                EventId = eventModel.Id.Entry,
                Status = ReadPlayerAndRoomStatus(__instance),
                Options = opts
            };

            string jsonOutput = JsonSerializer.Serialize(eventData, new JsonSerializerOptions { WriteIndented = true });
            Task.Run(() => SendDataToAI(jsonOutput));
        }

        private static string ReadLocString(LocString? loc)
        {
            if (loc == null) return "";
            try
            {
                string formatted = loc.GetFormattedText();
                if (!string.IsNullOrEmpty(formatted)) return formatted;
            }
            catch { }
            try
            {
                string raw = loc.GetRawText();
                if (!string.IsNullOrEmpty(raw)) return raw;
            }
            catch { }
            return loc.LocEntryKey ?? "";
        }

        private static bool EvaluateWillKillPlayer(EventOption eo, Player? roomPlayer)
        {
            if (eo.WillKillPlayer == null || roomPlayer == null) return false;
            try
            {
                return eo.WillKillPlayer(roomPlayer);
            }
            catch
            {
                return false;
            }
        }

        private static object ReadOption(object optionObj, int index, Player? roomPlayer)
        {
            try
            {
                var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
                if (optionObj is NEventOptionButton eb && eb.Option != null)
                {
                    var opt = eb.Option;
                    int ebIdx = eb.GetType().GetProperty("Index", flags)?.GetValue(eb) as int? ?? index;
                    bool willKill;
                    try
                    {
                        willKill = eb.GetType().GetMethod("WillKillPlayer", flags)?.Invoke(eb, null) as bool? ?? EvaluateWillKillPlayer(opt, roomPlayer);
                    }
                    catch
                    {
                        willKill = EvaluateWillKillPlayer(opt, roomPlayer);
                    }
                    return new
                    {
                        Index = ebIdx,
                        InstanceId = eb.GetHashCode().ToString(),
                        Key = opt.TextKey ?? "No Key",
                        Title = ReadLocString(opt.Title),
                        Description = ReadLocString(opt.Description),
                        IsLocked = opt.IsLocked || !eb.IsEnabled,
                        WillKillPlayer = willKill,
                        IsProceed = opt.IsProceed
                    };
                }
                if (optionObj is EventOption eo)
                {
                    return new
                    {
                        Index = index,
                        InstanceId = eo.GetHashCode().ToString(),
                        Key = eo.TextKey ?? "No Key",
                        Title = ReadLocString(eo.Title),
                        Description = ReadLocString(eo.Description),
                        IsLocked = eo.IsLocked,
                        WillKillPlayer = EvaluateWillKillPlayer(eo, roomPlayer),
                        IsProceed = eo.IsProceed
                    };
                }
            }
            catch { }
            return new { Index = index, Key = "Unknown" };
        }
    }

    // --- 4. TREASURE ROOM SCANNER ---
    [HarmonyPatch(typeof(NTreasureRoom), "_Ready")]
    public static class TreasureRoomScanner
    {
        public static void Postfix(NTreasureRoom __instance)
        {
            if (__instance == null) return;
            CurrentTreasureRoom = __instance;

            var treasureData = new
            {
                Trigger = "Treasure_Initial",
                RoomType = "Treasure",
                Status = ReadPlayerAndRoomStatus(__instance),
                ProceedButton = ReadProceedButton(__instance),
                Info = "Treasure room entered - Chest can be opened."
            };

            string jsonOutput = JsonSerializer.Serialize(treasureData, new JsonSerializerOptions { WriteIndented = true });
            Task.Run(() => SendDataToAI(jsonOutput));
        }
    }

    // --- 5. TREASURE ROOM UPDATE SCANNER ---
    [HarmonyPatch(typeof(NTreasureRoom), "OnChestButtonReleased")]
    public static class TreasureRoomUpdateScanner
    {
        public static void Postfix(NTreasureRoom __instance)
        {
            if (__instance == null) return;
            CurrentTreasureRoom = __instance;

            Task.Run(async () =>
            {
                await Task.Delay(MainFile.ScaledDelay(500, 90));
                Godot.Callable.From(() =>
                {
                    if (!Godot.GodotObject.IsInstanceValid(__instance)) return;
                    var treasureData = new
                    {
                        Trigger = "Treasure_Update",
                        RoomType = "Treasure",
                        ProceedButton = ReadProceedButton(__instance),
                        Action = "ChestOpened",
                        Info = "The chest was clicked and loot should now be available."
                    };
                    string jsonOutput = JsonSerializer.Serialize(treasureData, new JsonSerializerOptions { WriteIndented = true });
                    Task.Run(() => SendDataToAI(jsonOutput));
                }).CallDeferred();
            });
        }
    }

    // --- 6. MAP SCREEN SCANNER ---
    public static class MapScreenScanner
    {
        private static string _lastMapSig = "";

        [HarmonyPatch(typeof(NMapScreen), "Open")]
        public static class MapOpenPatch
        {
            public static void Postfix(NMapScreen __instance)
            {
                _lastMapSig = "";
                EmitMapScreen(__instance);
                Task.Run(async () =>
                {
                    await Task.Delay(MainFile.ScaledDelay(350, 90));
                    Godot.Callable.From(() => EmitMapScreen(__instance)).CallDeferred();
                });
            }
        }

        [HarmonyPatch(typeof(NMapScreen), "SetTravelEnabled")]
        public static class MapTravelPatch
        {
            public static void Postfix(NMapScreen __instance)
            {
                EmitMapScreen(__instance);
            }
        }

        private static void EmitMapScreen(NMapScreen screen)
        {
            if (screen == null || !Godot.GodotObject.IsInstanceValid(screen)) return;
            CurrentMapScreen = screen;
            if (!screen.IsOpen || !screen.IsTravelEnabled) return;

            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
            var dictObj = screen.GetType().GetField("_mapPointDictionary", flags)?.GetValue(screen) as System.Collections.IDictionary;
            var travelable = new List<object>();
            var sigParts = new List<string>();

            if (dictObj != null)
            {
                foreach (System.Collections.DictionaryEntry de in dictObj)
                {
                    if (de.Value is NMapPoint mp && Godot.GodotObject.IsInstanceValid(mp) && mp.Point != null)
                    {
                        bool isTrav = mp.GetType().GetProperty("IsTravelable", flags)?.GetValue(mp) as bool? ?? false;
                        if (!isTrav) continue;
                        int x = mp.Point.coord.col;
                        int y = mp.Point.coord.row;
                        string rt = mp.Point.PointType.ToString();
                        travelable.Add(new { X = x, Y = y, RoomType = rt });
                        sigParts.Add($"{x},{y}:{rt}");
                    }
                }
            }

            if (travelable.Count == 0) return;
            string sig = string.Join("|", sigParts.OrderBy(s => s));
            if (sig == _lastMapSig) return;
            _lastMapSig = sig;

            var payload = new
            {
                Trigger = "MapScreen",
                IsOpen = screen.IsOpen,
                IsTravelEnabled = screen.IsTravelEnabled,
                TravelableNodes = travelable
            };

            string jsonOutput = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
            Task.Run(() => SendDataToAI(jsonOutput));
        }
    }

    // --- 7. CARD REWARD SELECTION SCANNER ---
    private static int GetCardDynamicVar(CardModel card, Func<CardModel, int> selector)
    {
        try { return card.DynamicVars == null ? 0 : selector(card); }
        catch { return 0; }
    }

    private static object BuildCardRewardOption(CardModel k, int optionIndex) => new
    {
        OptionIndex = optionIndex,
        CardId = k.Id.Entry,
        Type = k.Type.ToString(),
        Rarity = k.Rarity.ToString(),
        IsUpgraded = k.IsUpgraded,
        Cost = k.EnergyCost.CostsX ? "X" : k.EnergyCost.GetResolved().ToString(),
        Enchantment = k.Enchantment?.Id.Entry ?? "",
        EnchantmentAmount = k.Enchantment?.Amount ?? 0,
        EnchantmentActive = k.Enchantment != null && k.Enchantment.Status.ToString() != "Disabled",
        Damage = GetCardDynamicVar(k, x => x.DynamicVars.Damage.IntValue),
        Block = GetCardDynamicVar(k, x => x.DynamicVars.Block.IntValue),
        DrawsCards = GetCardDynamicVar(k, x => x.DynamicVars.Cards.IntValue),
        GivesEnergy = GetCardDynamicVar(k, x => x.DynamicVars.Energy.IntValue),
        AppliesVulnerable = GetCardDynamicVar(k, x => x.DynamicVars.Vulnerable.IntValue),
        AppliesWeak = GetCardDynamicVar(k, x => x.DynamicVars.Weak.IntValue),
        AppliesPoison = GetCardDynamicVar(k, x => x.DynamicVars.Poison.IntValue),
        GivesStrength = GetCardDynamicVar(k, x => x.DynamicVars.Strength.IntValue),
        GivesDexterity = GetCardDynamicVar(k, x => x.DynamicVars.Dexterity.IntValue),
    };

    [HarmonyPatch(typeof(NCardRewardSelectionScreen), "RefreshOptions")]
    public static class CardRewardScanner
    {
        public static void Postfix(NCardRewardSelectionScreen __instance)
        {
            if (__instance == null || !Godot.GodotObject.IsInstanceValid(__instance)) return;
            CurrentCardRewardScreen = __instance;
            CurrentChooseCardScreen = null;
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
            var options = __instance.GetType().GetField("_options", flags)?.GetValue(__instance) as System.Collections.IList;
            if (options == null || options.Count == 0) return;

            var cards = new List<object>();
            for (int i = 0; i < options.Count; i++)
            {
                var opt = options[i];
                CardModel? k = opt as CardModel ?? (opt as CardCreationResult)?.Card;
                if (k == null) continue;
                cards.Add(BuildCardRewardOption(k, i));
            }

            if (cards.Count == 0) return;

            var extraOptions = __instance.GetType().GetField("_extraOptions", flags)?.GetValue(__instance) as IReadOnlyList<CardRewardAlternative>;
            var alternatives = new List<object>();
            bool canSkip = false;
            if (extraOptions != null)
            {
                foreach (var alt in extraOptions)
                {
                    if (alt == null) continue;
                    string optionId = alt.OptionId ?? "";
                    string afterSelected = alt.AfterSelected.ToString();
                    string title = "";
                    try { title = alt.Title?.GetFormattedText() ?? ""; } catch { }
                    if (string.Equals(optionId, "Skip", StringComparison.OrdinalIgnoreCase) ||
                        afterSelected == "EndSelectionAndDoNotCompleteReward")
                    {
                        canSkip = true;
                    }
                    alternatives.Add(new
                    {
                        OptionId = optionId,
                        Title = title,
                        AfterSelected = afterSelected
                    });
                }
            }

            var payload = new
            {
                Trigger = "CardRewardSelection",
                CanSkip = canSkip,
                Alternatives = alternatives,
                Cards = cards
            };

            string jsonOutput = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
            Task.Run(() => SendDataToAI(jsonOutput));
        }
    }

    [HarmonyPatch(typeof(NCardRewardSelectionScreen), "AfterOverlayClosed")]
    public static class CardRewardClosedPatch
    {
        public static void Postfix(NCardRewardSelectionScreen __instance)
        {
            if (__instance != null && ReferenceEquals(CurrentCardRewardScreen, __instance))
            {
                CurrentCardRewardScreen = null;
            }
            LootScanner.SchedulePostCombatProceedCheckPublic(350);
        }
    }

    [HarmonyPatch(typeof(NChooseACardSelectionScreen), "_Ready")]
    public static class ChooseCardScanner
    {
        public static void Postfix(NChooseACardSelectionScreen __instance)
        {
            if (__instance == null || !Godot.GodotObject.IsInstanceValid(__instance)) return;
            CurrentChooseCardScreen = __instance;
            CurrentCardRewardScreen = null;
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
            var rawCards = __instance.GetType().GetField("_cards", flags)?.GetValue(__instance) as System.Collections.IEnumerable;
            if (rawCards == null) return;

            var cards = new List<object>();
            int idx = 0;
            foreach (var item in rawCards)
            {
                if (item is CardModel k)
                {
                    cards.Add(BuildCardRewardOption(k, idx));
                }
                idx++;
            }

            if (cards.Count == 0) return;
            bool canSkip = __instance.GetType().GetField("_canSkip", flags)?.GetValue(__instance) as bool? ?? false;
            var payload = new
            {
                Trigger = "CardRewardSelection",
                CanSkip = canSkip,
                Cards = cards
            };

            string jsonOutput = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
            Task.Run(() => SendDataToAI(jsonOutput));
        }
    }

    public static List<NCardBundle> GetBundleNodes(NChooseABundleSelectionScreen screen)
    {
        var result = new List<NCardBundle>();
        if (screen == null || !Godot.GodotObject.IsInstanceValid(screen)) return result;

        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
        var bundleRow = screen.GetType().GetField("_bundleRow", flags)?.GetValue(screen) as Godot.Control;
        if (bundleRow != null && Godot.GodotObject.IsInstanceValid(bundleRow))
        {
            foreach (var child in bundleRow.GetChildren())
            {
                if (child is NCardBundle bundleNode && Godot.GodotObject.IsInstanceValid(bundleNode))
                {
                    result.Add(bundleNode);
                }
            }
        }
        return result;
    }

    [HarmonyPatch(typeof(NChooseABundleSelectionScreen), "_Ready")]
    public static class ChooseBundleScanner
    {
        public static void Postfix(NChooseABundleSelectionScreen __instance)
        {
            if (__instance == null || !Godot.GodotObject.IsInstanceValid(__instance)) return;

            Task.Run(async () =>
            {
                await Task.Delay(MainFile.ScaledDelay(350, 90));
                Godot.Callable.From(() =>
                {
                    if (__instance == null || !Godot.GodotObject.IsInstanceValid(__instance) || !__instance.Visible) return;

                    CurrentBundleSelectScreen = __instance;
                    var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
                    bool canSkip = __instance.GetType().GetField("_canSkip", flags)?.GetValue(__instance) as bool? ?? false;

                    var bundlesPayload = new List<object>();
                    var bundleNodes = GetBundleNodes(__instance);
                    if (bundleNodes.Count > 0)
                    {
                        for (int bIdx = 0; bIdx < bundleNodes.Count; bIdx++)
                        {
                            var cards = BuildBundleCardsPayload(bundleNodes[bIdx].Bundle);
                            bundlesPayload.Add(new { Index = bIdx, Cards = cards });
                        }
                    }
                    else
                    {
                        var rawBundles = __instance.GetType().GetField("_bundles", flags)?.GetValue(__instance) as IReadOnlyList<IReadOnlyList<CardModel>>;
                        if (rawBundles != null)
                        {
                            for (int bIdx = 0; bIdx < rawBundles.Count; bIdx++)
                            {
                                var cards = BuildBundleCardsPayload(rawBundles[bIdx]);
                                bundlesPayload.Add(new { Index = bIdx, Cards = cards });
                            }
                        }
                    }

                    if (bundlesPayload.Count == 0) return;

                    var payload = new
                    {
                        Trigger = "BundleSelect",
                        CanSkip = canSkip,
                        Bundles = bundlesPayload
                    };

                    string jsonOutput = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
                    Task.Run(() => SendDataToAI(jsonOutput));
                }).CallDeferred();
            });
        }

        private static List<object> BuildBundleCardsPayload(IReadOnlyList<CardModel>? cardModels)
        {
            var cards = new List<object>();
            if (cardModels == null) return cards;
            int cIdx = 0;
            foreach (var cm in cardModels)
            {
                if (cm != null)
                {
                    cards.Add(BuildCardRewardOption(cm, cIdx));
                }
                cIdx++;
            }
            return cards;
        }
    }

    // --- 8. DECK SELECT SCANNERS (Upgrade / Enchant / Transform / Remove / Simple / CombatPile / HandSelect) ---
    internal static object BuildDeckSelectCard(CardModel k, int index) => new
    {
        Index = index,
        CardId = k.Id.Entry,
        Type = k.Type.ToString(),
        Rarity = k.Rarity.ToString(),
        IsUpgraded = k.IsUpgraded,
        Cost = k.EnergyCost.CostsX ? "X" : k.EnergyCost.GetResolved().ToString(),
        Enchantment = k.Enchantment?.Id.Entry ?? "",
        EnchantmentAmount = k.Enchantment?.Amount ?? 0,
        EnchantmentActive = k.Enchantment != null && k.Enchantment.Status.ToString() != "Disabled",
        Damage = GetCardDynamicVar(k, x => x.DynamicVars.Damage.IntValue),
        Block = GetCardDynamicVar(k, x => x.DynamicVars.Block.IntValue),
        DrawsCards = GetCardDynamicVar(k, x => x.DynamicVars.Cards.IntValue),
        GivesEnergy = GetCardDynamicVar(k, x => x.DynamicVars.Energy.IntValue),
        AppliesVulnerable = GetCardDynamicVar(k, x => x.DynamicVars.Vulnerable.IntValue),
        AppliesWeak = GetCardDynamicVar(k, x => x.DynamicVars.Weak.IntValue),
        AppliesPoison = GetCardDynamicVar(k, x => x.DynamicVars.Poison.IntValue),
        GivesStrength = GetCardDynamicVar(k, x => x.DynamicVars.Strength.IntValue),
        GivesDexterity = GetCardDynamicVar(k, x => x.DynamicVars.Dexterity.IntValue),
    };

    internal static (int MinSelect, int MaxSelect, string Prompt) ReadSelectorPrefs(object? prefs, BindingFlags flags)
    {
        int minSel = 1;
        int maxSel = 1;
        string promptText = "";
        if (prefs == null) return (minSel, maxSel, promptText);

        var prefsType = prefs.GetType();
        var minProp = prefsType.GetProperty("MinSelect", flags) ?? prefsType.GetProperty("MinCards", flags);
        if (minProp != null)
        {
            try { minSel = Math.Max(0, Convert.ToInt32(minProp.GetValue(prefs))); } catch { }
        }
        maxSel = Math.Max(1, minSel);

        var maxProp = prefsType.GetProperty("MaxSelect", flags) ?? prefsType.GetProperty("MaxCards", flags);
        if (maxProp != null)
        {
            try
            {
                int rawMax = Convert.ToInt32(maxProp.GetValue(prefs));
                if (rawMax > 0) maxSel = Math.Max(minSel, rawMax);
            }
            catch { }
        }

        var promptProp = prefsType.GetProperty("Prompt", flags);
        if (promptProp != null)
        {
            try
            {
                if (promptProp.GetValue(prefs) is LocString loc)
                    promptText = loc.GetFormattedText() ?? "";
            }
            catch { }
        }

        return (minSel, maxSel, promptText);
    }

    internal static void ConfirmHandSelect(NPlayerHand hand, BindingFlags flags)
    {
        var confirmBtn = hand.GetType().GetField("_selectModeConfirmButton", flags)?.GetValue(hand) as NClickableControl;
        if (confirmBtn != null && Godot.GodotObject.IsInstanceValid(confirmBtn) && confirmBtn.Visible && confirmBtn.IsEnabled)
        {
            confirmBtn.ForceClick();
            Log.Info("[NON-COMBAT ACTION] Confirmed hand selection via _selectModeConfirmButton.");
        }
        else
        {
            hand.GetType().GetMethod("OnSelectModeConfirmButtonPressed", flags)?.Invoke(hand, new object?[] { null });
            Log.Info("[NON-COMBAT ACTION] Confirmed hand selection via OnSelectModeConfirmButtonPressed.");
        }
    }

    public static class DeckSelectScanner
    {
        [HarmonyPatch(typeof(NDeckUpgradeSelectScreen), "_Ready")]
        public static class UpgradeSelectPatch
        {
            public static void Postfix(NDeckUpgradeSelectScreen __instance)
            {
                EmitDeckSelect(__instance, "Upgrade");
            }
        }

        [HarmonyPatch(typeof(NDeckEnchantSelectScreen), "_Ready")]
        public static class EnchantSelectPatch
        {
            public static void Postfix(NDeckEnchantSelectScreen __instance)
            {
                EmitDeckSelect(__instance, "Enchant");
            }
        }

        [HarmonyPatch(typeof(NDeckTransformSelectScreen), "_Ready")]
        public static class TransformSelectPatch
        {
            public static void Postfix(NDeckTransformSelectScreen __instance)
            {
                EmitDeckSelect(__instance, "Transform");
            }
        }

        [HarmonyPatch(typeof(NDeckCardSelectScreen), "_Ready")]
        public static class CardSelectPatch
        {
            public static void Postfix(NDeckCardSelectScreen __instance)
            {
                EmitDeckSelect(__instance, "Select");
            }
        }

        [HarmonyPatch(typeof(NSimpleCardSelectScreen), "_Ready")]
        public static class SimpleCardSelectPatch
        {
            public static void Postfix(NSimpleCardSelectScreen __instance)
            {
                EmitDeckSelect(__instance, "Select");
            }
        }

        [HarmonyPatch(typeof(NCombatPileCardSelectScreen), "_Ready")]
        public static class CombatPileCardSelectPatch
        {
            public static void Postfix(NCombatPileCardSelectScreen __instance)
            {
                EmitDeckSelect(__instance, "Select");
            }
        }

        public static List<CardModel> GetDeckSelectCards(Godot.Control screen)
        {
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
            var result = new List<CardModel>();
            var cardsObj = screen.GetType().GetField("_cards", flags)?.GetValue(screen) as System.Collections.IEnumerable;
            if (cardsObj != null)
            {
                foreach (var item in cardsObj)
                {
                    if (item is CardModel cm) result.Add(cm);
                }
            }
            if (result.Count > 0) return result;

            var grid = screen.GetType().GetField("_grid", flags)?.GetValue(screen);
            if (grid != null)
            {
                var sorted = grid.GetType().GetProperty("SortedCards", flags)?.GetValue(grid) as System.Collections.IEnumerable
                          ?? grid.GetType().GetField("_cards", flags)?.GetValue(grid) as System.Collections.IEnumerable;
                if (sorted != null)
                {
                    foreach (var item in sorted)
                    {
                        if (item is CardModel cm) result.Add(cm);
                    }
                }
            }
            return result;
        }

        private static void EmitDeckSelect(Godot.Control screen, string mode)
        {
            if (screen == null || !Godot.GodotObject.IsInstanceValid(screen)) return;
            CurrentDeckSelectScreen = screen;
            CurrentHandSelect = null;
            CurrentHandSelectCards.Clear();
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;

            if (mode == "Select" && screen is NDeckCardSelectScreen &&
                ShopManager.CurrentShopRoom != null &&
                Godot.GodotObject.IsInstanceValid(ShopManager.CurrentShopRoom) &&
                ShopManager.CurrentShopRoom.Inventory?.IsOpen == true)
            {
                mode = "Remove";
            }

            var cardsList = GetDeckSelectCards(screen);
            if (cardsList.Count == 0) return;

            var prefs = screen.GetType().GetField("_prefs", flags)?.GetValue(screen);
            var (minSel, maxSel, promptText) = ReadSelectorPrefs(prefs, flags);

            var cards = new List<object>();
            for (int i = 0; i < cardsList.Count; i++)
            {
                cards.Add(BuildDeckSelectCard(cardsList[i], i));
            }

            if (cards.Count == 0) return;
            var payload = new
            {
                Trigger = "DeckSelect",
                Mode = mode,
                MinSelect = minSel,
                MaxSelect = maxSel,
                Prompt = promptText,
                Cards = cards
            };

            string jsonOutput = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
            Task.Run(() => SendDataToAI(jsonOutput));
        }
    }

    [HarmonyPatch(typeof(NPlayerHand), "SelectCards")]
    public static class HandSelectScanner
    {
        public static void Postfix(NPlayerHand __instance)
        {
            if (__instance == null) return;
            Task.Run(async () =>
            {
                await Task.Delay(MainFile.ScaledDelay(200, 90));
                Godot.Callable.From(() => EmitHandSelect(__instance)).CallDeferred();
            });
        }

        private static void EmitHandSelect(NPlayerHand hand)
        {
            if (hand == null || !Godot.GodotObject.IsInstanceValid(hand) || !hand.IsInCardSelection) return;

            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
            var filter = hand.GetType().GetField("_currentSelectionFilter", flags)?.GetValue(hand) as Func<CardModel, bool>;
            var prefs = hand.GetType().GetField("_prefs", flags)?.GetValue(hand);

            var selectableCards = new List<CardModel>();
            foreach (var holder in hand.ActiveHolders)
            {
                CardModel? cm = holder.CardNode?.Model;
                if (cm == null) continue;
                if (filter != null && !filter(cm)) continue;
                selectableCards.Add(cm);
            }

            var (minSel, maxSel, promptText) = ReadSelectorPrefs(prefs, flags);

            if (selectableCards.Count == 0)
            {
                CurrentHandSelect = null;
                CurrentHandSelectCards.Clear();
                ConfirmHandSelect(hand, flags);
                return;
            }

            string mode;
            if (hand.CurrentMode == NPlayerHand.Mode.UpgradeSelect)
            {
                mode = "Upgrade";
            }
            else
            {
                string lowerPrompt = promptText.ToLowerInvariant();
                if (lowerPrompt.Contains("upgrade")) mode = "Upgrade";
                else if (lowerPrompt.Contains("enchant")) mode = "Enchant";
                else if (lowerPrompt.Contains("retain") || lowerPrompt.Contains("keep") || lowerPrompt.Contains("copy") || lowerPrompt.Contains("duplicate")) mode = "Keep";
                else if (lowerPrompt.Contains("exhaust")) mode = "Exhaust";
                else if (lowerPrompt.Contains("discard")) mode = "Discard";
                else mode = "Select";
            }

            CurrentHandSelect = hand;
            CurrentHandSelectCards = selectableCards;
            CurrentDeckSelectScreen = null;

            var cards = new List<object>();
            for (int i = 0; i < selectableCards.Count; i++)
            {
                cards.Add(BuildDeckSelectCard(selectableCards[i], i));
            }

            var payload = new
            {
                Trigger = "DeckSelect",
                Source = "HandSelect",
                Mode = mode,
                MinSelect = minSel,
                MaxSelect = maxSel,
                Prompt = promptText,
                Cards = cards
            };

            string jsonOutput = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
            Task.Run(() => SendDataToAI(jsonOutput));
        }
    }

    // --- 9. GLOBAL FOCUS TRACKER ---
    [HarmonyPatch(typeof(MegaCrit.Sts2.Core.Nodes.NGame), "_Input")]
    public static class FocusTracker
    {
        private static Godot.Control? _lastFocusedControl = null;
        private static bool _isAttachedToMainLoop = false;

        public static void Postfix(MegaCrit.Sts2.Core.Nodes.NGame __instance, Godot.InputEvent inputEvent)
        {
            if (inputEvent is Godot.InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Godot.Key.F9)
            {
                MainFile.CycleTimeScale();
            }

            if (__instance == null) return;

            if (!_isAttachedToMainLoop)
            {
                __instance.GetTree().ProcessFrame += () =>
                {
                    try
                    {
                        var tree = Godot.Engine.GetMainLoop() as Godot.SceneTree;
                        var viewport = tree?.Root?.GetViewport();
                        if (viewport == null) return;

                        var currentFocus = viewport.GuiGetFocusOwner();

                        if (currentFocus != _lastFocusedControl && currentFocus != null)
                        {
                            _lastFocusedControl = currentFocus;
                            AnalyzeFocus(currentFocus);
                        }
                    }
                    catch { }
                };

                _isAttachedToMainLoop = true;
            }
        }

        private static void AnalyzeFocus(Godot.Control currentFocus)
        {
            string nodeName = currentFocus.Name.ToString();
            var focusData = new Dictionary<string, object>
            {
                { "Trigger", "Focus" },
                { "NodeName", nodeName }
            };

            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
            var textProp = currentFocus.GetType().GetProperty("Text", flags) ??
                           currentFocus.GetType().GetProperty("Title", flags);
            if (textProp != null)
            {
                try { focusData["Label"] = textProp.GetValue(currentFocus)?.ToString() ?? ""; } catch { }
            }

            string jsonOutput = JsonSerializer.Serialize(focusData, new JsonSerializerOptions { WriteIndented = true });
            Task.Run(() => SendDataToAI(jsonOutput));
        }
    }

    [HarmonyPatch(typeof(NMerchantRoom), "AfterRoomIsLoaded")]
    public static class PlayerScanner
    {
        public static void Postfix(NMerchantRoom __instance)
        {
            if (__instance == null) return;
            try
            {
                var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                var playersField = __instance.GetType().GetField("_players", flags);
                if (playersField != null)
                {
                    var playersList = playersField.GetValue(__instance) as System.Collections.IList;
                    if (playersList != null && playersList.Count > 0)
                    {
                        object playerObj = playersList[0]!;
                        int gold = (int)(playerObj.GetType().GetProperty("Gold", flags)?.GetValue(playerObj) ?? 0);
                        int maxPotions = (int)(playerObj.GetType().GetProperty("MaxPotionCount", flags)?.GetValue(playerObj) ?? 0);

                        var potionsList = new List<string>();
                        var potionsObj = playerObj.GetType().GetProperty("Potions", flags)?.GetValue(playerObj) as System.Collections.IEnumerable;
                        if (potionsObj != null)
                        {
                            foreach (var p in potionsObj)
                            {
                                if (p == null) continue;
                                potionsList.Add(ExtractId(p) ?? "UnknownPotion");
                            }
                        }

                        var relicsList = new List<object>();
                        var relicsObj = playerObj.GetType().GetProperty("Relics", flags)?.GetValue(playerObj) as System.Collections.IEnumerable;
                        if (relicsObj != null)
                        {
                            foreach (var r in relicsObj)
                            {
                                if (r == null) continue;
                                string rId = ExtractId(r) ?? "UnknownRelic";
                                int counter = (int)(r.GetType().GetProperty("Counter", flags)?.GetValue(r) ??
                                                    r.GetType().GetField("Counter", flags)?.GetValue(r) ?? 0);
                                relicsList.Add(new { RelicId = rId, Counter = counter });
                            }
                        }

                        var deckList = new List<object>();
                        var deckObj = playerObj.GetType().GetProperty("Deck", flags)?.GetValue(playerObj);
                        if (deckObj != null)
                        {
                            var cardsObj = deckObj.GetType().GetProperty("Cards", flags)?.GetValue(deckObj) as System.Collections.IEnumerable;
                            if (cardsObj != null)
                            {
                                foreach (var c in cardsObj)
                                {
                                    if (c == null) continue;
                                    string cId = ExtractId(c) ?? "UnknownCard";
                                    bool isUpgraded = (bool)(c.GetType().GetProperty("IsUpgraded", flags)?.GetValue(c) ?? false);
                                    deckList.Add(new { CardId = cId, IsUpgraded = isUpgraded });
                                }
                            }
                        }

                        var playerData = new
                        {
                            Trigger = "PlayerInventory",
                            Gold = gold,
                            MaxPotionSlots = maxPotions,
                            CurrentPotions = potionsList,
                            Relics = relicsList,
                            Deck = deckList
                        };

                        string jsonOutput = JsonSerializer.Serialize(playerData, new JsonSerializerOptions { WriteIndented = true });
                        Task.Run(() => SendDataToAI(jsonOutput));
                    }
                }
            }
            catch { }
        }

        private static string? ExtractId(object? model)
        {
            if (model == null) return null;
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
            object? idVal = model.GetType().GetProperty("Id", flags)?.GetValue(model) ??
                            model.GetType().GetField("Id", flags)?.GetValue(model) ??
                            model.GetType().GetField("_id", flags)?.GetValue(model);
            if (idVal != null)
            {
                return idVal.GetType().GetProperty("Entry", flags)?.GetValue(idVal)?.ToString() ?? idVal.ToString();
            }
            return null;
        }
    }

    private static object? ReadPlayerAndRoomStatus(object roomInstance)
    {
        if (roomInstance == null) return null;

        try
        {
            var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
            var roomBackend = roomInstance.GetType().GetProperty("Room", flags)?.GetValue(roomInstance) ??
                              roomInstance.GetType().GetField("Room", flags)?.GetValue(roomInstance) ??
                              roomInstance.GetType().GetField("_room", flags)?.GetValue(roomInstance);

            object? runStateObj = roomInstance.GetType().GetProperty("RunState", flags)?.GetValue(roomInstance) ??
                                  roomInstance.GetType().GetField("RunState", flags)?.GetValue(roomInstance) ??
                                  roomInstance.GetType().GetField("_runState", flags)?.GetValue(roomInstance);

            if (runStateObj == null && roomBackend != null)
            {
                runStateObj = roomBackend.GetType().GetProperty("RunState", flags)?.GetValue(roomBackend) ??
                              roomBackend.GetType().GetField("RunState", flags)?.GetValue(roomBackend) ??
                              roomBackend.GetType().GetField("_runState", flags)?.GetValue(roomBackend);
            }

            object? playerObj = null;
            var playersList = roomInstance.GetType().GetField("_players", flags)?.GetValue(roomInstance) as System.Collections.IList ??
                              roomInstance.GetType().GetProperty("Players", flags)?.GetValue(roomInstance) as System.Collections.IList;

            if (playersList == null && runStateObj != null)
            {
                playersList = runStateObj.GetType().GetField("_players", flags)?.GetValue(runStateObj) as System.Collections.IList ??
                              runStateObj.GetType().GetProperty("Players", flags)?.GetValue(runStateObj) as System.Collections.IList;
            }

            if (playersList != null && playersList.Count > 0) playerObj = playersList[0];

            if (playerObj == null && roomBackend != null)
            {
                playerObj = roomBackend.GetType().GetProperty("Player", flags)?.GetValue(roomBackend) ??
                            roomBackend.GetType().GetField("Player", flags)?.GetValue(roomBackend) ??
                            roomBackend.GetType().GetField("_player", flags)?.GetValue(roomBackend);
            }

            if (runStateObj == null && playerObj != null)
            {
                runStateObj = playerObj.GetType().GetProperty("RunState", flags)?.GetValue(playerObj) ??
                              playerObj.GetType().GetField("RunState", flags)?.GetValue(playerObj) ??
                              playerObj.GetType().GetField("_runState", flags)?.GetValue(playerObj);
            }

            object roomInfo = new { Type = "Unknown", X = 0, Y = 0 };
            if (runStateObj != null)
            {
                var mapPoint = runStateObj.GetType().GetProperty("CurrentMapPoint", flags)?.GetValue(runStateObj) ??
                               runStateObj.GetType().GetField("CurrentMapPoint", flags)?.GetValue(runStateObj);

                if (mapPoint != null)
                {
                    var pType = mapPoint.GetType().GetProperty("PointType", flags)?.GetValue(mapPoint)?.ToString() ??
                                mapPoint.GetType().GetField("PointType", flags)?.GetValue(mapPoint)?.ToString();
                    var coord = mapPoint.GetType().GetField("coord", flags)?.GetValue(mapPoint) ??
                                mapPoint.GetType().GetProperty("coord", flags)?.GetValue(mapPoint);
                    if (coord != null)
                    {
                        int x = (int)(coord.GetType().GetField("col", flags)?.GetValue(coord) ?? coord.GetType().GetProperty("col", flags)?.GetValue(coord) ?? 0);
                        int y = (int)(coord.GetType().GetField("row", flags)?.GetValue(coord) ?? coord.GetType().GetProperty("row", flags)?.GetValue(coord) ?? 0);
                        roomInfo = new { Type = pType ?? "Unknown", X = x, Y = y };
                    }
                }
            }

            object deckInfo = new List<string>();
            int gold = 0, hp = 0, maxHp = 0;

            if (playerObj != null)
            {
                gold = (int)(playerObj.GetType().GetProperty("Gold", flags)?.GetValue(playerObj) ??
                             playerObj.GetType().GetField("Gold", flags)?.GetValue(playerObj) ?? 0);

                var creature = playerObj.GetType().GetProperty("Creature", flags)?.GetValue(playerObj) ??
                               playerObj.GetType().GetField("Creature", flags)?.GetValue(playerObj) ??
                               playerObj.GetType().GetField("_creature", flags)?.GetValue(playerObj);

                if (creature != null)
                {
                    hp = (int)(creature.GetType().GetProperty("CurrentHp", flags)?.GetValue(creature) ??
                               creature.GetType().GetField("CurrentHp", flags)?.GetValue(creature) ?? 0);
                    maxHp = (int)(creature.GetType().GetProperty("MaxHp", flags)?.GetValue(creature) ??
                                  creature.GetType().GetField("MaxHp", flags)?.GetValue(creature) ?? 0);
                }

                var deckObj = playerObj.GetType().GetProperty("MasterDeck", flags)?.GetValue(playerObj) ??
                              playerObj.GetType().GetField("MasterDeck", flags)?.GetValue(playerObj) ??
                              playerObj.GetType().GetProperty("Deck", flags)?.GetValue(playerObj) ??
                              playerObj.GetType().GetField("Deck", flags)?.GetValue(playerObj);

                if (deckObj != null)
                {
                    var cardsObj = deckObj.GetType().GetProperty("Cards", flags)?.GetValue(deckObj) as System.Collections.IEnumerable ??
                                   deckObj.GetType().GetField("Cards", flags)?.GetValue(deckObj) as System.Collections.IEnumerable ??
                                   deckObj as System.Collections.IEnumerable;

                    if (cardsObj != null)
                    {
                        var cardNames = new List<string>();
                        foreach (var card in cardsObj)
                        {
                            if (card == null) continue;
                            var idVal = card.GetType().GetProperty("Id", flags)?.GetValue(card) ??
                                        card.GetType().GetField("Id", flags)?.GetValue(card) ??
                                        card.GetType().GetField("_id", flags)?.GetValue(card);
                            if (idVal != null)
                            {
                                var entry = idVal.GetType().GetProperty("Entry", flags)?.GetValue(idVal)?.ToString() ??
                                            idVal.GetType().GetField("Entry", flags)?.GetValue(idVal)?.ToString();
                                cardNames.Add(entry ?? idVal.ToString() ?? "");
                            }
                        }
                        deckInfo = cardNames;
                    }
                }
            }

            return new
            {
                Room = roomInfo,
                Gold = gold,
                HP = hp,
                MaxHP = maxHp,
                MasterDeck = deckInfo
            };
        }
        catch (Exception ex)
        {
            return new { Error = "Status could not be read: " + ex.Message };
        }
    }

    [HarmonyPatch(typeof(NodeUtil), "TryGrabFocus")]
    public static class FocusBugFix
    {
        public static void Prefix(Godot.Control __0)
        {
            if (__0 != null)
            {
                if (__0.FocusMode == Godot.Control.FocusModeEnum.None)
                {
                    __0.FocusMode = Godot.Control.FocusModeEnum.All;
                }
            }
        }
    }

    // --- 10. MAP GENERATION SCANNER ---
    [HarmonyPatch(typeof(StandardActMap), "CreateFor")]
    public static class ActMapGenerationScanner
    {
        public static void Postfix(ActMap __result, object runState)
        {
            if (__result == null) return;

            try
            {
                var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                int currentAct = -1;
                if (runState != null)
                {
                    object? actObj = runState.GetType().GetProperty("CurrentActIndex", flags)?.GetValue(runState) ??
                                     runState.GetType().GetField("CurrentActIndex", flags)?.GetValue(runState) ??
                                     runState.GetType().GetField("_currentActIndex", flags)?.GetValue(runState);
                    if (actObj != null) currentAct = (int)actObj;
                }

                var mapData = new
                {
                    Trigger = "MapGenerated",
                    Act = currentAct + 1,
                    RowCount = __result.GetRowCount(),
                    ColumnCount = __result.GetColumnCount(),
                    AllRooms = __result.GetAllMapPoints().Select(room => new
                    {
                        RoomType = room.PointType.ToString(),
                        Column_X = room.coord.col,
                        Row_Y = room.coord.row,
                        NextTargets = room.Children.Select(child => new
                        {
                            TargetColumn_X = child.coord.col,
                            TargetRow_Y = child.coord.row
                        }).ToList()
                    }).ToList()
                };

                string jsonOutput = JsonSerializer.Serialize(mapData, new JsonSerializerOptions { WriteIndented = true });
                Task.Run(() => SendDataToAI(jsonOutput));
            }
            catch (Exception ex)
            {
                Log.Info($"[ERROR - MAP SCANNER]: {ex.Message}");
            }
        }
    }

    // --- 11. GAME OVER SCANNER ---
    [HarmonyPatch(typeof(NGameOverScreen), "_Ready")]
    public static class GameOverScanner
    {
        public static void Postfix(NGameOverScreen __instance)
        {
            if (__instance == null) return;
            CurrentGameOverScreen = __instance;

            Task.Run(async () =>
            {
                await Task.Delay(MainFile.ScaledDelay(600, 90));
                Godot.Callable.From(() =>
                {
                    if (!Godot.GodotObject.IsInstanceValid(__instance)) return;
                    var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
                    var history = __instance.GetType().GetField("_history", flags)?.GetValue(__instance) as RunHistory;
                    bool isVictory = history?.Win ?? false;
                    if (history == null)
                    {
                        var runState = __instance.GetType().GetField("_runState", flags)?.GetValue(__instance) as RunState;
                        isVictory = runState?.CurrentRoom?.IsVictoryRoom ?? false;
                    }

                    var gameOverData = new
                    {
                        Trigger = "GameOver",
                        IsVictory = isVictory,
                        ProceedButton = new
                        {
                            Exists = true,
                            Visible = true,
                            Disabled = false
                        }
                    };

                    string jsonOutput = JsonSerializer.Serialize(gameOverData, new JsonSerializerOptions { WriteIndented = true });
                    Task.Run(() => SendDataToAI(jsonOutput));
                }).CallDeferred();
            });
        }
    }

    // --- 12. TREASURE RELIC COLLECTION SCANNER ---
    [HarmonyPatch(typeof(NTreasureRoomRelicCollection), "InitializeRelics")]
    public static class TreasureRelicCollectionScanner
    {
        public static void Postfix(NTreasureRoomRelicCollection __instance)
        {
            if (__instance == null) return;
            CurrentTreasureRelicCollection = __instance;

            Task.Run(async () =>
            {
                await Task.Delay(MainFile.ScaledDelay(350, 90));
                Godot.Callable.From(() =>
                {
                    if (!Godot.GodotObject.IsInstanceValid(__instance)) return;
                    var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
                    var holders = __instance.GetType().GetField("_holdersInUse", flags)?.GetValue(__instance) as List<NTreasureRoomRelicHolder>;
                    var list = new List<object>();

                    if (holders != null)
                    {
                        for (int i = 0; i < holders.Count; i++)
                        {
                            var holder = holders[i];
                            if (holder == null || !Godot.GodotObject.IsInstanceValid(holder)) continue;
                            list.Add(new
                            {
                                Index = i,
                                RelicId = ExtractHolderRelicId(holder, flags)
                            });
                        }
                    }

                    if (list.Count == 0) return;

                    var payload = new
                    {
                        Trigger = "TreasureRelic",
                        Relics = list
                    };
                    string jsonOutput = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
                    Task.Run(() => SendDataToAI(jsonOutput));
                }).CallDeferred();
            });
        }

        private static string ExtractHolderRelicId(NTreasureRoomRelicHolder holder, BindingFlags flags)
        {
            string? id = holder.Relic?.Model?.Id.Entry;
            if (!string.IsNullOrEmpty(id)) return id;

            object? relicObj = holder.Relic;
            if (relicObj != null)
            {
                object? idObj = relicObj.GetType().GetProperty("Id", flags)?.GetValue(relicObj);
                if (idObj == null)
                {
                    object? modelObj = relicObj.GetType().GetProperty("Model", flags)?.GetValue(relicObj)
                                    ?? relicObj.GetType().GetField("_model", flags)?.GetValue(relicObj);
                    idObj = modelObj?.GetType().GetProperty("Id", flags)?.GetValue(modelObj);
                }
                id = idObj?.GetType().GetProperty("Entry", flags)?.GetValue(idObj)?.ToString() ?? idObj?.ToString();
            }

            return string.IsNullOrEmpty(id) ? "Relic" : id;
        }
    }

    // --- 13. MAIN MENU / SINGLEPLAYER / CHARACTER SELECT SCANNERS ---
    public static void EmitMainMenu(NMainMenu menu)
    {
        if (menu == null || !Godot.GodotObject.IsInstanceValid(menu) || !menu.Visible) return;
        if (menu.SubmenuStack?.Peek() != null) return;

        long nowMs = Environment.TickCount64;
        if (nowMs - _lastMainMenuEmitMs < 1000) return;
        _lastMainMenuEmitMs = nowMs;

        CurrentMainMenu = menu;
        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
        var continueBtn = menu.GetType().GetField("_continueButton", flags)?.GetValue(menu) as NClickableControl;
        var spBtn = menu.GetType().GetField("_singleplayerButton", flags)?.GetValue(menu) as NClickableControl;

        bool hasContinue = continueBtn != null && Godot.GodotObject.IsInstanceValid(continueBtn) && continueBtn.Visible && continueBtn.IsEnabled;
        bool hasSingleplayer = spBtn != null && Godot.GodotObject.IsInstanceValid(spBtn) && spBtn.Visible && spBtn.IsEnabled;

        var payload = new
        {
            Trigger = "MainMenu",
            HasContinue = hasContinue,
            HasSingleplayer = hasSingleplayer
        };

        string jsonOutput = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
        Task.Run(() => SendDataToAI(jsonOutput));
    }

    [HarmonyPatch(typeof(NMainMenu), "_Ready")]
    public static class MainMenuReadyScanner
    {
        public static void Postfix(NMainMenu __instance)
        {
            MainFile.ApplyTimeScale();
            if (__instance == null) return;
            CurrentMainMenu = __instance;
            Task.Run(async () =>
            {
                await Task.Delay(MainFile.ScaledDelay(900, 90));
                Godot.Callable.From(() => EmitMainMenu(__instance)).CallDeferred();
            });
        }
    }

    [HarmonyPatch(typeof(NMainMenu), "OnSubmenuStackChanged")]
    public static class MainMenuStackChangedScanner
    {
        public static void Postfix(NMainMenu __instance)
        {
            if (__instance == null) return;
            CurrentMainMenu = __instance;
            Task.Run(async () =>
            {
                await Task.Delay(MainFile.ScaledDelay(500, 90));
                Godot.Callable.From(() => EmitMainMenu(__instance)).CallDeferred();
            });
        }
    }

    [HarmonyPatch(typeof(NSingleplayerSubmenu), "OnSubmenuOpened")]
    public static class SingleplayerSubmenuScanner
    {
        public static void Postfix(NSingleplayerSubmenu __instance)
        {
            if (__instance == null) return;
            CurrentSingleplayerSubmenu = __instance;
            Task.Run(async () =>
            {
                await Task.Delay(MainFile.ScaledDelay(350, 90));
                Godot.Callable.From(() =>
                {
                    if (!Godot.GodotObject.IsInstanceValid(__instance) || !__instance.Visible) return;
                    var payload = new { Trigger = "SingleplayerMenu" };
                    string jsonOutput = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
                    Task.Run(() => SendDataToAI(jsonOutput));
                }).CallDeferred();
            });
        }
    }

    [HarmonyPatch(typeof(NCharacterSelectScreen), "OnSubmenuOpened")]
    public static class CharacterSelectScanner
    {
        public static void Postfix(NCharacterSelectScreen __instance)
        {
            if (__instance == null) return;
            CurrentCharacterSelectScreen = __instance;
            Task.Run(async () =>
            {
                await Task.Delay(MainFile.ScaledDelay(450, 90));
                Godot.Callable.From(() =>
                {
                    if (!Godot.GodotObject.IsInstanceValid(__instance) || !__instance.Visible) return;
                    var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.FlattenHierarchy;
                    var container = __instance.GetType().GetField("_charButtonContainer", flags)?.GetValue(__instance) as Godot.Control;
                    var list = new List<object>();

                    if (container != null && Godot.GodotObject.IsInstanceValid(container))
                    {
                        int idx = 0;
                        foreach (var child in container.GetChildren())
                        {
                            if (child is NCharacterSelectButton btn && Godot.GodotObject.IsInstanceValid(btn))
                            {
                                list.Add(new
                                {
                                    Index = idx,
                                    CharacterId = btn.Character?.Id.Entry ?? "",
                                    IsLocked = btn.IsLocked,
                                    IsSelected = btn.IsSelected,
                                    IsRandom = btn.IsRandom
                                });
                                idx++;
                            }
                        }
                    }

                    var payload = new
                    {
                        Trigger = "CharacterSelect",
                        Characters = list
                    };
                    string jsonOutput = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
                    Task.Run(() => SendDataToAI(jsonOutput));
                }).CallDeferred();
            });
        }
    }
}
