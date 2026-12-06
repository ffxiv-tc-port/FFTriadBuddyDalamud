using Dalamud.Bindings.ImGui;
using FFXIVClientStructs.FFXIV.Component.GUI;
using MgAl2O4.Utils;
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;

namespace TriadBuddyPlugin
{
    public class UIReaderTriadDeckEdit : IUIReader
    {
        [StructLayout(LayoutKind.Explicit, Size = 0xDA0)]
        private unsafe struct AddonTriadDeckEdit
        {
            [FieldOffset(0x0)] public AtkUnitBase AtkUnitBase;

            [FieldOffset(0xD90)] public byte PageIndex;                 // ignores writes
            [FieldOffset(0xD94)] public byte PageIndex2;                // ignores writes
            [FieldOffset(0xD98)] public byte CardIndex;                 // ignores writes
        }

        public UIStateTriadDeckEdit cachedState = new();
        public UnsafeReaderTriadDeck? unsafeDeck;
        public Action<bool>? OnVisibilityChanged;

        public bool IsVisible { get; private set; }

        private float searchSyncBlinkRemaining;
        private bool isOptimizerActive;

        private List<string> highlightTexPaths = new();

        // Node addresses are this frame's only: filled by CollectCardImageNodes and cleared after use.
        private readonly List<ulong> nodesL0 = new();
        private readonly List<ulong> nodesCards = new();
        private readonly NativeStringSlots cardTexturePaths = new(isAnsi: true);

        public string GetAddonName()
        {
            return "GSInfoEditDeck";
        }

        public void OnAddonLost()
        {
            IsVisible = false;
            OnVisibilityChanged?.Invoke(false);
        }

        public void OnAddonShown(IntPtr addonPtr)
        {
            IsVisible = true;
            OnVisibilityChanged?.Invoke(true);
        }

        public unsafe void OnAddonUpdate(IntPtr addonPtr)
        {
            var addon = (AddonTriadDeckEdit*)addonPtr;
            var hasHighlights = isOptimizerActive;

            if (searchSyncBlinkRemaining > 0)
            {
                var deltaTime = ImGui.GetIO().DeltaTime;
                searchSyncBlinkRemaining -= deltaTime;
                hasHighlights = true;
            }

            // root, 14 children (sibling scan)
            //     [9] res node, card icon grid + fancy stuff
            //         [0] res node, just card icon grid
            //             [x] DragDrop components for each card, 3 children on node list
            //                 [2] icon component, 7 children on node list
            //                     [0] image node

            CollectCardImageNodes(addon);
            for (int idx = 0; idx < nodesCards.Count; idx++)
            {
                var nodeImage = (AtkResNode*)nodesCards[idx];
                if (!hasHighlights)
                {
                    // no optimizer: reset highlights
                    nodeImage->MultiplyBlue = 100;
                    nodeImage->MultiplyRed = 100;
                    nodeImage->MultiplyGreen = 100;
                }
                else
                {
                    var texPath = cardTexturePaths.Read(idx, GUINodeUtils.GetNodeTexturePathPtr(nodeImage)) ?? "";
                    bool shouldHighlight = IsCardTexPathMatching(texPath);
                    byte colorV = (byte)(shouldHighlight ? 100 : 25);

                    nodeImage->MultiplyBlue = colorV;
                    nodeImage->MultiplyRed = colorV;
                    nodeImage->MultiplyGreen = colorV;
                }
            }
            nodesCards.Clear();

            (cachedState.screenPos, cachedState.screenSize) = GUINodeUtils.GetNodePosAndSize(addon->AtkUnitBase.RootNode);
            cachedState.pageIndex = addon->PageIndex;
            cachedState.cardIndex = addon->CardIndex;
        }

        // Fills nodesCards with this frame's card icon image nodes (same walk and order as the per-frame update).
        private unsafe void CollectCardImageNodes(AddonTriadDeckEdit* addon)
        {
            GUINodeUtils.CollectImmediateChildNodes(addon->AtkUnitBase.RootNode, nodesL0);
            var nodeA = GUINodeUtils.PickNode(nodesL0, 9, 14);
            var nodeB = GUINodeUtils.GetChildNode(nodeA);
            GUINodeUtils.CollectImmediateChildNodes(nodeB, nodesCards);
            nodesL0.Clear();

            int numImages = 0;
            for (int idx = 0; idx < nodesCards.Count; idx++)
            {
                var nodeE = GUINodeUtils.PickChildNode((AtkResNode*)nodesCards[idx], 2, 3);
                var nodeImage = GUINodeUtils.PickChildNode(nodeE, 0, 7);
                if (nodeImage != null)
                {
                    nodesCards[numImages++] = (ulong)nodeImage;
                }
            }
            nodesCards.RemoveRange(numImages, nodesCards.Count - numImages);
        }

