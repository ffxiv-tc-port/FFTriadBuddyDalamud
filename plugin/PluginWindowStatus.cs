using Dalamud;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Textures;
using Dalamud.Interface.Textures.TextureWraps;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using FFTriadBuddy;
using System;
using System.Numerics;

namespace TriadBuddyPlugin
{
    public class PluginWindowStatus : Window, IDisposable
    {
        private readonly UIReaderTriadGame uiReaderGame;
        private readonly UIReaderTriadPrep uiReaderPrep;

        public bool showConfigs = false;
        private bool showDebugDetails;
        private float orgDrawPosX;
        private const float debugCellSize = 30.0f;
        private const float debugCellPading = 4.0f;

        private Vector4 colorErr = new Vector4(0.9f, 0.2f, 0.2f, 1);
        private Vector4 colorOk = new Vector4(0.2f, 0.9f, 0.2f, 1);
        private Vector4 colorYellow = new Vector4(0.9f, 0.9f, 0.2f, 1);
        private Vector4 colorInactive = new Vector4(0.5f, 0.5f, 0.5f, 1);

        private string? locStatus;
        private string? locStatusNotActive;
        private string? locStatusPvPMatch;
        private string? locStatusActive;
        private string? locGameData;
        private string? locGameDataError;
        private string? locGameDataLog;
        private string? locPrepNpc;
        private string? locPrepRule;
        private string? locGameNpc;
        private string? locGameMove;
        private string? locGameMoveDisabled;
        private string? locGameMoveFailed;
        private string? locGameMoveFailedHint;
        private string? locBoardX0;
        private string? locBoardX1;
        private string? locBoardX2;
        private string? locBoardY0;
        private string? locBoardY1;
        private string? locBoardY2;
        private string? locBoardCenter;
        private string? locDebugMode;
        private string? locSwapSides;
        private string? locSwapSidesConfirm;
        private string? locConfigSolverHints;
        private string? locConfigDeckEditHighlights;
        private string? locConfigOptimizerCPU;
        private string? locConfigOptimizerCPUHint;
        private string? locPvpOpponentDeck;
        private string? locPvpWorstDeck;
        private string? locPvpClearDeck;
        private string? locPvpUnknownCard;
        private string? locPvpBestRedMove;
        private string? locPvpSetDeck;
        private bool hasCachedLocStrings;

        private string[] pvpCardSearchBuf = new string[5] { "", "", "", "", "" };
        private bool[] pvpCardSearchFocused = new bool[5];

        public PluginWindowStatus(UIReaderTriadGame uiReaderGame, UIReaderTriadPrep uiReaderPrep) : base("Triad Buddy")
        {
            this.uiReaderGame = uiReaderGame;
            this.uiReaderPrep = uiReaderPrep;

            IsOpen = false;

            Flags = ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoScrollbar;

            if (Plugin.CurrentLocManager != null)
            {
                Plugin.CurrentLocManager.LocalizationChanged += (_) => { hasCachedLocStrings = false; };
            }
        }

        public void Dispose()
        {
            // ...
        }

