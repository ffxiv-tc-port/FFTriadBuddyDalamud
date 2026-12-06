using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Component.GUI;
using System;
using System.Collections.Generic;
using TriadBuddyPlugin;

namespace MgAl2O4.Utils
{
    public interface IUIReader
    {
        string GetAddonName();
        void OnAddonLost();
        void OnAddonShown(IntPtr addonPtr);
        void OnAddonUpdate(IntPtr addonPtr);
    }

    public class UIReaderScheduler
    {
        private class AddonInfo
        {
            public string? name;
            public IUIReader? reader;
            public bool isActive;

            public IntPtr addonPtr;
            // Last reader failure already logged for this window instance; cleared when the window goes away.
            public string? loggedFailure;
        }

        private enum ReaderCall { Lost, Shown, Update }

        private readonly IGameGui gameGui;
        private readonly List<AddonInfo> addons = new();

        private const float slowCheckInterval = 0.5f;
        private float slowCheckRemaining = 0.0f;
        private bool hasActiveAddons = false;

        public UIReaderScheduler(IGameGui gameGui)
        {
            this.gameGui = gameGui;
        }

        public void AddObservedAddon(IUIReader uiReader)
        {
            addons.Add(new AddonInfo() { name = uiReader.GetAddonName(), reader = uiReader });
        }

        public void Update(float deltaSeconds)
        {
            if (gameGui != null)
            {
                // slow check: look for newly created addons - would be nice to change to event driven
                slowCheckRemaining -= deltaSeconds;
                if (slowCheckRemaining <= 0.0f)
                {
                    slowCheckRemaining = slowCheckInterval;

                    foreach (var addon in addons)
                    {
                        if (!addon.isActive)
                        {
                            if (addon.name == null || addon.reader == null)
                            {
                                continue;
                            }

                            var addonPtr = GetAddonPtrIfValid(addon.name);
                            if (addonPtr != IntPtr.Zero)
                            {
                                addon.addonPtr = addonPtr;
                                addon.isActive = true;
                                hasActiveAddons = true;

                                InvokeReader(addon, ReaderCall.Shown, addonPtr);
                            }
                        }
                    }
                }

                // every tick: update & look for lost addons
                // 每個 reader 各自接例外：一個擲例外不影響其他 reader，該 reader 下一幀照樣重試；
                // hasActiveAddons 在迴圈跑完後依各視窗的 isActive 重算。
                if (hasActiveAddons)
                {
                    bool anyActive = false;
                    foreach (var addon in addons)
                    {
                        if (addon.isActive)
                        {
                            if (addon.name == null || addon.reader == null)
                            {
                                continue;
                            }

                            var addonPtr = GetAddonPtrIfValid(addon.name);
                            if (addonPtr != addon.addonPtr)
                            {
                                addon.isActive = false;
                                InvokeReader(addon, ReaderCall.Lost, IntPtr.Zero);
                                addon.loggedFailure = null;

                                if (addonPtr != IntPtr.Zero)
                                {
                                    addon.isActive = true;
                                    InvokeReader(addon, ReaderCall.Shown, addonPtr);
                                }
                            }

                            addon.addonPtr = addonPtr;
                            if (addonPtr != IntPtr.Zero)
                            {
                                InvokeReader(addon, ReaderCall.Update, addonPtr);
                            }

                            anyActive |= addon.isActive;
                        }
                    }

                    hasActiveAddons = anyActive;
                }
            }
        }

        private static void InvokeReader(AddonInfo addon, ReaderCall call, IntPtr addonPtr)
        {
            try
            {
                switch (call)
                {
                    case ReaderCall.Lost: addon.reader!.OnAddonLost(); break;
                    case ReaderCall.Shown: addon.reader!.OnAddonShown(addonPtr); break;
                    default: addon.reader!.OnAddonUpdate(addonPtr); break;
                }
            }
            catch (Exception ex)
            {
                // 同一個視窗同一種失敗只記一次，免得每幀洗 log。
                var failure = call + ":" + ex.GetType().FullName;
                if (addon.loggedFailure != failure)
                {
                    addon.loggedFailure = failure;
                    Service.logger.Error(ex, $"ui reader {addon.name} {call} failed, retrying every frame (same failure is logged once)");
                }
            }
        }

        // Update 快取的視窗位址到同一幀的 Draw 之前可能已被遊戲釋放；Draw 端解參前一律經過這裡，
        // 回 0＝已不是同一個視窗，呼叫端不畫。只比位址、不比可見度（隱藏不影響記憶體安全）。
        public static IntPtr GetIfStillCurrent(IGameGui? gameGui, string name, IntPtr cachedAddonPtr)
        {
            if (cachedAddonPtr == IntPtr.Zero || gameGui == null)
            {
                return IntPtr.Zero;
            }

            return KeepIfSame(cachedAddonPtr, gameGui.GetAddonByName(name, 1));
        }

        public static IntPtr KeepIfSame(IntPtr cachedAddonPtr, IntPtr liveAddonPtr)
        {
            return (cachedAddonPtr != IntPtr.Zero && cachedAddonPtr == liveAddonPtr) ? cachedAddonPtr : IntPtr.Zero;
        }

        private unsafe IntPtr GetAddonPtrIfValid(string name)
        {
            IntPtr addonPtr = (gameGui == null) ? IntPtr.Zero : gameGui.GetAddonByName(name, 1);
            if (addonPtr != IntPtr.Zero)
            {
                var baseNode = (AtkUnitBase*)addonPtr;
                if (baseNode->RootNode != null && baseNode->RootNode->IsVisible())
                {
                    return addonPtr;
                }
            }

            return IntPtr.Zero;
        }
    }
}
