using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

// 对真实发行程序集检查小屏幕可达性和空白启动，避免只验证设计器尺寸。
internal static class DisplayCompatibilityChecks
{
    private static int checks;
    private static object Field(object value, string name)
    {
        return value.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).GetValue(value);
    }
    private static object Call(object value, string name, params object[] args)
    {
        return value.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(value, args);
    }
    private static void Check(bool value, string description)
    {
        if (!value) throw new Exception(description);
        checks++;
    }
    private static void Pump() { Application.DoEvents(); Application.DoEvents(); }

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            Environment.SetEnvironmentVariable("MODBUS_DISABLE_UI_STATE", "1");
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Assembly assembly = Assembly.LoadFrom(Path.GetFullPath(args[0]));
            Type type = assembly.GetType("ModbusSimulator.MainForm") ?? assembly.GetType("ModbusMaster.MainForm");
            foreach (float factor in new float[] { 1f, 1.25f, 1.5f, 1.75f, 2f })
            {
                using (Form form = (Form)Activator.CreateInstance(type))
                {
                    form.Show(); Pump();
                    object bank = type.GetProperty("Bank").GetValue(form, null);
                    Array areas = (Array)Field(form, "Areas");
                    for (int area = 0; area < 4; area++)
                    {
                        Check((int)Call(bank, "Count", area) == 0, "fresh launch must have zero registers in area " + area);
                        Check(((NumericUpDown)Field(areas.GetValue(area), "CountInput")).Value == 0, "quantity control must show zero");
                    }
                    Control views = (Control)Field(form, "Views");
                    ComboBox mode = (ComboBox)Field(form, "displayMode");
                    for (int display = 0; display < 5; display++) { mode.SelectedIndex = display; Pump(); }
                    Check(form.WindowState == FormWindowState.Normal, "empty floating view must keep main window accessible");
                    Check(((DataGridView)Field(views, "ListGrid")).RowCount == 0, "fresh list must be empty");
                    mode.SelectedIndex = 0;
                    // 配置中的有效数量和值必须仍可恢复。
                    Call(areas.GetValue(2), "ApplyDefinition", 100, 4);
                    Call(bank, "Set", 2, 100, (ushort)1234);
                    object configuration = Call(form, "CaptureConfiguration");
                    Call(areas.GetValue(2), "ApplyDefinition", 0, 0);
                    Call(form, "ApplyConfiguration", configuration);
                    bank = type.GetProperty("Bank").GetValue(form, null);
                    Check((int)Call(bank, "Count", 2) == 4 && (ushort)Call(bank, "Get", 2, 100) == 1234, "existing configuration restores counts and values");

                    form.Scale(new SizeF(factor, factor)); Pump();
                    foreach (Rectangle available in new Rectangle[] {
                        new Rectangle(0, 0, 1366, 728), new Rectangle(0, 0, 1024, 728),
                        new Rectangle(-1280, 40, 1280, 680), new Rectangle(0, 0, 800, 560) })
                    {
                        Call(form, "FitToWorkArea", available); Pump();
                        Check(available.Contains(form.Bounds), "window must fit work area at scale " + factor + ": " + form.Bounds);
                        ScrollableControl viewport = (ScrollableControl)Field(form, "displayViewport");
                        Check(viewport.ClientSize.Width > 0 && viewport.ClientSize.Height > 0, "viewport must remain available");
                        Control root = viewport.Controls[0];
                        Check(root.Width >= root.MinimumSize.Width && root.Height >= root.MinimumSize.Height, "content keeps usable layout size");
                        Button rawToggle = (Button)Field(form, "RawSendToggle");
                        viewport.ScrollControlIntoView(rawToggle); Pump();
                        Check(viewport.RectangleToScreen(viewport.ClientRectangle).IntersectsWith(rawToggle.RectangleToScreen(rawToggle.ClientRectangle)), "bottom section can be scrolled into view scale=" + factor + " work=" + available + " viewport=" + viewport.ClientRectangle + " scroll=" + viewport.AutoScrollPosition + " root=" + root.Bounds + " raw=" + rawToggle.RectangleToScreen(rawToggle.ClientRectangle) + " screen=" + viewport.RectangleToScreen(viewport.ClientRectangle));
                        Button sidebar = (Button)Field(form, "SidebarToggle");
                        sidebar.PerformClick(); Pump(); sidebar.PerformClick(); Pump();
                        Check(available.Contains(form.Bounds), "folding sidebar must keep window inside work area");
                        Control tools = sidebar.Parent;
                        foreach (Control tool in tools.Controls)
                            if (tool.Visible) Check(tools.ClientRectangle.Contains(tool.Bounds), "view toolbar wraps without clipping at scale " + factor);
                        Control sender = (Control)Field(form, "rawSender");
                        Control send = (Control)Field(sender, "SendButton");
                        viewport.ScrollControlIntoView(send); Pump();
                        Check(viewport.RectangleToScreen(viewport.ClientRectangle).Contains(send.RectangleToScreen(send.ClientRectangle)), "send action can be fully scrolled into view");
                        if (args.Length > 1 && factor == 1.5f && available.Width == 1024)
                        {
                            Directory.CreateDirectory(args[1]);
                            using (Bitmap image = new Bitmap(form.Width, form.Height))
                            {
                                form.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
                                image.Save(Path.Combine(args[1], type.Namespace + "-150-small-bottom.png"));
                                viewport.AutoScrollPosition = Point.Empty; mode.SelectedIndex = 4; Pump();
                                form.DrawToBitmap(image, new Rectangle(Point.Empty, image.Size));
                                image.Save(Path.Combine(args[1], type.Namespace + "-150-small-top.png"));
                            }
                            mode.SelectedIndex = 0;
                        }
                    }
                    form.Close();
                }
            }
            Console.WriteLine("PASS display compatibility " + checks + " checks");
            return 0;
        }
        catch (Exception error) { Console.WriteLine("FAIL " + error); return 1; }
    }
}