        private void UpdateLocalizationCache()
        {
            if (hasCachedLocStrings) { return; }
            hasCachedLocStrings = true;

            locStatus = Localization.Localize("ST_Status", "Status:");
            locStatusNotActive = Localization.Localize("ST_StatusNotActive", "Minigame not active");
            locStatusPvPMatch = Localization.Localize("ST_StatusPvP", "PvP match");
            locStatusActive = Localization.Localize("ST_StatusActive", "Active");
            locGameData = Localization.Localize("ST_GameData", "Game data:");
            locGameDataError = Localization.Localize("ST_GameDataError", "missing! solver disabled");
            locGameDataLog = Localization.Localize("ST_GameDataLog", "cards: {0}, npcs: {1}");
            locPrepNpc = Localization.Localize("ST_PrepNpc", "Prep.NPC:");
            locPrepRule = Localization.Localize("ST_PrepRules", "Prep.Rules:");
            locGameNpc = Localization.Localize("ST_GameNpc", "Solver.NPC:");
            locGameMove = Localization.Localize("ST_GameMove", "Solver.Move:");
            locGameMoveDisabled = Localization.Localize("ST_GameMoveDisabled", "disabled");
            locGameMoveFailed = Localization.Localize("ST_GameMoveFailed", "solver failed");
            locGameMoveFailedHint = Localization.Localize("ST_GameMoveFailedHint", "The solver hit an error on this move, so there is no hint. It will try again on the next board change. Details are in dalamud.log.");
            locBoardX0 = Localization.Localize("ST_BoardXLeft", "left");
            locBoardX1 = Localization.Localize("ST_BoardXCenter", "center");
            locBoardX2 = Localization.Localize("ST_BoardXRight", "right");
            locBoardY0 = Localization.Localize("ST_BoardYTop", "top");
            locBoardY1 = Localization.Localize("ST_BoardYCenter", "center");
            locBoardY2 = Localization.Localize("ST_BoardYBottom", "bottom");
            locBoardCenter = Localization.Localize("ST_BoardXYCenter", "center");
            locDebugMode = Localization.Localize("ST_DebugMode", "Show debug details");
            locSwapSides = Localization.Localize("ST_SwapSides", "Swap red/blue side detection");
            locSwapSidesConfirm = Localization.Localize("ST_SwapSidesConfirm", "Auto-detection is unreliable under this rule (All Open / Chaos) - please confirm/swap your side");
            locConfigSolverHints = Localization.Localize("CFG_GameToggleHints", "Show solver hints in game");
            locConfigDeckEditHighlights = Localization.Localize("CFG_DeckEditHighlights", "Show highlights in deck edit");
            locConfigOptimizerCPU = Localization.Localize("CFG_OptimizerParallelLoad", "CPU usage for Deck Optimizer");
            locConfigOptimizerCPUHint = Localization.Localize("CFG_OptimizerParallelLoadHint", "Controls number of logical processors used for calculations. Does not reduce load of individual CPUs!");
            locPvpOpponentDeck = Localization.Localize("PVP_OpponentDeck", "PvP opponent deck:");
            locPvpWorstDeck = Localization.Localize("PVP_WorstDeck", "Worst deck");
            locPvpClearDeck = Localization.Localize("PVP_ClearDeck", "Clear");
            locPvpUnknownCard = Localization.Localize("PVP_UnknownCard", "(unknown)");
            locPvpBestRedMove = Localization.Localize("PVP_BestRedMove", "Best opp.pos:");
            locPvpSetDeck = Localization.Localize("PVP_SetDeck", "Set opponent deck for hints");
        }

        public override void PreDraw()
        {
            base.PreDraw();
            // Window 套用時會再乘 GlobalScale；字級要在繪製期間才讀得到，所以在這裡算。
            SizeConstraints = new WindowSizeConstraints() { MinimumSize = UiScale.WindowPx(350, 0), MaximumSize = UiScale.WindowPx(700, 3000) };
        }

        public override void OnOpen()
        {
            showDebugDetails = false;
        }

        public override void OnClose()
        {
        }

        public override void Draw()
        {
            UpdateLocalizationCache();

            if (showConfigs)
            {
                DrawConfiguration();
            }
            else
            {
                DrawStatus();
            }
        }

        private void DrawConfiguration()
        {
            ImGui.AlignTextToFramePadding();
            ImGui.Text(locStatus);
            ImGui.SameLine();

            if (ImGuiComponents.IconButton(FontAwesomeIcon.Backward))
            {
                showConfigs = false;
            }

            ImGui.Separator();
            bool hasChanges = false;

            var showSolverHintsInGameCopy = Service.pluginConfig.ShowSolverHintsInGame;
            var showDeckEditHighlightsCopy = Service.pluginConfig.ShowDeckEditHighlights;
            var deckOptimizerCPUCopy = (int)(100 * Service.pluginConfig.DeckOptimizerCPU);

            hasChanges = ImGui.Checkbox(locConfigSolverHints, ref showSolverHintsInGameCopy) || hasChanges;
            hasChanges = ImGui.Checkbox(locConfigDeckEditHighlights, ref showDeckEditHighlightsCopy) || hasChanges;

            ImGui.Spacing();
            ImGui.Text(locConfigOptimizerCPU);
            ImGui.SameLine();
            ImGuiComponents.HelpMarker(locConfigOptimizerCPUHint ?? "");
            ImGui.SameLine();
            int maxProcessors = Math.Max(1, Environment.ProcessorCount);
            int numProcessors = Math.Max(1, (int)(maxProcessors * deckOptimizerCPUCopy * 0.01f));
            ImGui.TextColored(colorInactive, $"({numProcessors} / {maxProcessors})");

            hasChanges = ImGui.SliderInt("##optimizerCPU", ref deckOptimizerCPUCopy, 1, 100, "%d%%") || hasChanges;
            ImGui.SameLine();

            if (hasChanges)
            {
                Service.pluginConfig.ShowSolverHintsInGame = showSolverHintsInGameCopy;
                Service.pluginConfig.ShowDeckEditHighlights = showDeckEditHighlightsCopy;
                Service.pluginConfig.DeckOptimizerCPU = deckOptimizerCPUCopy * 0.01f;
                Service.pluginConfig.Save();
            }

            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Text(locPvpOpponentDeck ?? "PvP opponent deck:");

            DrawPvpDeckConfig();
        }

