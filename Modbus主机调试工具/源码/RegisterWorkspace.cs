using System;
using System.IO;
using System.Windows.Forms;

namespace ModbusMaster
{
    public sealed partial class MainForm
    {
        private readonly Button clearRegisters = Ui.Button("清空所有寄存器", 180, false);
        private bool registerStateReady, changingRegisterState;
        private string RegisterStatePath
        {
            get { return String.IsNullOrEmpty(uiLayoutPath) ? null : Path.ChangeExtension(uiLayoutPath, ".registers.json"); }
        }

        private void InitializeRegisterWorkspace()
        {
            clearRegisters.Name = "clearRegisters";
            clearRegisters.CausesValidation = false;
            clearRegisters.Click += delegate { ClearAllRegisters(); };
            foreach (AreaPanel panel in Areas)
                panel.DefinitionChanged += delegate { if (registerStateReady && !changingRegisterState) SaveRegisterWorkspace(); };
        }

        private SimulatorConfiguration CaptureRegisterWorkspace()
        {
            // 只取已提交的值，关闭窗口时不会通过提交编辑框触发主机写设备。
            SimulatorConfiguration config = SimulatorConfiguration.Capture(bank);
            config.CardOrder = Views.Cards.CustomOrder;
            foreach (AreaPanel panel in Areas)
            {
                AreaConfiguration area = config.Areas[panel.Area];
                area.DefaultRule = AreaPresentation.Copy(panel.Presentation.DefaultRule);
                area.ItemRules = panel.Presentation.Export(); area.ItemLabels = panel.Presentation.ExportLabels();
            }
            config.Validate(); return config;
        }

        private void SaveRegisterWorkspace()
        {
            if (!registerStateReady || changingRegisterState || String.IsNullOrEmpty(uiLayoutPath)) return;
            try
            {
                string destination = Path.GetFullPath(RegisterStatePath);
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                CaptureRegisterWorkspace().Save(destination);
            }
            catch (Exception error) { AddLog("寄存器配置保存失败：" + error.Message); }
        }

        private void RestoreRegisterWorkspace()
        {
            changingRegisterState = true;
            try
            {
                if (RegisterStatePath == null || !File.Exists(RegisterStatePath)) return;
                SimulatorConfiguration config = SimulatorConfiguration.Load(RegisterStatePath);
                RegisterBank replacement = config.CreateBank();
                bank = replacement;
                foreach (AreaPanel panel in Areas) { panel.Presentation.Import(config.Areas[panel.Area]); panel.Reload(bank); }
                Views.Cards.CustomOrder = config.CardOrder; Views.Reload();
                MarkCached("配置快照，尚未读取"); UpdateControls();
                AddLog("上次寄存器配置已恢复。");
            }
            catch (Exception error) { AddLog("寄存器配置恢复失败：" + error.Message); }
            finally { changingRegisterState = false; registerStateReady = true; }
        }

        public void ClearAllRegisters()
        {
            changingRegisterState = true;
            try
            {
                Views.ListGrid.CancelEdit();
                foreach (AddressCard card in Views.Cards.Cards) card.CancelValueEdit();
                foreach (AreaPanel panel in Areas)
                {
                    panel.Grid.CancelEdit();
                    ConfigureRegisterArea(panel.Area, 0, 0);
                    panel.Presentation.DefaultRule = new ParseRule();
                    panel.Presentation.Rules.Clear(); panel.Presentation.Labels.Clear(); panel.Reload(bank);
                }
                Views.Cards.CustomOrder = new CardKey[0]; Views.Reload();
                MarkCached("未启用数据区"); UpdateControls();
                notice.Text = "所有寄存器已清空。"; AddLog("所有寄存器已清空。");
            }
            finally { changingRegisterState = false; }
            SaveRegisterWorkspace();
        }

        private void ConfigureRegisterArea(int area, int start, int count)
        {
            if (session != null) session.ConfigureArea(area, start, count);
            else bank.Configure(area, start, count);
        }
    }
}
