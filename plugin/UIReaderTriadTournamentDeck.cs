using FFTriadBuddy;
using FFXIVClientStructs.FFXIV.Component.GUI;
using MgAl2O4.Utils;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace TriadBuddyPlugin
{
    // Reads candidate cards from the tournament deck builder UI (TripleTriadPickUpDeckSelect).
    // The screen shows 3 groups; the opponent picks one option per group to form their 5-card deck:
    //   Group 1 (root id=6):  3 options × 2 cards each
    //   Group 2 (root id=20): 3 options × 2 cards each
    //   Group 3 (root id=34): 3 options × 1 card  each
    public class UIReaderTriadTournamentDeck : IUIReader
    {
        // [groupIdx][optionIdx] = list of card IDs in that option
        public List<List<int>>[] groups = new List<List<int>>[3];
        // Rule names parsed from the tournament deck selection screen (e.g. ["選拔", "全明牌", "逆轉"])
        public List<string> ruleNames = new();

        public Action? OnCandidatesChanged;
        public Action<bool>? OnAddonVisibilityChanged;

        public UIReaderTriadTournamentDeck()
        {
            for (int i = 0; i < 3; i++)
                groups[i] = new List<List<int>>();
        }

        private IntPtr cachedAddonPtr = IntPtr.Zero;

        // Expected shape of a full read: cards per option in each group (3 options per group).
        private static readonly int[] cardsPerOption = { 2, 2, 1 };
        private const long RereadIntervalMs = 500;
        // 讀不完整時先重讀；過了這段時間仍不完整但有讀到卡，就照讀到的用（形狀假設不成立時不會永遠不出建議）。
        private const long AcceptPartialAfterMs = 3000;

        private bool readPending;
        private long shownAtMs;
        private long nextReadAtMs;
        private bool loggedEmptyRead;

        // True once this window instance's candidates were accepted (changed or not); cleared when the window goes away.
        public bool HasReadCurrentWindow { get; private set; }

        public string GetAddonName() => "TripleTriadPickUpDeckSelect";

        public void OnAddonLost()
        {
            cachedAddonPtr = IntPtr.Zero;
            readPending = false;
            HasReadCurrentWindow = false;
            OnAddonVisibilityChanged?.Invoke(false);
        }

        public void OnAddonShown(IntPtr addonPtr)
        {
            cachedAddonPtr = addonPtr;
            HasReadCurrentWindow = false;
            readPending = true;
            loggedEmptyRead = false;
            shownAtMs = Environment.TickCount64;
            nextReadAtMs = shownAtMs;
            OnAddonVisibilityChanged?.Invoke(true);
            TryReadCandidates(addonPtr);
        }

        public void OnAddonUpdate(IntPtr addonPtr)
        {
            cachedAddonPtr = addonPtr;
            TryReadCandidates(addonPtr);
        }

        private void TryReadCandidates(IntPtr addonPtr)
        {
            if (!readPending)
                return;

            long now = Environment.TickCount64;
            if (now < nextReadAtMs)
                return;

            nextReadAtMs = now + RereadIntervalMs;
            ReadCandidates(addonPtr, now - shownAtMs >= AcceptPartialAfterMs);
        }

        // slot node IDs per group: group0→11,12,13  group1→25,26,27  group2→39,40,41
        private static readonly uint[][] slotIds = { new uint[] { 11, 12, 13 }, new uint[] { 25, 26, 27 }, new uint[] { 39, 40, 41 } };

        // Returns screen position and size of the slot node for the given group and option.
        public unsafe (Vector2 pos, Vector2 size) GetSlotPosAndSize(int groupIdx, int optionIdx)
        {
            var drawAddonPtr = UIReaderScheduler.GetIfStillCurrent(Service.gameGui, GetAddonName(), cachedAddonPtr);
            if (drawAddonPtr == IntPtr.Zero) return (Vector2.Zero, Vector2.Zero);
            var baseNode = (AtkUnitBase*)drawAddonPtr;

            if (groupIdx < 0 || groupIdx >= 3 || optionIdx < 0 || optionIdx >= slotIds[groupIdx].Length)
                return (Vector2.Zero, Vector2.Zero);

            var node = baseNode->GetNodeById(slotIds[groupIdx][optionIdx]);
            if (node == null) return (Vector2.Zero, Vector2.Zero);
            return GUINodeUtils.GetNodePosAndSize(node);
        }

        private unsafe void ReadCandidates(IntPtr addonPtr, bool acceptPartial)
        {
            var baseNode = (AtkUnitBase*)addonPtr;
            if (baseNode == null) return;

            // Rule names are displayed in node[49] (id=3), format: "Rule1/Rule2\n\tRule3"
            var newRuleNames = new List<string>();
            if (baseNode->UldManager.NodeListCount > 49 && baseNode->UldManager.NodeList != null)
            {
                var ruleNode = baseNode->UldManager.NodeList[49];
                if (ruleNode != null && ruleNode->Type == NodeType.Text)
                {
                    var ruleText = GUINodeUtils.GetNodeText(ruleNode) ?? "";
                    foreach (var part in ruleText.Split(new[] { '/', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        var name = part.Trim();
                        if (!string.IsNullOrEmpty(name))
                            newRuleNames.Add(name);
                    }
                }
            }

            // Group 1 (root id=6): pair slots id=11,12,13 → 2 cards each at component index 5 and 6
            var g1 = ReadGroup(baseNode, new uint[] { 11, 12, 13 }, new int[] { 5, 6 });
            // Group 2 (root id=20): pair slots id=25,26,27 → 2 cards each at component index 5 and 6
            var g2 = ReadGroup(baseNode, new uint[] { 25, 26, 27 }, new int[] { 5, 6 });
            // Group 3 (root id=34): single slots id=39,40,41 → 1 card each at component index 4
            var g3 = ReadGroup(baseNode, new uint[] { 39, 40, 41 }, new int[] { 4 });

            // 不完整的讀取不觸發、不存檔，免得蓋掉上次存下的候選；視窗開著時照間隔重讀。
            int numRead = CountCards(g1) + CountCards(g2) + CountCards(g3);
            bool complete = IsCompleteGroup(g1, cardsPerOption[0]) && IsCompleteGroup(g2, cardsPerOption[1]) && IsCompleteGroup(g3, cardsPerOption[2]);
            if (!complete)
            {
                if (numRead == 0 || !acceptPartial)
                {
                    if (numRead == 0 && acceptPartial && !loggedEmptyRead)
                    {
                        loggedEmptyRead = true;
                        Service.logger.Information("[TournamentDeck] No candidate cards readable yet, still retrying while the window is open");
                    }
                    return;
                }

                Service.logger.Information($"[TournamentDeck] Using partial read after retries: {CountCards(g1)} + {CountCards(g2)} + {CountCards(g3)} cards");
            }

            readPending = false;
            HasReadCurrentWindow = true;

            bool rulesChanged = !newRuleNames.SequenceEqual(ruleNames);
            bool cardsChanged = !GroupsEqual(groups[0], g1) || !GroupsEqual(groups[1], g2) || !GroupsEqual(groups[2], g3);

            ruleNames = newRuleNames;
            groups[0] = g1;
            groups[1] = g2;
            groups[2] = g3;

            if (cardsChanged || rulesChanged)
            {
                Service.logger.Info($"[TournamentDeck] Read {CountCards(g1)} + {CountCards(g2)} + {CountCards(g3)} cards, rules: [{string.Join(", ", ruleNames)}]");
                OnCandidatesChanged?.Invoke();
            }
        }

        private unsafe List<List<int>> ReadGroup(AtkUnitBase* baseNode, uint[] slotNodeIds, int[] cardComponentIndices)
        {
            var result = new List<List<int>>();
            foreach (var slotId in slotNodeIds)
            {
                var slotNode = baseNode->GetNodeById(slotId);
                // 只有元件節點（Type >= 1000）才有 Component；不是就當空槽，不把節點後面的記憶體當指標讀。
                if (slotNode == null || (int)slotNode->Type < 1000) { result.Add(new List<int>()); continue; }

                var slotComp = ((AtkComponentNode*)slotNode)->Component;
                if (slotComp == null || slotComp->UldManager.NodeList == null) { result.Add(new List<int>()); continue; }

                var cards = new List<int>();
                foreach (var ci in cardComponentIndices)
                {
                    if (ci >= slotComp->UldManager.NodeListCount) continue;
                    var cardCompNode = slotComp->UldManager.NodeList[ci];
                    if (cardCompNode == null || (int)cardCompNode->Type < 1000) continue;

                    int cardId = ReadCardIdFromComponent((AtkComponentNode*)cardCompNode);
                    if (cardId > 0) cards.Add(cardId);
                }
                result.Add(cards);
            }
            return result;
        }

        // Inside a card component (type=1006), NodeList[3] is the icon image node (id=20).
        // Texture path is "ui/icon/087000/087XXX.tex"; the file number minus 87000 is the card ID.
        private unsafe int ReadCardIdFromComponent(AtkComponentNode* cardCompNode)
        {
            var comp = cardCompNode->Component;
            if (comp == null || comp->UldManager.NodeList == null || comp->UldManager.NodeListCount < 4) return -1;
            var iconNode = comp->UldManager.NodeList[3];
            var texPath = GUINodeUtils.GetNodeTexturePath(iconNode);
            return ParseCardIdFromIconPath(texPath, TriadCardDB.Get().cards.Count);
        }

        // "ui/icon/087000/087403.tex" and the high-res "ui/icon/087000/087403_hr1.tex" both map to 403.
        public static int ParseCardIdFromIconPath(string? texPath, int cardIdLimit)
        {
            if (texPath == null) return -1;
            int lastSlash = texPath.LastIndexOf('/');
            if (lastSlash < 0) return -1;
            var filename = texPath.AsSpan(lastSlash + 1);
            if (!filename.EndsWith(".tex")) return -1;
            int numDigits = 0;
            while (numDigits < filename.Length && char.IsAsciiDigit(filename[numDigits])) numDigits++;
            if (numDigits == 0 || !int.TryParse(filename[..numDigits], out int iconNum)) return -1;
            int cardId = iconNum - 87000;
            return (cardId > 0 && cardId < cardIdLimit) ? cardId : -1;
        }

        private static bool IsCompleteGroup(List<List<int>> group, int cardsPerOptionInGroup)
        {
            if (group.Count != 3) return false;
            foreach (var opt in group)
                if (opt.Count != cardsPerOptionInGroup) return false;
            return true;
        }

        // Collect all unique candidate card IDs across all groups and options.
        public List<int> GetAllCandidateCardIds()
        {
            var result = new List<int>();
            foreach (var group in groups)
                foreach (var option in group)
                    foreach (var id in option)
                        if (!result.Contains(id)) result.Add(id);
            return result;
        }

        private static bool GroupsEqual(List<List<int>> a, List<List<int>> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (a[i].Count != b[i].Count) return false;
                for (int j = 0; j < a[i].Count; j++)
                    if (a[i][j] != b[i][j]) return false;
            }
            return true;
        }

        private static int CountCards(List<List<int>> g)
        {
            int n = 0;
            foreach (var opt in g) n += opt.Count;
            return n;
        }
    }
}