        private void DrawPvpDeckConfig()
        {
            var cardIds = Service.pluginConfig.PvpOpponentCardIds;
            bool deckChanged = false;

            for (int i = 0; i < 5; i++)
            {
                var card = TriadCardDB.Get().FindById(cardIds[i]);
                string cardName = card != null ? card.Name.GetLocalized() : (locPvpUnknownCard ?? "(unknown)");

                ImGui.Text($"[{i + 1}]");
                ImGui.SameLine();
                ImGui.TextColored(card != null ? colorOk : colorInactive, cardName);
                ImGui.SameLine();

                ImGui.PushID($"pvp_slot_{i}");
                if (ImGui.SmallButton("..."))
                {
                    pvpCardSearchBuf[i] = "";
                    pvpCardSearchFocused[i] = true;
                    ImGui.OpenPopup($"pvp_card_pick_{i}");
                }

                if (ImGui.BeginPopup($"pvp_card_pick_{i}"))
                {
                    if (pvpCardSearchFocused[i])
                    {
                        ImGui.SetKeyboardFocusHere();
                        pvpCardSearchFocused[i] = false;
                    }
                    ImGui.InputText("##search", ref pvpCardSearchBuf[i], 64);

                    var allCards = TriadCardDB.Get().cards;
                    int shown = 0;
                    foreach (var c in allCards)
                    {
                        if (c == null || !c.IsValid()) continue;
                        var name = c.Name.GetLocalized();
                        if (pvpCardSearchBuf[i].Length > 0 && !name.Contains(pvpCardSearchBuf[i], StringComparison.OrdinalIgnoreCase)) continue;
                        if (shown >= 10) { ImGui.TextColored(colorInactive, "..."); break; }

                        if (ImGui.Selectable($"{name} ({c.Sides[(int)ETriadGameSide.Up]}/{c.Sides[(int)ETriadGameSide.Right]}/{c.Sides[(int)ETriadGameSide.Down]}/{c.Sides[(int)ETriadGameSide.Left]})"))
                        {
                            cardIds[i] = c.Id;
                            deckChanged = true;
                            ImGui.CloseCurrentPopup();
                        }
                        shown++;
                    }
                    ImGui.EndPopup();
                }
                ImGui.PopID();
            }

            ImGui.Spacing();
            if (ImGui.SmallButton(locPvpWorstDeck ?? "Worst deck"))
            {
                SetWorstDeck(cardIds);
                deckChanged = true;
            }
            ImGui.SameLine();
            if (ImGui.SmallButton(locPvpClearDeck ?? "Clear"))
            {
                for (int i = 0; i < 5; i++) cardIds[i] = -1;
                deckChanged = true;
            }

            if (deckChanged)
            {
                Service.pluginConfig.Save();
                SolverUtils.solverGame?.RebuildPvPNpc();
            }
        }

        private void SetWorstDeck(int[] cardIds)
        {
            var cards = TriadCardDB.Get().cards;
            var sorted = new System.Collections.Generic.List<TriadCard>();
            foreach (var c in cards)
            {
                if (c != null && c.IsValid())
                    sorted.Add(c);
            }
            sorted.Sort((a, b) =>
            {
                int sumA = a.Sides[(int)ETriadGameSide.Up] + a.Sides[(int)ETriadGameSide.Right] + a.Sides[(int)ETriadGameSide.Down] + a.Sides[(int)ETriadGameSide.Left];
                int sumB = b.Sides[(int)ETriadGameSide.Up] + b.Sides[(int)ETriadGameSide.Right] + b.Sides[(int)ETriadGameSide.Down] + b.Sides[(int)ETriadGameSide.Left];
                return sumA.CompareTo(sumB);
            });
            for (int i = 0; i < 5 && i < sorted.Count; i++)
                cardIds[i] = sorted[i].Id;
        }

