using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;
using FFTriadBuddy;
using System;
using System.Collections.Generic;
using System.Numerics;
using TriadBuddy;

namespace TriadBuddyPlugin
{
    public unsafe class PluginWindowDeckSearch : Window, IDisposable
    {
        private const float WindowContentWidth = 270.0f;

        private readonly UIReaderTriadDeckEdit uiReaderDeckEdit;

        private List<Tuple<TriadCard, GameCardInfo>> listCards = new();
        // Display text per listCards entry, built with the list (and again after a language change) instead of every frame.
        private readonly List<string> listCardDescs = new();
        private bool cardDescsStale;
        private readonly List<int> filteredCards = new();

        private int selectedCardIdx;
        private ImGuiTextFilterPtr searchFilter;

        private int prevNumFiltered;
        private int prevNumCards;

        public PluginWindowDeckSearch(UIReaderTriadDeckEdit uiReaderDeckEdit) : base("Deck Search")
        {
            this.uiReaderDeckEdit = uiReaderDeckEdit;

            this.searchFilter = ImGui.ImGuiTextFilter();
            this.searchFilter.Build();

            uiReaderDeckEdit.OnVisibilityChanged += (_) => UpdateWindowData();
            UpdateWindowData();

            if (Plugin.CurrentLocManager != null)
            {
                Plugin.CurrentLocManager.LocalizationChanged += (_) => { cardDescsStale = true; };
            }

            // doesn't matter will be updated on next draw
            PositionCondition = ImGuiCond.None;
            SizeCondition = ImGuiCond.Always;

            ForceMainWindow = true;
            RespectCloseHotkey = false;
            Flags = ImGuiWindowFlags.NoDecoration |
                //ImGuiWindowFlags.NoResize |
                ImGuiWindowFlags.AlwaysAutoResize |
                ImGuiWindowFlags.NoSavedSettings |
                ImGuiWindowFlags.NoMove |
                //ImGuiWindowFlags.NoMouseInputs |
                ImGuiWindowFlags.NoDocking |
                ImGuiWindowFlags.NoFocusOnAppearing |
                ImGuiWindowFlags.NoNav;

            DisableWindowSounds = true;
        }

        public void Dispose()
        {
            searchFilter.Destroy();
        }

        private void UpdateWindowData()
        {
            bool wasOpen = IsOpen;
            IsOpen = uiReaderDeckEdit.IsVisible;

            if (IsOpen && !wasOpen)
            {
                GameCardDB.Get().Refresh();
                searchFilter.Clear();

                GenerateCardList();
            }
        }

        public void GenerateCardList()
        {
            var cardDB = TriadCardDB.Get();
            var cardInfoDB = GameCardDB.Get();

            listCards.Clear();
            foreach (var card in cardDB.cards)
            {
                if (card != null && card.IsValid())
                {
                    var cardInfo = cardInfoDB.FindById(card.Id);
                    if (cardInfo != null && cardInfo.IsOwned)
                    {
                        listCards.Add(new Tuple<TriadCard, GameCardInfo>(card, cardInfo));
                    }
                }
            }

            if (listCards.Count > 1)
            {
                listCards.Sort((a, b) => a.Item1.SortOrder.CompareTo(b.Item1.SortOrder));
            }

            RebuildCardDescs();
            selectedCardIdx = -1;
        }

        private void RebuildCardDescs()
        {
            cardDescsStale = false;
            listCardDescs.Clear();
            foreach (var (cardOb, _) in listCards)
            {
                listCardDescs.Add($"[{CardUtils.GetOrderDesc(cardOb)}] {CardUtils.GetRarityDesc(cardOb)} {CardUtils.GetUIDesc(cardOb)}");
            }
        }

        public override void PreDraw()
        {
            base.PreDraw();
            // Window 套用時會再乘 GlobalScale；字級要在繪製期間才讀得到，所以在這裡算。
            SizeConstraints = new WindowSizeConstraints() { MinimumSize = UiScale.WindowPx(WindowContentWidth + 20, 0), MaximumSize = UiScale.WindowPx(WindowContentWidth + 20, 1000) };
            Position = new Vector2(uiReaderDeckEdit.cachedState.screenPos.X + uiReaderDeckEdit.cachedState.screenSize.X + 10, uiReaderDeckEdit.cachedState.screenPos.Y);
        }

        public override void Draw()
        {
            searchFilter.Draw("##SearchFilter", UiScale.Px(WindowContentWidth));

            if (cardDescsStale || listCardDescs.Count != listCards.Count)
            {
                RebuildCardDescs();
            }

            filteredCards.Clear();
            if (ImGui.BeginListBox("##cards", new Vector2(UiScale.Px(WindowContentWidth), ImGui.GetTextLineHeightWithSpacing() * 10)))
            {
                for (int idx = 0; idx < listCards.Count; idx++)
                {
                    var (cardOb, cardInfo) = listCards[idx];

                    var itemDesc = listCardDescs[idx];
                    if (searchFilter.PassFilter(itemDesc))
                    {
                        bool isSelected = selectedCardIdx == idx;
                        if (ImGui.Selectable(itemDesc, isSelected))
                        {
                            selectedCardIdx = idx;
                            OnCardSelectionChanged();
                        }

                        if (isSelected)
                        {
                            ImGui.SetItemDefaultFocus();
                        }

                        filteredCards.Add(cardOb.Id);
                    }
                }
                ImGui.EndListBox();
            }

            bool hasFilteredCardsChanges = (prevNumCards != listCards.Count) || (prevNumFiltered != filteredCards.Count);
            bool hasSomeCardsFiltered = (filteredCards.Count > 0) && (filteredCards.Count != listCards.Count);
            if (hasFilteredCardsChanges && hasSomeCardsFiltered && Service.pluginConfig.ShowDeckEditHighlights)
            {
                prevNumCards = listCards.Count;
                prevNumFiltered = filteredCards.Count;

                uiReaderDeckEdit.SetSearchResultHighlight(filteredCards.ToArray());
            }
        }

        private void OnCardSelectionChanged()
        {
            if (selectedCardIdx < 0 || selectedCardIdx >= listCards.Count)
            {
                return;
            }

            var (cardOb, cardInfo) = listCards[selectedCardIdx];
            if (cardOb != null && cardInfo != null)
            {
                var collectionPos = cardInfo.Collection[(int)GameCardCollectionFilter.DeckEditDefault];

                //Dalamud.Logging.Service.logger.Info($"Card selection! {cardOb.Name.GetLocalized()} => page:{collectionPos.PageIndex}, cell:{collectionPos.CellIndex}");
                uiReaderDeckEdit.SetPageAndGridView(collectionPos.PageIndex, collectionPos.CellIndex);

                if (Service.pluginConfig.ShowDeckEditHighlights)
                {
                    uiReaderDeckEdit.SetSearchResultHighlight(new int[] { cardOb.Id });
                }
            }
        }
    }
}