        // 卸載時在框架執行緒呼叫：亮顯會把卡圖變暗，插件不在之後沒人改回來，所以這裡寫回 100。
        // 位址當場重查，視窗不在或不可見就什麼都不做。
        public unsafe void ResetHighlightsForUnload()
        {
            IntPtr addonPtr = Service.gameGui.GetAddonByName(GetAddonName(), 1);
            var addon = (AddonTriadDeckEdit*)addonPtr;
            if (addon == null || addon->AtkUnitBase.RootNode == null || !addon->AtkUnitBase.IsVisible)
            {
                return;
            }

            CollectCardImageNodes(addon);
            foreach (var nodeAddr in nodesCards)
            {
                var nodeImage = (AtkResNode*)nodeAddr;
                nodeImage->MultiplyBlue = 100;
                nodeImage->MultiplyRed = 100;
                nodeImage->MultiplyGreen = 100;
            }
            nodesCards.Clear();
        }

        public void OnDeckOptimizerVisible(bool isVisible)
        {
            isOptimizerActive = isVisible;
            highlightTexPaths.Clear();
        }

        public void SetHighlightedCards(int[]? cardIds)
        {
            highlightTexPaths.Clear();
            if (cardIds != null)
            {
                foreach (int cardId in cardIds)
                {
                    // see TriadCardDB.FindByTexture for details on patterns
                    var pathPattern = string.Format("088000/{0:D6}", FFTriadBuddy.TriadCardDB.GetCardIconTextureId(cardId));
                    highlightTexPaths.Add(pathPattern);
                }
            }
        }

        private bool IsCardTexPathMatching(string texPath)
        {
            foreach (var pathPattern in highlightTexPaths)
            {
                if (texPath.Contains(pathPattern))
                {
                    return true;
                }
            }

            return false;
        }

        public void SetSearchResultHighlight(int[] cardIds)
        {
            if (!isOptimizerActive)
            {
                SetHighlightedCards(cardIds);
                searchSyncBlinkRemaining = 1.0f;
            }
        }

        public unsafe bool SetPageAndGridView(int pageIndex, int cellIndex)
        {
            // doesn't really belong to a ui "reader", but won't be making a class just for calling one function

            // basic sanity checks on values before writing them to memory
            // this will NOT be enough when filters are active!
            if (pageIndex < 0 || pageIndex >= GameCardDB.MaxGridPages || cellIndex < 0 || cellIndex >= GameCardDB.MaxGridCells)
            {
                return false;
            }

            // agentPtr is NOT available through deck edit addon here
            // use GSInfoCardDeck instead

            IntPtr addonPtr = Service.gameGui.GetAddonByName(GetAddonName(), 1);
            IntPtr agentPtr = Service.gameGui.FindAgentInterface("GSInfoCardDeck");
            if (agentPtr == IntPtr.Zero)
            {
                agentPtr = UIReaderTriadCardList.LoadFailsafeAgent();
            }

            if (addonPtr != IntPtr.Zero && agentPtr != IntPtr.Zero)
            {
                OnAddonShown(addonPtr);

                var addon = (AddonTriadDeckEdit*)addonPtr;
                var agent = (UIReaderTriadCardList.AgentTriadCardList*)agentPtr;

                // reset all filters, otherwise page/card won't be correct
                agent->FilterDeckTypeRarity = 0;
                agent->FilterDeckSides = 0;
                agent->FilterDeckSorting = 0;
                agent->FilterMode = 0;

                agent->PageIndex = (byte)pageIndex;

                unsafeDeck?.RefreshUI(agentPtr);
                unsafeDeck?.SetSelectedCard(addonPtr, cellIndex);

                return true;
            }

            return false;
        }
    }

    public class UIStateTriadDeckEdit
    {
        public Vector2 screenPos;
        public Vector2 screenSize;

        public byte pageIndex;
        public byte cardIndex;
    }
}