        private void DrawStatus()
        {
            if (SolverUtils.solverGame == null)
            {
                return;
            }

            ImGui.AlignTextToFramePadding();
            ImGui.Text(locStatus);
            ImGui.SameLine();

            bool isPvPMatch = (uiReaderGame.status == UIReaderTriadGame.Status.PvPMatch) || (SolverUtils.solverGame.status == SolverGame.Status.FailedToParseNpc);
            var statusDesc =
                isPvPMatch ? locStatusPvPMatch :
                uiReaderGame.HasErrors ? uiReaderGame.status.ToString() :
                SolverUtils.solverGame.HasErrors ? SolverUtils.solverGame.status.ToString() :
                !uiReaderGame.IsVisible ? locStatusNotActive :
                locStatusActive;

            var statusColor =
                isPvPMatch ? colorYellow :
                uiReaderGame.HasErrors || SolverUtils.solverGame.HasErrors ? colorErr :
                colorOk;

            var availRegionWidth = ImGui.GetWindowContentRegionMax().X - ImGui.GetWindowContentRegionMin().X;

            ImGui.TextColored(statusColor, statusDesc);

            if (isPvPMatch)
            {
                ImGui.SameLine(availRegionWidth - (UiScale.Px(80)));
                bool needsConfirm = !uiReaderGame.sideDetectionReliable;
                if (needsConfirm)
                {
                    ImGui.PushStyleColor(ImGuiCol.Button, colorYellow);
                }
                if (ImGuiComponents.IconButton(FontAwesomeIcon.ExchangeAlt))
                {
                    uiReaderGame.ToggleLocalSide();
                }
                if (needsConfirm)
                {
                    ImGui.PopStyleColor();
                }
                if (ImGui.IsItemHovered())
                {
                    ImGui.SetTooltip(needsConfirm ? locSwapSidesConfirm : locSwapSides);
                }
            }

            ImGui.SameLine(availRegionWidth - (UiScale.Px(50)));
            if (ImGuiComponents.IconButton(FontAwesomeIcon.Bug))
            {
                showDebugDetails = !showDebugDetails;
            }
            if (ImGui.IsItemHovered())
            {
                ImGui.SetTooltip(locDebugMode);
            }

            ImGui.SameLine(availRegionWidth - (UiScale.Px(20)));
            if (ImGuiComponents.IconButton(FontAwesomeIcon.Cog))
            {
                showConfigs = true;
                showDebugDetails = false;
            }

            ImGui.Text(locGameData);
            ImGui.SameLine();
            int numCards = TriadCardDB.Get().cards.Count;
            int numNpcs = TriadNpcDB.Get().npcs.Count;
            bool isGameDataMissing = numCards == 0 || numNpcs == 0;
            if (isGameDataMissing)
            {
                ImGui.TextColored(colorErr, locGameDataError);
            }
            else
            {
                ImGui.Text(string.Format(locGameDataLog ?? "", numCards, numNpcs));
            }

            ImGui.Separator();

            // context sensitive part
            if (uiReaderPrep.HasDeckSelectionUI || uiReaderPrep.HasMatchRequestUI)
            {
                if (SolverUtils.solverPreGameDecks != null)
                {
                    var rulesDesc = "--";

                    var npcDesc = (SolverUtils.solverPreGameDecks.preGameNpc != null) ? SolverUtils.solverPreGameDecks.preGameNpc.Name.GetLocalized() : uiReaderPrep.cachedState.npc;
                    if (SolverUtils.solverPreGameDecks.preGameMods.Count > 0)
                    {
                        rulesDesc = "";
                        foreach (var ruleOb in SolverUtils.solverPreGameDecks.preGameMods)
                        {
                            if (rulesDesc.Length > 0) { rulesDesc += ", "; }
                            rulesDesc += ruleOb.GetLocalizedName();
                        }
                    }
                    else
                    {
                        rulesDesc = string.Join(", ", uiReaderPrep.cachedState.rules);
                    }

                    ImGui.Text(locPrepNpc);
                    ImGui.SameLine();
                    ImGui.TextColored(colorYellow, npcDesc);

                    ImGui.Text(locPrepRule);
                    ImGui.SameLine();
                    ImGui.TextColored(colorYellow, rulesDesc);
                }
            }
            else
            {
                ImGui.Text(locGameNpc);
                ImGui.SameLine();
                if (isPvPMatch)
                {
                    var cardIds = Service.pluginConfig?.PvpOpponentCardIds;
                    bool hasOpponentDeck = cardIds != null && System.Array.Exists(cardIds, id => id >= 0);
                    ImGui.TextColored(colorYellow, hasOpponentDeck ? locStatusPvPMatch ?? "PvP" : (locStatusPvPMatch ?? "PvP") + " (" + (locPvpUnknownCard ?? "unknown") + ")");
                }
                else
                {
                    ImGui.TextColored(colorYellow, (SolverUtils.solverGame.currentNpc != null) ? SolverUtils.solverGame.currentNpc.Name.GetLocalized() : "--");
                }

                ImGui.Text(locGameMove);
                ImGui.SameLine();

                if (isGameDataMissing || !Service.pluginConfig.ShowSolverHintsInGame)
                {
                    ImGui.TextColored(colorYellow, locGameMoveDisabled);
                }
                else if (isPvPMatch && SolverUtils.solverGame.pvpNeedsDeckConfig)
                {
                    ImGui.TextColored(colorYellow, locPvpSetDeck ?? "Set opponent deck for hints");
                }
                else if (SolverUtils.solverGame.hasMove)
                {
                    var useColor =
                        (SolverUtils.solverGame.moveWinChance.expectedResult == ETriadGameState.BlueWins) ? colorOk :
                        (SolverUtils.solverGame.moveWinChance.expectedResult == ETriadGameState.BlueDraw) ? colorYellow :
                        colorErr;

                    string humanCard = (SolverUtils.solverGame.moveCard != null) ? SolverUtils.solverGame.moveCard.Name.GetLocalized() : "??";
                    int boardX = SolverUtils.solverGame.moveBoardIdx % 3;
                    int boardY = SolverUtils.solverGame.moveBoardIdx / 3;
                    string? humanBoardX = boardX == 0 ? locBoardX0 : (boardX == 1) ? locBoardX1 : locBoardX2;
                    string? humanBoardY = boardY == 0 ? locBoardY0 : (boardY == 1) ? locBoardY1 : locBoardY2;
                    string? humanBoard = (SolverUtils.solverGame.moveBoardIdx == 4) ? locBoardCenter : $"{humanBoardY}, {humanBoardX}";

                    // 1 based indexing for humans, disgusting
                    ImGui.TextColored(useColor, $"[{SolverUtils.solverGame.moveCardIdx + 1}] {humanCard} => {humanBoard}");
                }
                else if (SolverUtils.solverGame.solveFailed && uiReaderGame.IsVisible)
                {
                    // 對局視窗不在時不顯示：視窗消失不會再送盤面更新，旗標會留著。
                    ImGui.TextColored(colorErr, locGameMoveFailed);
                    if (ImGui.IsItemHovered())
                    {
                        ImGui.SetTooltip(locGameMoveFailedHint);
                    }
                }
                else
                {
                    ImGui.TextColored(colorYellow, "--");
                }

                // PvP: show opponent's move that benefits blue the most
                if (isPvPMatch && SolverUtils.solverGame.hasRedAdvMove)
                {
                    ImGui.Text(locPvpBestRedMove ?? "Best opp.pos:");
                    ImGui.SameLine();

                    var useColor =
                        (SolverUtils.solverGame.redAdvMoveWinChance.expectedResult == ETriadGameState.BlueWins) ? colorOk :
                        (SolverUtils.solverGame.redAdvMoveWinChance.expectedResult == ETriadGameState.BlueDraw) ? colorYellow :
                        colorErr;

                    string humanCard = (SolverUtils.solverGame.redAdvMoveCard != null) ? SolverUtils.solverGame.redAdvMoveCard.Name.GetLocalized() : "??";
                    int boardX = SolverUtils.solverGame.redAdvMoveBoardIdx % 3;
                    int boardY = SolverUtils.solverGame.redAdvMoveBoardIdx / 3;
                    string? humanBoardX = boardX == 0 ? locBoardX0 : (boardX == 1) ? locBoardX1 : locBoardX2;
                    string? humanBoardY = boardY == 0 ? locBoardY0 : (boardY == 1) ? locBoardY1 : locBoardY2;
                    string? humanBoard = (SolverUtils.solverGame.redAdvMoveBoardIdx == 4) ? locBoardCenter : $"{humanBoardY}, {humanBoardX}";

                    ImGui.TextColored(useColor, $"[{SolverUtils.solverGame.redAdvMoveCardIdx + 1}] {humanCard} => {humanBoard}");
                }
            }

            if (showDebugDetails)
            {
                ImGui.Separator();
                ImGui.Spacing();

                DrawDebugDetails();
            }
        }

