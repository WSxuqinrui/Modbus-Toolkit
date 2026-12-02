using System;
using System.Drawing;
using System.Windows.Forms;

namespace ModbusSimulator
{
    public sealed partial class MainForm
    {
        private readonly Panel displayViewport = new SmoothPanel();

        // 屏幕限制作用于外窗。内容保留缩放后的最小可用尺寸，窄屏通过滚动访问。
        private void AttachDisplayViewport(Control content)
        {
            content.MinimumSize = new Size(920, 640);
            content.Dock = DockStyle.None;
            displayViewport.Dock = DockStyle.Fill;
            displayViewport.Margin = new Padding(0);
            displayViewport.AutoScroll = true;
            displayViewport.Controls.Add(content);
            displayViewport.Layout += delegate {
                // DockStyle.Fill 会阻止 WinForms 对超出视口的内容计算滚动范围。
                displayViewport.AutoScrollMinSize = content.MinimumSize;
                content.Size = new Size(Math.Max(content.MinimumSize.Width, displayViewport.ClientSize.Width),
                    Math.Max(content.MinimumSize.Height, displayViewport.ClientSize.Height));
            };
            Controls.Add(displayViewport);
        }

        private void FitToWorkArea(Rectangle available)
        {
            if (available.Width <= 0 || available.Height <= 0) return;
            int margin = Math.Min(12, Math.Min(available.Width, available.Height) / 20);
            int width = Math.Max(1, available.Width - margin * 2);
            int height = Math.Max(1, available.Height - margin * 2);
            // MinimumSize 是外窗尺寸。先降低限制，再设置 Size，避免 WinForms 将窗口撑出工作区。
            MinimumSize = new Size(Math.Min(MinimumSize.Width, width), Math.Min(MinimumSize.Height, height));
            Control content = displayViewport.Controls[0];
            float scale = content.MinimumSize.Width / 920f;
            Size = new Size(Math.Min(width, (int)Math.Round(1240 * scale)),
                Math.Min(height, (int)Math.Round(860 * scale)));
            Location = new Point(available.Left + (available.Width - Width) / 2,
                available.Top + (available.Height - Height) / 2);
        }
    }
}
