using FFXIVClientStructs.FFXIV.Component.GUI;
using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;
using TriadBuddyPlugin;

namespace MgAl2O4.Utils
{
    // Dalamud.Interface.UIDebug is amazing

    public class GUINodeUtils
    {
        public static unsafe AtkResNode* PickChildNode(AtkResNode* maybeCompNode, int childIdx, int expectedNumChildren)
        {
            if (maybeCompNode != null && (int)maybeCompNode->Type >= 1000)
            {
                // 元件還在載入時 Component／NodeList 可能是 null（NodeListCount 對得上也一樣）。
                var compPtr = ((AtkComponentNode*)maybeCompNode)->Component;
                return PickChildNode(compPtr, childIdx, expectedNumChildren);
            }

            return null;
        }

        public static unsafe AtkResNode* PickChildNode(AtkComponentBase* compPtr, int childIdx, int expectedNumChildren)
        {
            if (compPtr != null && compPtr->UldManager.NodeList != null &&
                compPtr->UldManager.NodeListCount == expectedNumChildren && childIdx >= 0 && childIdx < expectedNumChildren)
            {
                return compPtr->UldManager.NodeList[childIdx];
            }

            return null;
        }

        public static unsafe AtkResNode*[]? GetImmediateChildNodes(AtkResNode* node)
        {
            var listAddr = new List<ulong>();
            if (node != null && node->ChildNode != null)
            {
                listAddr.Add((ulong)node->ChildNode);

                node = node->ChildNode;
                while (node->PrevSiblingNode != null)
                {
                    listAddr.Add((ulong)node->PrevSiblingNode);
                    node = node->PrevSiblingNode;
                }
            }

            return ConvertToNodeArr(listAddr);
        }

        // Same nodes and order as GetImmediateChildNodes, written into a caller-owned list instead of a new array.
        public static unsafe void CollectImmediateChildNodes(AtkResNode* node, List<ulong> output)
        {
            output.Clear();
            if (node != null && node->ChildNode != null)
            {
                output.Add((ulong)node->ChildNode);

                node = node->ChildNode;
                while (node->PrevSiblingNode != null)
                {
                    output.Add((ulong)node->PrevSiblingNode);
                    node = node->PrevSiblingNode;
                }
            }
        }

        // Same nodes and order as GetAllChildNodes, written into a caller-owned list instead of a new array.
        public static unsafe void CollectAllChildNodes(AtkResNode* node, List<ulong> output)
        {
            output.Clear();
            if (node != null)
            {
                RecursiveAppendChildNodes(node, output);
            }
        }

        public static unsafe AtkResNode*[]? GetAllChildNodes(AtkResNode* node)
        {
            if (node != null)
            {
                var list = new List<ulong>();
                RecursiveAppendChildNodes(node, list);

                return ConvertToNodeArr(list);
            }

            return null;
        }

        private static unsafe void RecursiveAppendChildNodes(AtkResNode* node, List<ulong> listAddr)
        {
            if (node != null)
            {
                listAddr.Add((ulong)node);

                // step inside
                if (node->ChildNode != null)
                {
                    RecursiveAppendChildNodes(node->ChildNode, listAddr);

                    AtkResNode* linkNode = node->ChildNode;
                    while (linkNode->PrevSiblingNode != null)
                    {
                        RecursiveAppendChildNodes(linkNode->PrevSiblingNode, listAddr);
                        linkNode = linkNode->PrevSiblingNode;
                    }

                    // no need to check next siblings here?
                }
            }
        }

        private static unsafe AtkResNode*[]? ConvertToNodeArr(List<ulong> listAddr)
        {
            if (listAddr.Count > 0)
            {
                var typedArr = new AtkResNode*[listAddr.Count];
                for (int idx = 0; idx < listAddr.Count; idx++)
                {
                    typedArr[idx] = (AtkResNode*)listAddr[idx];
                }

                return typedArr;
            }

            return null;
        }

        public static unsafe AtkResNode* PickNode(AtkResNode*[]? nodes, int nodeIdx, int expectedNumNodes)
        {
            if (nodes != null && nodes.Length == expectedNumNodes && nodeIdx < expectedNumNodes)
            {
                return nodes[nodeIdx];
            }

            return null;
        }

        public static unsafe AtkResNode* PickNode(List<ulong> nodes, int nodeIdx, int expectedNumNodes)
        {
            if (nodes.Count == expectedNumNodes && nodeIdx < expectedNumNodes)
            {
                return (AtkResNode*)nodes[nodeIdx];
            }

            return null;
        }

        public static unsafe AtkResNode* GetChildNode(AtkResNode* node)
        {
            return node != null ? node->ChildNode : null;
        }

        public static unsafe string? GetNodeTexturePath(AtkResNode* maybeImageNode)
        {
            var texPathPtr = GetNodeTexturePathPtr(maybeImageNode);
            return (texPathPtr == null) ? null : Marshal.PtrToStringAnsi((IntPtr)texPathPtr);
        }

        // NUL-terminated ANSI path inside the game's texture resource, or null; only valid until the game touches the node again.
        public static unsafe byte* GetNodeTexturePathPtr(AtkResNode* maybeImageNode)
        {
            if (maybeImageNode != null && maybeImageNode->Type == NodeType.Image)
            {
                var imageNode = (AtkImageNode*)maybeImageNode;
                var partsList = imageNode->PartsList;
                if (partsList != null && partsList->Parts != null && imageNode->PartId < partsList->PartCount)
                {
                    var textureInfo = partsList->Parts[imageNode->PartId].UldAsset;
                    if (textureInfo != null && textureInfo->AtkTexture.TextureType == TextureType.Resource)
                    {
                        var resource = textureInfo->AtkTexture.Resource;
                        if (resource != null && resource->TexFileResourceHandle != null)
                        {
                            var texFileNameStdString = &resource->TexFileResourceHandle->ResourceHandle.FileName;
                            return texFileNameStdString->Length < 16
                                ? texFileNameStdString->Buffer
                                : texFileNameStdString->BufferPtr;
                        }
                    }
                }
            }

            return null;
        }