        private void DrawDebugDetails()
        {
            // mostly for debugging purposes, try avoiding localized texts
            // visualize current uistate 
            if (SolverUtils.solverGame == null || SolverUtils.solverGame.DebugScreenMemory == null)
            {
                return;
            }

            // rules
            ImGui.PushFont(UiBuilder.IconFont);
            ImGui.Text($"{FontAwesomeIcon.Book.ToIconString()}");
            ImGui.PopFont();
            ImGui.SameLine();

            string modDesc = "";
            foreach (var mod in SolverUtils.solverGame.DebugScreenMemory.gameSolver.simulation.modifiers)
            {
                if (modDesc.Length > 0) { modDesc += ", "; }
                modDesc += mod.GetLocalizedName();
            }
            ImGui.TextColored(colorYellow, modDesc);

            // swap card
            ImGui.PushFont(UiBuilder.IconFont);
            ImGui.Text($"{FontAwesomeIcon.ArrowsAltH.ToIconString()}");
            ImGui.PopFont();
            ImGui.SameLine();
            ImGui.Text($"{SolverUtils.solverGame.DebugScreenMemory.swappedBlueCardIdx}");

            // solver chances
            ImGui.PushFont(UiBuilder.IconFont);
            ImGui.Text($"{FontAwesomeIcon.Question.ToIconString()}");
            ImGui.PopFont();
            ImGui.SameLine();
            ImGui.TextUnformatted(SolverUtils.solverGame.moveWinChance.ToString());

            // cards
            const uint colorBlue = 0x80ff9400;
            const uint colorRed = 0x800000ff;
            const uint colorNope = 0x80ffffff;
            const uint colorHidden = 0x8000ffff;
            const uint colorForced = 0x80ffffff;

            var pos = ImGui.GetCursorScreenPos();
            pos.Y += 10;
            orgDrawPosX = pos.X;

            var linePos = new Vector2[3];
            var redDeckOffsetX = 50;

            // - board
            for (int idxY = 0; idxY < 3; idxY++)
            {
                for (int idxX = 0; idxX < 3; idxX++)
                {
                    int cellId = idxX + (idxY * 3);
                    var boardCellOb = SolverUtils.solverGame.DebugScreenMemory.gameState.board[cellId];
                    uint useColor = (boardCellOb == null) ? colorNope :
                        (boardCellOb.owner == ETriadCardOwner.Blue) ? colorBlue :
                        (boardCellOb.owner == ETriadCardOwner.Red) ? colorRed :
                        colorNope;

                    DrawPaddedCardHelper(ref pos, boardCellOb == null ? null : boardCellOb.card, useColor);
                }

                linePos[idxY] = pos;
                DrawPaddedNewline(ref pos);
            }

            // - red: unknown cards
            var redDeckInst = SolverUtils.solverGame.DebugScreenMemory.deckRed;
            var (redKnownCards, redUnknownCards) = SolverUtils.solverGame.GetScreenRedDeckDebug();

            pos = linePos[0] + new Vector2(redDeckOffsetX, 0);
            var posDeckStartX = pos.X;
            DrawPaddedIcon(ref pos, FontAwesomeIcon.Question, colorRed);
            for (int idx = 0; idx < 5; idx++)
            {
                if (idx < redUnknownCards.Count)
                {
                    var cardOb = redUnknownCards[idx];
                    DrawPaddedCardHelper(ref pos, cardOb, cardOb != null && !cardOb.IsValid() ? colorHidden : colorRed);
                }
                else
                {
                    DrawPaddedCardHelper(ref pos, null, colorRed);
                }
            }

            // - red: known cards
            pos = linePos[1] + new Vector2(redDeckOffsetX, 0);
            DrawPaddedIcon(ref pos, FontAwesomeIcon.Check, colorRed);
            for (int idx = 0; idx < 5; idx++)
            {
                if (idx < redKnownCards.Count)
                {
                    var cardOb = redKnownCards[idx];
                    DrawPaddedCardHelper(ref pos, cardOb, cardOb != null && !cardOb.IsValid() ? colorHidden : colorRed);
                }
                else
                {
                    DrawPaddedCardHelper(ref pos, null, colorRed);
                }
            }

            // - red: ui state
            pos = linePos[2] + new Vector2(redDeckOffsetX, 0);
            DrawPaddedIcon(ref pos, FontAwesomeIcon.Eye, colorRed);
            if (SolverUtils.solverGame.DebugScreenState != null)
            {
                for (int idx = 0; idx < 5; idx++)
                {
                    var cardOb = SolverUtils.solverGame.DebugScreenState.redDeck[idx];
                    DrawPaddedCardHelper(ref pos, cardOb, cardOb != null && !cardOb.IsValid() ? colorHidden : colorRed);
                }
            }

            // - blue: known cards
            DrawPaddedNewline(ref pos);
            pos = new Vector2(posDeckStartX, pos.Y + 10);
            DrawPaddedIcon(ref pos, FontAwesomeIcon.Check, colorBlue);
            if (SolverUtils.solverGame.DebugScreenMemory.deckBlue != null)
            {
                int forcedCardIdx = SolverUtils.solverGame.DebugScreenMemory.gameState?.forcedCardIdx ?? -1;
                for (int idx = 0; idx < 5; idx++)
                {
                    var cardOb = SolverUtils.solverGame.DebugScreenMemory.deckBlue.GetCard(idx);
                    DrawPaddedCardHelper(ref pos, cardOb, idx == forcedCardIdx ? colorForced : colorBlue);
                }
            }

            ImGui.Dummy(new Vector2(400, 180));
        }

