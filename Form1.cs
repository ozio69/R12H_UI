using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace R12H_UI
{
    public partial class Form1 : Form
    {
        private ModbusClient _ipcClient;
        private bool _isPolling = false;
        private const byte IpcSlaveId = 1;
        private const ushort Pack2RegisterOffset = 0x0100;

        public Form1()
        {
            InitializeComponent();

            // 帶入預設 IPC 連線設定
            txtIPCIP.Text = DeviceEndpoint.DefaultIpc.Host;
            txtIPCPort.Text = DeviceEndpoint.DefaultIpc.Port.ToString();

            // timer1：系統時間 + 每秒輪詢
            timer1.Interval = 1000;
            timer1.Tick -= timer1_Tick;
            timer1.Tick -= timer1_Tick;
            timer1.Tick += timer1_Tick;
            timer1.Start();

            btnIPCDisconnect.Enabled = false;
            btnIPCConnect.ForeColor = System.Drawing.Color.White;
            this.FormClosing += (s, e) => { _ipcClient?.Dispose(); };
        }

        private void AppendLog(string message)
        {
            var line = $"[{DateTime.Now:HH:mm:ss}] {message}";
            if (richtxtLog.InvokeRequired)
                richtxtLog.Invoke(new Action(() => richtxtLog.AppendText(line + Environment.NewLine)));
            else
                richtxtLog.AppendText(line + Environment.NewLine);
        }

        private void btnClearLog_Click(object sender, EventArgs e)
        {
            richtxtLog.Clear();
        }

        private async void timer1_Tick(object sender, EventArgs e)
        {
            labRealTime.Text = DateTime.Now.ToString("yyyy/MM/dd HH:mm:ss");

            if (_ipcClient == null || !_ipcClient.IsConnected || _isPolling) return;
            _isPolling = true;
            try
            {
                var snapshot = await Task.Run(() => new PollSnapshot
                {
                    Inputs = _ipcClient.ReadDiscreteInputs(IpcSlaveId, 0x1000, 3),
                    InverterFlags = ReadInverterStatusFlags(),
                    Inverter = ReadInverterStatus(),
                    Pack1 = ReadPackStatus(0x0000),
                    Pack2 = ReadPackStatus(Pack2RegisterOffset)
                });

                SetCommLight(pbINVCommu, snapshot.Inputs[0]);
                SetCommLight(pbPack1Commu, snapshot.Inputs[1]);
                SetCommLight(pbPack2Commu, snapshot.Inputs[2]);

                ApplyInverterStatusFlags(snapshot.InverterFlags);
                ApplyInverterStatus(snapshot.Inverter);

                ApplyPackStatus(
                    snapshot.Pack1,
                    txtPack1Volt,
                    txtPack1Current,
                    txtPack1Ttemp1,
                    txtPack1Ttemp2,
                    txtPack1Ttemp3,
                    txtPack1Ttemp4,
                    txtPack1SOC,
                    txtPack1SOH,
                    txtPack1FW,
                    txtPack1Protect1,
                    txtPack1Protect2,
                    txtPack1Protect2nd);

                ApplyPackStatus(
                    snapshot.Pack2,
                    txtPack2Volt,
                    txtPack2Current,
                    txtPack2Ttemp1,
                    txtPack2Ttemp2,
                    txtPack2Ttemp3,
                    txtPack2Ttemp4,
                    txtPack2SOC,
                    txtPack2SOH,
                    txtPack2FW,
                    txtPack2Protect1,
                    txtPack2Protect2,
                    txtPack2Protect2nd);
            }
            catch (IOException ex)
            {
                HandleIpcConnectionLost(ex);
            }
            catch (System.Net.Sockets.SocketException ex)
            {
                HandleIpcConnectionLost(ex);
            }
            catch (ObjectDisposedException ex)
            {
                HandleIpcConnectionLost(ex);
            }
            catch (Exception ex)
            {
                AppendLog($"[IPC] 通訊狀態讀取失敗: {ex.Message}");
            }
            finally
            {
                _isPolling = false;
            }
        }

        private void SetCommLight(PictureBox pb, bool isAbnormal)
        {
            pb.BackgroundImage = isAbnormal
                ? Properties.Resources.red_light_filled_128x128
                : Properties.Resources.green_light_filled_128x128;
        }

        private void HandleIpcConnectionLost(Exception ex)
        {
            try
            {
                _ipcClient?.Dispose();
            }
            catch
            {
            }

            _ipcClient = null;
            btnIPCConnect.Enabled = true;
            btnIPCDisconnect.Enabled = false;
            btnIPCConnect.ForeColor = System.Drawing.Color.White;
            SetCommLight(pbINVCommu, true);
            SetCommLight(pbPack1Commu, true);
            SetCommLight(pbPack2Commu, true);

            AppendLog($"[IPC] 連線中斷，已自動斷線: {ex.Message}");
        }

        private PackStatusSnapshot ReadPackStatus(ushort registerOffset)
        {
            var block1 = _ipcClient.ReadHoldingRegisters(IpcSlaveId, (ushort)(0x001E + registerOffset), 0x000F);
            var block2 = _ipcClient.ReadHoldingRegisters(IpcSlaveId, (ushort)(0x0063 + registerOffset), 0x0001);
            var block3 = _ipcClient.ReadHoldingRegisters(IpcSlaveId, (ushort)(0x0084 + registerOffset), 0x0015);
            var block4 = _ipcClient.ReadHoldingRegisters(IpcSlaveId, (ushort)(0x00BF + registerOffset), 0x0001);

            return new PackStatusSnapshot
            {
                Voltage = block1[0x001E - 0x001E],
                Current = unchecked((short)block1[0x001F - 0x001E]),
                Temp1 = block1[0x0023 - 0x001E],
                Temp2 = block1[0x0024 - 0x001E],
                Temp3 = block1[0x0025 - 0x001E],
                Temp4 = block1[0x0026 - 0x001E],
                Soc = block1[0x0028 - 0x001E],
                Protect1 = block1[0x002C - 0x001E],
                Firmware = block2[0],
                Soh = block3[0x0084 - 0x0084],
                Protect2 = block3[0x0098 - 0x0084],
                Protect2nd = block4[0]
            };
        }

        private InverterStatusSnapshot ReadInverterStatus()
        {
            var block1 = _ipcClient.ReadInputRegisters(IpcSlaveId, 0x3000, 0x000F);
            var block2 = _ipcClient.ReadInputRegisters(IpcSlaveId, 0x300F, 0x0007);

            return new InverterStatusSnapshot
            {
                InputVoltage = block1[0x3000 - 0x3000],
                OutputVoltage = block1[0x3001 - 0x3000],
                BatteryVoltage = block1[0x3002 - 0x3000],
                LoadCurrent = block1[0x3003 - 0x3000],
                LoadPercent = block1[0x3004 - 0x3000],
                LoadPower = block1[0x3005 - 0x3000],
                ChargeCurrent = block1[0x3006 - 0x3000],
                BridgePeakCurrent = block1[0x3007 - 0x3000],
                InputFrequency = block1[0x3008 - 0x3000],
                Temperature = block1[0x3009 - 0x3000],
                WorkMode = block1[0x300A - 0x3000],
                ChargeDuty = block1[0x300B - 0x3000],
                OutputVoltageAdjustment = block1[0x300C - 0x3000],
                OutputVoltagePeak = block1[0x300D - 0x3000],
                MpptBatteryVoltage = block1[0x300E - 0x3000],
                Pv2Voltage = block2[0x300F - 0x300F],
                Pv1ChargeCurrent = block2[0x3010 - 0x300F],
                Pv2ChargeCurrent = block2[0x3011 - 0x300F],
                Pv1Voltage = block2[0x3012 - 0x300F],
                PvTotalPower = block2[0x3013 - 0x300F],
                DischargeCurrent = block2[0x3014 - 0x300F],
                MaxChargeCurrent = block2[0x3015 - 0x300F]
            };
        }

        private bool[] ReadInverterStatusFlags()
        {
            return _ipcClient.ReadDiscreteInputs(IpcSlaveId, 0x5000, 0x001D);
        }

        private void ApplyPackStatus(
            PackStatusSnapshot status,
            TextBox txtVolt,
            TextBox txtCurrent,
            TextBox txtTemp1,
            TextBox txtTemp2,
            TextBox txtTemp3,
            TextBox txtTemp4,
            TextBox txtSoc,
            TextBox txtSoh,
            TextBox txtFw,
            TextBox txtProtect1,
            TextBox txtProtect2,
            TextBox txtProtect2nd)
        {
            txtVolt.Text = status.Voltage.ToString(CultureInfo.InvariantCulture);
            txtCurrent.Text = (status.Current / 100.0).ToString("0.00", CultureInfo.InvariantCulture);
            txtTemp1.Text = (status.Temp1 / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
            txtTemp2.Text = (status.Temp2 / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
            txtTemp3.Text = (status.Temp3 / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
            txtTemp4.Text = (status.Temp4 / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
            txtSoc.Text = (status.Soc / 100.0).ToString("0.00", CultureInfo.InvariantCulture);
            txtSoh.Text = status.Soh.ToString(CultureInfo.InvariantCulture);
            txtFw.Text = status.Firmware.ToString(CultureInfo.InvariantCulture);
            txtProtect1.Text = status.Protect1.ToString(CultureInfo.InvariantCulture);
            txtProtect2.Text = status.Protect2.ToString(CultureInfo.InvariantCulture);
            txtProtect2nd.Text = status.Protect2nd.ToString(CultureInfo.InvariantCulture);
        }

        private void ApplyInverterStatus(InverterStatusSnapshot status)
        {
            txtINVInputVolt.Text = (status.InputVoltage / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
            txtINVOutputVolt.Text = (status.OutputVoltage / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
            txtINVBatVolt.Text = (status.BatteryVoltage / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
            txtINVLoadCurrent.Text = (status.LoadCurrent / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
            txtINVLoadPercent.Text = status.LoadPercent.ToString(CultureInfo.InvariantCulture);
            txtINVLoadPower.Text = status.LoadPower.ToString(CultureInfo.InvariantCulture);
            txtINVChgCurrent.Text = (status.ChargeCurrent / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
            txtINVBridgePeakCurrent.Text = (status.BridgePeakCurrent / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
            txtINVInputFreq.Text = (status.InputFrequency / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
            txtINVTemp.Text = status.Temperature.ToString(CultureInfo.InvariantCulture);
            txtINVWorkMode.Text = FormatWorkMode(status.WorkMode);
            txtINVChgDuty.Text = status.ChargeDuty.ToString(CultureInfo.InvariantCulture);
            txtINVOutputVoltAdj.Text = status.OutputVoltageAdjustment.ToString(CultureInfo.InvariantCulture);
            txtINVOutputVoltPeak.Text = (status.OutputVoltagePeak / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
            txtINVMPPTBatVolt.Text = (status.MpptBatteryVoltage / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
            txtINVPV2.Text = (status.Pv2Voltage / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
            txtINVPV1Current.Text = (status.Pv1ChargeCurrent / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
            txtINVPV2Current.Text = (status.Pv2ChargeCurrent / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
            txtINVPV1.Text = (status.Pv1Voltage / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
            txtINVPVTotalPower.Text = status.PvTotalPower.ToString(CultureInfo.InvariantCulture);
            txtINVDsgCurrent.Text = (status.DischargeCurrent / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
            txtINVMaxChgCurrent.Text = (status.MaxChargeCurrent / 10.0).ToString("0.0", CultureInfo.InvariantCulture);
        }

        private void ApplyInverterStatusFlags(bool[] flags)
        {
            SetCommLight(pbINVFreq, flags[0]);
            SetCommLight(pbINVRefBaseVolt, !flags[1]);
            SetCommLight(pbINVtransfReverse, flags[2]);
            SetCommLight(pbINVMainPowerHiV, flags[3]);
            SetCommLight(pbINVMainPowerLoV, flags[4]);
            SetCommLight(pbINVBatHVProtect, flags[5]);
            SetCommLight(pbINVBatHVWarning, flags[6]);
            SetCommLight(pbINVBatLVProtect, flags[7]);
            SetCommLight(pbINVBatLVWarning, flags[8]);
            SetCommLight(pbINVOverLoadWarning, flags[9]);
            SetCommLight(pbINVOverLoadShutDown, flags[10]);
            SetCommLight(pbINVHiTemp, flags[12]);
            SetCommLight(pbINVNTCDisconnect, flags[13]);
            SetCommLight(pbINVFault, flags[14]);
            SetCommLight(pbINVShorted, flags[15]);
            SetCommLight(pbINVPV1HiV, flags[16]);
            SetCommLight(pbINVPV1LoV, flags[17]);
            SetCommLight(pbINVCtrlBatHiV, flags[18]);
            SetCommLight(pbINVCtrlBatLoV, flags[19]);
            SetCommLight(pbINVCtrlBatTemp, flags[20]);
            SetCommLight(pbINVCtrlTemp, flags[21]);
            SetCommLight(pbINVCtrlLoad, flags[22]);
            SetCommLight(pbINVCtrlLoadShorted, flags[23]);
            SetCommLight(pbINVCtrlLoadSW, flags[24]);
            SetCommLight(pbINVCtrl1WorkMode, flags[25]);
            SetCommLight(pbINVCtrl2WorkMode, flags[26]);
            SetCommLight(pbINVPV2HiV, flags[27]);
            SetCommLight(pbINVPV2LoV, flags[28]);
        }

        private static string FormatWorkMode(ushort workMode)
        {
            switch (workMode)
            {
                case 0:
                    return "等待";
                case 1:
                    return "市電";
                case 2:
                    return "逆變";
                case 3:
                    return "關機";
                default:
                    return workMode.ToString(CultureInfo.InvariantCulture);
            }
        }
        
        private void btnIPCConnect_Click(object sender, EventArgs e)
        {
            var host = txtIPCIP.Text.Trim();
            if (!int.TryParse(txtIPCPort.Text.Trim(), out var port))
            {
                MessageBox.Show("Port 格式錯誤。", "錯誤", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _ipcClient?.Dispose();
            _ipcClient = new ModbusClient(host, port) { Log = AppendLog };

            try
            {
                _ipcClient.Connect();
                AppendLog($"[IPC] 已連線至 {host}:{port}");
                btnIPCConnect.Enabled = false;
                btnIPCDisconnect.Enabled = true;
                btnIPCConnect.ForeColor = System.Drawing.Color.Lime;
            }
            catch (Exception ex)
            {
                _ipcClient.Dispose();
                _ipcClient = null;
                AppendLog($"[IPC] 連線失敗: {ex.Message}");
                btnIPCConnect.ForeColor = System.Drawing.Color.White;
                MessageBox.Show($"連線失敗:\n{ex.Message}", "錯誤", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
        private void btnIPCDisconnect_Click(object sender, EventArgs e)
        {
            _ipcClient?.Dispose();
            _ipcClient = null;
            AppendLog("[IPC] 已斷線。");
            btnIPCConnect.Enabled = true;
            btnIPCDisconnect.Enabled = false;
            btnIPCConnect.ForeColor = System.Drawing.Color.White;
        }

        private sealed class PollSnapshot
        {
            public bool[] Inputs { get; set; }
            public bool[] InverterFlags { get; set; }
            public InverterStatusSnapshot Inverter { get; set; }
            public PackStatusSnapshot Pack1 { get; set; }
            public PackStatusSnapshot Pack2 { get; set; }
        }

        private sealed class InverterStatusSnapshot
        {
            public ushort InputVoltage { get; set; }
            public ushort OutputVoltage { get; set; }
            public ushort BatteryVoltage { get; set; }
            public ushort LoadCurrent { get; set; }
            public ushort LoadPercent { get; set; }
            public ushort LoadPower { get; set; }
            public ushort ChargeCurrent { get; set; }
            public ushort BridgePeakCurrent { get; set; }
            public ushort InputFrequency { get; set; }
            public ushort Temperature { get; set; }
            public ushort WorkMode { get; set; }
            public ushort ChargeDuty { get; set; }
            public ushort OutputVoltageAdjustment { get; set; }
            public ushort OutputVoltagePeak { get; set; }
            public ushort MpptBatteryVoltage { get; set; }
            public ushort Pv2Voltage { get; set; }
            public ushort Pv1ChargeCurrent { get; set; }
            public ushort Pv2ChargeCurrent { get; set; }
            public ushort Pv1Voltage { get; set; }
            public ushort PvTotalPower { get; set; }
            public ushort DischargeCurrent { get; set; }
            public ushort MaxChargeCurrent { get; set; }
        }

        private sealed class PackStatusSnapshot
        {
            public ushort Voltage { get; set; }
            public short Current { get; set; }
            public ushort Temp1 { get; set; }
            public ushort Temp2 { get; set; }
            public ushort Temp3 { get; set; }
            public ushort Temp4 { get; set; }
            public ushort Soc { get; set; }
            public ushort Soh { get; set; }
            public ushort Firmware { get; set; }
            public ushort Protect1 { get; set; }
            public ushort Protect2 { get; set; }
            public ushort Protect2nd { get; set; }
        }
    }
}