        public static unsafe string? GetNodeText(AtkResNode* maybeTextNode)
        {
            var textPtr = GetNodeTextPtr(maybeTextNode);
            return (textPtr == null) ? null : Marshal.PtrToStringUTF8((IntPtr)textPtr);
        }

        // NUL-terminated UTF-8 text of a text node, or null; only valid until the game touches the node again.
        public static unsafe byte* GetNodeTextPtr(AtkResNode* maybeTextNode)
        {
            if (maybeTextNode != null && maybeTextNode->Type == NodeType.Text)
            {
                var textNode = (AtkTextNode*)maybeTextNode;
                return textNode->NodeText.StringPtr;
            }

            return null;
        }

        // 往上走 ParentNode 的上界：正常視窗深度遠低於此，只防節點鏈成環時卡死在迴圈裡。
        public const int MaxParentDepth = 64;

        public static unsafe Vector2 GetNodePosition(AtkResNode* node)
        {
            var pos = new Vector2(node->X, node->Y);
            var par = node->ParentNode;
            for (int depth = 0; par != null && depth < MaxParentDepth; depth++)
            {
                pos *= new Vector2(par->ScaleX, par->ScaleY);
                pos += new Vector2(par->X, par->Y);
                par = par->ParentNode;
            }

            return pos;
        }

        public static unsafe Vector2 GetNodeScale(AtkResNode* node)
        {
            if (node == null) return new Vector2(1, 1);
            var scale = new Vector2(node->ScaleX, node->ScaleY);
            for (int depth = 0; node->ParentNode != null && depth < MaxParentDepth; depth++)
            {
                node = node->ParentNode;
                scale *= new Vector2(node->ScaleX, node->ScaleY);
            }

            return scale;
        }

        public static unsafe (Vector2, Vector2) GetNodePosAndSize(AtkResNode* node)
        {
            if (node != null)
            {
                var pos = GetNodePosition(node);
                var scale = GetNodeScale(node);
                var size = new Vector2(node->Width * scale.X, node->Height * scale.Y);

                return (pos, size);
            }

            return (Vector2.Zero, Vector2.Zero);
        }

#if DEBUG
        private class ParsableNode
        {
            public ulong nodeAddr;
            public string? content;
            public int childIdx;
            public int numChildren;
            public int depth;
            public NodeType type;
            public string? debugPath;
        }

        private static unsafe bool RecursiveAppendParsableChildNodes(AtkResNode* node, int depth, int childIdx, List<ParsableNode> list, string debugPath)
        {
            bool hasParsableChildNodes = false;
            bool hasContent = false;

            if (node != null)
            {
                // check if this node is interesting for parser (empty string is still interesting)
                string? content = GetNodeText(node);
                content = (content != null) ? content : GetNodeTexturePath(node);
                hasContent = (content != null);

                int numChildNodes = 0;
                int insertIdx = list.Count;

                if ((int)node->Type < 1000)
                {
                    // step inside
                    if (node->ChildNode != null)
                    {
                        hasParsableChildNodes = RecursiveAppendParsableChildNodes(node->ChildNode, depth + 1, numChildNodes, list, debugPath + "," + numChildNodes);
                        numChildNodes++;

                        AtkResNode* linkNode = node->ChildNode;

                        while (linkNode->PrevSiblingNode != null)
                        {
                            var hasParsableSibling = RecursiveAppendParsableChildNodes(linkNode->PrevSiblingNode, depth + 1, numChildNodes, list, debugPath + "," + numChildNodes);
                            hasParsableChildNodes = hasParsableChildNodes || hasParsableSibling;
                            linkNode = linkNode->PrevSiblingNode;
                            numChildNodes++;
                        }

                        // no need to check next siblings here?
                    }
                }
                else
                {
                    var compNode = (AtkComponentNode*)node;
                    // 🔴 NodeListCount 非 0 不保證 NodeList 已配置（元件還在載入時就是 null），
                    //    Component 本身也可能還沒建好——上界之外還要判這兩層指標。
                    var compNodeList = compNode->Component != null ? compNode->Component->UldManager.NodeList : null;
                    for (int idx = 0; compNodeList != null && idx < compNode->Component->UldManager.NodeListCount; idx++)
                    {
                        hasParsableChildNodes = RecursiveAppendParsableChildNodes(compNode->Component->UldManager.NodeList[idx], depth + 1, numChildNodes, list, debugPath + "," + numChildNodes);
                        numChildNodes++;
                    }
                }

                if (hasParsableChildNodes || hasContent)
                {
                    list.Insert(insertIdx, new ParsableNode() { nodeAddr = (ulong)node, content = content, childIdx = childIdx, numChildren = numChildNodes, depth = depth, debugPath = debugPath, type = node->Type });
                }
            }

            return hasParsableChildNodes || hasContent;
        }

        public static unsafe void LogParsableNodes(AtkResNode* node)
        {
            var list = new List<ParsableNode>();
            RecursiveAppendParsableChildNodes(node, 0, 0, list, "");

            foreach (var entry in list)
            {
                var prefix = entry.depth > 0 ? new string(' ', entry.depth * 2) : "";
                Service.logger.Info($"{prefix}> '{entry.content}' idx:{entry.childIdx}, children:{entry.numChildren}, type:{entry.type}, addr:{entry.nodeAddr:X}, path:{entry.debugPath}");
            }
        }
#endif // DEBUG
    }
}