        private void DrawPaddedCardHelper(ref Vector2 pos, TriadCard? cardOb, uint cellColor)
        {
            const float halfThickness = debugCellPading / 2;
            float totalSize = debugCellSize + debugCellPading * 2;

            var drawList = ImGui.GetWindowDrawList();
            drawList.AddRect(pos + new Vector2(halfThickness, halfThickness),
                pos + new Vector2(totalSize - halfThickness, totalSize - halfThickness),
                cellColor, 0.0f, ImDrawFlags.None, halfThickness * 2);

            if (cardOb != null && cardOb.IsValid())
            {
                var texture = GetCardTexture(cardOb.Id);
                if (texture != null)
                {
                    drawList.AddImage(texture.Handle,
                        pos + new Vector2(debugCellPading, debugCellPading),
                        pos + new Vector2(debugCellPading + debugCellSize, debugCellPading + debugCellSize));
                }
            }
            else
            {
                var textStr = cardOb != null ? "??" : "-";
                var textSize = ImGui.CalcTextSize(textStr);
                drawList.AddText(pos + new Vector2((totalSize - textSize.X) * 0.5f, (totalSize - textSize.Y) * 0.5f), 0xffffffff, textStr);
            }

            pos.X += totalSize;
        }

        private void DrawPaddedIcon(ref Vector2 pos, FontAwesomeIcon icon, uint color)
        {
            float totalSize = debugCellSize + debugCellPading * 2;

            ImGui.PushFont(UiBuilder.IconFont);
            var textStr = icon.ToIconString();
            var textSize = ImGui.CalcTextSize(textStr);
            var drawList = ImGui.GetWindowDrawList();
            drawList.AddText(pos + new Vector2((totalSize - textSize.X) * 0.5f, (totalSize - textSize.Y) * 0.5f), color, textStr);
            ImGui.PopFont();

            pos.X += totalSize;
        }

        private void DrawPaddedNewline(ref Vector2 pos)
        {
            pos.X = orgDrawPosX;
            pos.Y += debugCellSize + debugCellPading * 2;
        }

        private IDalamudTextureWrap? GetCardTexture(int cardId)
        {
            uint iconId = TriadCardDB.GetCardTextureId(cardId);
            GameIconLookup iconLookup = new(iconId);

            var resource = Service.textureProvider.GetFromGameIcon(iconLookup);
            if (resource != null)
            {
                var hasWrap = resource.TryGetWrap(out IDalamudTextureWrap? resultOb, out Exception? ex);
                if (hasWrap)
                {
                    return resultOb;
                }
            }

            return null;
        }
    }
}
