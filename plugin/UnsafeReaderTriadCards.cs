using FFXIVClientStructs.FFXIV.Client.Game.UI;
using System;
using System.Runtime.InteropServices;

namespace TriadBuddyPlugin
{
    public class UnsafeReaderTriadCards
    {
        public bool HasErrors { get; private set; }

        private delegate byte IsCardOwnedDelegate(IntPtr uiState, ushort cardId);
        private delegate byte IsNpcBeatenDelegate(IntPtr uiState, int triadNpcId);

        private readonly IsCardOwnedDelegate? IsCardOwnedFunc;
        private readonly IsNpcBeatenDelegate? IsNpcBeatenFunc;
        private readonly IntPtr UIStatePtr;

        public unsafe UnsafeReaderTriadCards()
        {
            IntPtr IsCardOwnedPtr = IntPtr.Zero;
            IntPtr IsNpcBeatenPtr = IntPtr.Zero;

            if (Service.sigScanner != null)
            {
                try
                {
                    // IsTriadNpcCompleted(void* uiState, int triadNpcId)
                    //   identified by pretty unique rowId from TripleTriad sheet: 0x230002
                    //   looking for negative of that number (0xFFDCFFFE) gives pretty much only npc access functions (set + get)

                    IsNpcBeatenPtr = Service.sigScanner.ScanText("40 53 48 83 ec 20 8d 82 fe ff dc ff");

                    // IsTriadCardOwned(UIState*, ushort cardId) and the UIState address come from ClientStructs
                    // (UIState.IsTripleTriadCardUnlocked / UIState.Instance), resolved by Dalamud with uniqueness checks;
                    // the old hand-written UIState signature had several hits and took the first one silently.
                    // Instance() throws when unresolved, which lands in the catch below and turns the reader off.
                    IsCardOwnedPtr = (IntPtr)UIState.MemberFunctionPointers.IsTripleTriadCardUnlocked;
                    UIStatePtr = (IntPtr)UIState.Instance();
                }
                catch (Exception ex)
                {
                    Service.logger.Error(ex, "oh noes!");
                }
            }

            HasErrors = (IsNpcBeatenPtr == IntPtr.Zero) || (IsCardOwnedPtr == IntPtr.Zero) || (UIStatePtr == IntPtr.Zero);
            if (!HasErrors)
            {
                IsCardOwnedFunc = Marshal.GetDelegateForFunctionPointer<IsCardOwnedDelegate>(IsCardOwnedPtr);
                IsNpcBeatenFunc = Marshal.GetDelegateForFunctionPointer<IsNpcBeatenDelegate>(IsNpcBeatenPtr);
            }
            else
            {
                Service.logger.Error("Failed to find triad card functions, turning reader off");
            }
        }

        public bool IsCardOwned(int cardId)
        {
            if (HasErrors || cardId <= 0 || cardId > 65535)
            {
                return false;
            }

            return (IsCardOwnedFunc != null) && IsCardOwnedFunc(UIStatePtr, (ushort)cardId) != 0;
        }

        public bool IsNpcBeaten(int npcId)
        {
            if (HasErrors || npcId < 0x230002)
            {
                return false;
            }

            return (IsNpcBeatenFunc != null) && IsNpcBeatenFunc(UIStatePtr, npcId) != 0;
        }

        /*public void TestBeatenNpcs()
        {
            // fixed addr from 5.58
            IntPtr memAddr = UIStatePtr + 0x15d18;

            byte[] flags = Dalamud.Memory.MemoryHelper.ReadRaw(memAddr, 0x70 / 8);
            flags[10 / 8] |= 1 << (10 % 8);
            flags[11 / 8] |= 1 << (11 % 8);
            flags[12 / 8] |= 1 << (12 % 8);

            Dalamud.Memory.MemoryHelper.WriteRaw(memAddr, flags);
        }*/

        /*public void TestOwnedCardBits()
        {
            // fixed addr from 5.58
            IntPtr memAddr = UIStatePtr + 0x15ce5;

            byte[] flags = Dalamud.Memory.MemoryHelper.ReadRaw(memAddr, 0x29);
            flags[70 / 8] |= 1 << (70 % 8);
            flags[71 / 8] |= 1 << (71 % 8);
            flags[72 / 8] |= 1 << (72 % 8);

            Dalamud.Memory.MemoryHelper.WriteRaw(memAddr, flags);
        }*/
    }
}
