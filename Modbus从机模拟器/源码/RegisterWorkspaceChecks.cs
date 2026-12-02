using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

// 使用真实 TCP 回环连接检查在线新增、清空，以及隔离目录内的关闭重开。
internal static class RegisterWorkspaceChecks
{
    private static int checks;
    private static object Field(object value, string name)
    { return value.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).GetValue(value); }
    private static object Property(object value, string name) { return value.GetType().GetProperty(name).GetValue(value, null); }
    private static object Call(object value, string name, params object[] args)
    { return value.GetType().GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance).Invoke(value, args); }
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
    private static void Wait(Func<bool> condition)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (!condition()) { if (watch.ElapsedMilliseconds > 5000) throw new TimeoutException("register workspace wait"); Application.DoEvents(); Thread.Sleep(5); }
    }
    private static byte[] Read(NetworkStream stream, int count)
    {
        byte[] data = new byte[count]; int offset = 0;
        while (offset < count) { int got = stream.Read(data, offset, count - offset); if (got == 0) throw new EndOfStreamException(); offset += got; }
        return data;
    }
    private static byte[] ReadHolding(NetworkStream stream)
    {
        byte[] request = { 0, 1, 0, 0, 0, 6, 1, 3, 0, 0, 0, 1 };
        stream.Write(request, 0, request.Length);
        byte[] header = Read(stream, 7);
        return Read(stream, (header[4] << 8 | header[5]) - 1);
    }
    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);
            Assembly assembly = Assembly.LoadFrom(Path.GetFullPath(args[0]));
            Type type = assembly.GetType("ModbusSimulator.MainForm") ?? assembly.GetType("ModbusMaster.MainForm");
            bool master = type.Namespace == "ModbusMaster";
            string folder = Path.Combine(Path.GetFullPath(args[1]), "RegisterWorkspace-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder); string path = Path.Combine(folder, "layout.json");
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0); listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port; listener.Stop();
            using (Form form = (Form)Activator.CreateInstance(type, new object[] { path }))
            {
                form.Show(); Application.DoEvents();
                Call(form, "SelectTransport", 0);
                ((TextBox)Field(form, "ip")).Text = "127.0.0.1"; ((NumericUpDown)Field(form, "port")).Value = port;
                Array areas = (Array)Field(form, "Areas");
                object bank = Property(form, "Bank");
                // 主机使用真实模拟从机，客户端和从机均从正式程序集创建。
                IDisposable remote = null;
                if (master)
                {
                    Assembly slave = Assembly.LoadFrom(Path.GetFullPath(args[2]));
                    object remoteBank = Activator.CreateInstance(slave.GetType("ModbusSimulator.RegisterBank"));
                    Call(remoteBank, "Set", 2, 0, (ushort)1234); Call(remoteBank, "Set", 2, 3, (ushort)6789);
                    remote = (IDisposable)Activator.CreateInstance(slave.GetType("ModbusSimulator.SimulatorServer"), new object[] { remoteBank, (byte)1, null });
                    Call(remote, "StartTcp", IPAddress.Loopback, port); Call(form, "Connect");
                    Wait(delegate { return (bool)Property(Property(form, "Session"), "IsConnected"); });
                    Call(form, "SetPolling", true);
                }
                else ((Button)Field(form, "toggle")).PerformClick();
                try
                {
                    using (TcpClient client = new TcpClient())
                    {
                        if (!master) { client.Connect(IPAddress.Loopback, port); client.ReceiveTimeout = 2000; Check(ReadHolding(client.GetStream())[0] == 0x83, "empty slave rejects undefined address"); }
                        Call(areas.GetValue(2), "ApplyDefinition", 0, 2);
                        Check((int)Call(bank, "Count", 2) == 2, "online definition is applied");
                        if (master) Wait(delegate { return (ushort)Call(bank, "Get", 2, 0) == 1234; });
                        else { Call(bank, "Set", 2, 0, (ushort)1234); Check(ReadHolding(client.GetStream())[2] == 4, "existing TCP connection reads newly created data"); }
                        Call(areas.GetValue(2), "ApplyDefinition", 0, 4);
                        if (master) Wait(delegate { return (ushort)Call(bank, "Get", 2, 3) == 6789; });
                        Check((ushort)Call(bank, "Get", 2, 0) == 1234, "growing area preserves existing values");
                        for (int area = 0; area < 4; area++) if (area != 2) Call(areas.GetValue(area), "ApplyDefinition", 0, 1);
                        ((Button)Field(form, "clearRegisters")).PerformClick(); Application.DoEvents();
                        for (int area = 0; area < 4; area++) Check((int)Call(bank, "Count", area) == 0, "clear removes live area " + area);
                        if (master) Check((bool)Property(Property(form, "Session"), "IsConnected"), "live clear keeps master connected");
                        else Check(ReadHolding(client.GetStream())[0] == 0x83, "live clear updates existing slave TCP connection");
                        Call(areas.GetValue(2), "ApplyDefinition", 0, 4);
                        if (master) Wait(delegate { return (ushort)Call(bank, "Get", 2, 0) == 1234; });
                        else Call(bank, "Set", 2, 0, (ushort)1234);
                        Check(File.Exists(Path.ChangeExtension(path, ".registers.json")), "definition is saved before closing");
                        object presentation = Field(areas.GetValue(2), "Presentation");
                        Call(presentation, "SetLabel", 0, "压力值", "kPa");
                        object rule = Field(presentation, "DefaultRule");
                        rule.GetType().GetProperty("DataType").SetValue(rule, "Int32", null);
                        rule.GetType().GetProperty("ByteOrder").SetValue(rule, "CDAB", null);
                        rule.GetType().GetProperty("Operand").SetValue(rule, 0.1, null);
                        if (master) Call(form, "Disconnect"); else ((Button)Field(form, "toggle")).PerformClick();
                    }
                    Check(File.ReadAllText(Path.ChangeExtension(path, ".registers.json")).Contains("压力值"), "disconnect saves the latest metadata before application exit");
                    form.Close();
                }
                finally { if (remote != null) remote.Dispose(); }
            }
            using (Form reopened = (Form)Activator.CreateInstance(type, new object[] { path }))
            {
                reopened.Show(); Application.DoEvents();
                object bank = Property(reopened, "Bank"); Array areas = (Array)Field(reopened, "Areas");
                Check((int)Call(bank, "Count", 2) == 4 && (ushort)Call(bank, "Get", 2, 0) == 1234, "reopen restores counts and committed values");
                Check((string)Call(Field(areas.GetValue(2), "Presentation"), "GetName", 0) == "压力值", "reopen restores custom register name");
                Check((string)Call(Field(areas.GetValue(2), "Presentation"), "GetUnit", 0) == "kPa", "reopen restores unit");
                object restoredRule = Field(Field(areas.GetValue(2), "Presentation"), "DefaultRule");
                Check((string)Property(restoredRule, "DataType") == "Int32" && (string)Property(restoredRule, "ByteOrder") == "CDAB" && (double)Property(restoredRule, "Operand") == 0.1, "reopen restores type byte order and formula");
                if (master) Check(!(bool)Property(areas.GetValue(2), "HasFreshData"), "restored values remain marked as cache");
                Check(master ? Property(reopened, "Session") == null : Field(reopened, "server") == null, "reopen restores offline");
                Button clear = (Button)Field(reopened, "clearRegisters"); clear.PerformClick(); Application.DoEvents();
                for (int area = 0; area < 4; area++) Check((int)Call(bank, "Count", area) == 0, "clear removes area " + area);
                Check(((DataGridView)Field(Field(reopened, "Views"), "ListGrid")).RowCount == 0, "clear refreshes list");
                reopened.Close();
            }
            using (Form empty = (Form)Activator.CreateInstance(type, new object[] { path }))
            {
                empty.Show(); Application.DoEvents(); object bank = Property(empty, "Bank");
                for (int area = 0; area < 4; area++) Check((int)Call(bank, "Count", area) == 0, "cleared configuration stays empty after reopen");
                empty.Close();
            }
            string relativeFile = Path.Combine(folder, "relative.json");
            string relative = Uri.UnescapeDataString(new Uri(Path.GetFullPath(".") + Path.DirectorySeparatorChar).MakeRelativeUri(new Uri(relativeFile)).ToString());
            using (Form form = (Form)Activator.CreateInstance(type, new object[] { relative }))
            {
                form.Show(); Application.DoEvents();
                Call(((Array)Field(form, "Areas")).GetValue(2), "ApplyDefinition", 0, 1); form.Close();
            }
            Check(File.Exists(Path.ChangeExtension(relativeFile, ".registers.json")), "relative preference path saves register state");
            using (Form invalid = (Form)Activator.CreateInstance(type, new object[] { "\0" }))
            {
                invalid.Show(); Application.DoEvents(); invalid.Close();
                Check(invalid.IsDisposed, "invalid preference path does not prevent closing");
            }
            Console.WriteLine("PASS register workspace " + checks + " checks"); return 0;
        }
        catch (Exception error) { Console.WriteLine("FAIL " + error); return 1; }
    }
}
