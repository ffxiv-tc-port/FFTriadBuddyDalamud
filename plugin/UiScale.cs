using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using System.Numerics;

namespace TriadBuddyPlugin
{
    /// <summary>
    /// 寫死的設計像素依目前字級換算：值 × <c>ImGui.GetFontSize()</c> ÷ Dalamud 出廠字級（16px）。
    /// <c>GetFontSize()</c> 已含全域縮放，所以不再乘 GlobalScale；出廠字級時 <c>Px(x)</c>＝x×GlobalScale。
    /// 只在繪製期間呼叫（量的是當下推入的字型），不可寫進 static 初始式；負值（-1＝填滿）不要傳進來。
    /// </summary>
    public static class UiScale
    {
        // 不用 UiBuilder.DefaultFontSizePx：那是使用者改過的字級，當分母會抵銷放大。
        private const float FactoryFontSizePx = 16f;

        public static float Px(float designPixels) => designPixels * ImGui.GetFontSize() / FactoryFontSizePx;

        public static Vector2 Px(float designX, float designY) => new(Px(designX), Px(designY));

        /// <summary>
        /// 給 Dalamud Window 的 Size／SizeConstraints：Window 套用時會再乘 GlobalScale，這裡先除掉。
        /// 要在 PreDraw 呼叫（建構子不在繪製期間、沒有字級可讀）。
        /// </summary>
        public static Vector2 WindowPx(float designX, float designY) => Px(designX, designY) / ImGuiHelpers.GlobalScale;
    }
}
