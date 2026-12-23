using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Resources;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Input;
using NLog;
using System.IO.Ports;
using System.IO;

namespace MastercardHost
{
    public partial class MainForm : Form, INotifyPropertyChanged
    {
        private MainViewModel _viewModel;
        private int _logLimit;
        private readonly object _collectionLock = new object();
        private bool _suppressFileSelectionEvents;
        private readonly Dictionary<string, string> _lastSelectedConfigByGroup =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private SplitContainer _manualLogSplitContainer;
        private ManualTestPanel _manualTestPanel;

        public MainForm()
        {
            InitializeComponent();
            _viewModel = new MainViewModel();
            BindViewModel();
            TranslateLanguage();
            InitLogLimitStatus();
            InitializeIntegratedManualTest();
            InitializeCardGroupMenu();
        }

        public MainViewModel MainViewModel
        {
            get => _viewModel;
        }

        public int LogLimit
        {
            get => _logLimit;
            set
            {
                if (_logLimit != value)
                {
                    _logLimit = value;
                    OnPropertyChanged(nameof(LogLimit));
                }
            }
        }

        private void BindViewModel()
        {
            try
            {
                //绑定IP地址、端口输入框属性
                comboBox_IPAddr.DataBindings.Add("Text", _viewModel, nameof(_viewModel.ServerIPAddr), true, DataSourceUpdateMode.OnPropertyChanged);
                var portServerBinding = new Binding("Text", _viewModel, nameof(_viewModel.ServerPort), true, DataSourceUpdateMode.OnPropertyChanged);
                portServerBinding.Format += (sender, e) =>
                {
                    if (e.DesiredType != typeof(string))
                    {
                        return;
                    }
                    e.Value = e.Value?.ToString() ?? string.Empty;
                };

                portServerBinding.Parse += (sender, e) =>
                {
                    if (e.DesiredType != typeof(int))
                    {
                        return;
                    }
                    if (int.TryParse((string)e.Value, out int result))
                    {
                        e.Value = result;
                    }
                    else
                    {
                        e.Value = 0;
                    }
                };
                textBox_Port_Server.DataBindings.Add(portServerBinding);

                textBox_RespCode.DataBindings.Add("Text", _viewModel, nameof(_viewModel.RespCode), false, DataSourceUpdateMode.OnPropertyChanged);
                textBox_IAD.DataBindings.Add("Text", _viewModel, nameof(_viewModel.IAD), false, DataSourceUpdateMode.OnPropertyChanged);
                textBox_Script.DataBindings.Add("Text", _viewModel, nameof(_viewModel.Script), false, DataSourceUpdateMode.OnPropertyChanged);

                //禁用输入功能
                richTextBox1.ReadOnly = true;
                _viewModel.Logs.CollectionChanged += (sender, e) =>
                {
                    // 创建集合的快照副本以避免线程问题
                    var snapshot = _viewModel.Logs.ToList();

                    // 使用控件的Invoke方法
                    if (richTextBox1.InvokeRequired)
                    {
                        richTextBox1.Invoke(new Action(() =>
                        {
                            richTextBox1.Text = string.Join(Environment.NewLine, snapshot);
                            richTextBox1.ScrollToCaret();
                        }));
                    }
                    else
                    {
                        richTextBox1.Text = string.Join(Environment.NewLine, snapshot);
                        richTextBox1.ScrollToCaret();
                    }
                };

                //绑定按钮Enabled属性
                button_Listen_Server.Click += (sender, e) => _viewModel.startListenCommand.Execute(null);
                Binding bindButtonServerStart = new Binding("Enabled", _viewModel, nameof(_viewModel.IsListenEnabled), true, DataSourceUpdateMode.OnPropertyChanged);
                button_Listen_Server.DataBindings.Add(bindButtonServerStart);

                button_Close_Server.Click += (sender, e) => _viewModel.stopListenCommand.Execute(null);
                Binding bindButtonServerStop = new Binding("Enabled", _viewModel, nameof(_viewModel.IsStopListenEnabled), true, DataSourceUpdateMode.OnPropertyChanged);
                button_Close_Server.DataBindings.Add(bindButtonServerStop);


                button_OpenSerial.Click += (sender, e) => _viewModel.OpenSerialPortCommand.Execute(null);
                Binding bindButtonSerialOpen = new Binding("Enabled", _viewModel, nameof(_viewModel.IsOpenSerialEnabled), true, DataSourceUpdateMode.OnPropertyChanged);
                button_OpenSerial.DataBindings.Add(bindButtonSerialOpen);

                button_CloseSerial.Click += (sender, e) => _viewModel.CloseSerialPortCommand.Execute(null);
                Binding bindButtonSerialClose = new Binding("Enabled", _viewModel, nameof(_viewModel.IsCloseSerialEnabled), true, DataSourceUpdateMode.OnPropertyChanged);
                button_CloseSerial.DataBindings.Add(bindButtonSerialClose);

                button_ClearScreen.Click += (sender, e) => _viewModel.clearScreenCommand.Execute(null);

                Binding bindLogLimit = new Binding(nameof(LogLimit), _viewModel, nameof(_viewModel.MaxLogCount), true, DataSourceUpdateMode.OnPropertyChanged);
                this.DataBindings.Add(bindLogLimit);
            }
            catch (Exception ex)
            {
                MyLogManager.Log($"BindViewModel Exception: {ex.Message}");
            }
        }

        private void Button_Close_Server_Click(object sender, EventArgs e)
        {
            throw new NotImplementedException();
        }

        private void TranslateLanguage()
        {
            this.Text = Properties.Resources.Title;
            this.label_Config_Info.Text = Properties.Resources.Config;
            this.label_CAPK_Info.Text = Properties.Resources.CAPK;
            this.label_Revokey.Text = Properties.Resources.Revokey;
            this.label_RespCode.Text = Properties.Resources.RespCode;
            this.label_IssuerAuthData.Text = Properties.Resources.IssuerAuthData;
            this.label_Script.Text = Properties.Resources.Script;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged(string propertyName)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }

        private void InitLogLimitStatus()
        {
            this.toolStripMenuItem3.Checked = false;
            this.toolStripMenuItem4.Checked = false;
            this.toolStripMenuItem5.Checked = true;
            this.toolStripMenuItem6.Checked = false;
            this.ToolStripMenuItem_SelfDefine.Checked = false;
        }

        private void toolStripMenuItem3_Click(object sender, EventArgs e)
        {
            this.toolStripMenuItem3.Checked = !this.toolStripMenuItem3.Checked;

            this.toolStripMenuItem4.Checked = false;
            this.toolStripMenuItem5.Checked = false;
            this.toolStripMenuItem6.Checked = false;
            this.ToolStripMenuItem_SelfDefine.Checked = false;
        }

        private void toolStripMenuItem4_Click(object sender, EventArgs e)
        {
            this.toolStripMenuItem4.Checked = !this.toolStripMenuItem4.Checked;

            this.toolStripMenuItem3.Checked = false;
            this.toolStripMenuItem5.Checked = false;
            this.toolStripMenuItem6.Checked = false;
            this.ToolStripMenuItem_SelfDefine.Checked = false;
        }

        private void toolStripMenuItem5_Click(object sender, EventArgs e)
        {
            this.toolStripMenuItem5.Checked = !this.toolStripMenuItem5.Checked;

            this.toolStripMenuItem3.Checked = false;
            this.toolStripMenuItem4.Checked = false;
            this.toolStripMenuItem6.Checked = false;
            this.ToolStripMenuItem_SelfDefine.Checked = false;
        }

        private void toolStripMenuItem6_Click(object sender, EventArgs e)
        {
            this.toolStripMenuItem6.Checked = !this.toolStripMenuItem6.Checked;

            this.toolStripMenuItem3.Checked = false;
            this.toolStripMenuItem4.Checked = false;
            this.toolStripMenuItem5.Checked = false;
            this.ToolStripMenuItem_SelfDefine.Checked = false;
        }

        private void ToolStripMenuItem_SelfDefine_Click(object sender, EventArgs e)
        {
            try
            {
                this.ToolStripMenuItem_SelfDefine.Checked = !this.ToolStripMenuItem_SelfDefine.Checked;

                //如果点击之后是选中状态再弹出输入框
                if (this.ToolStripMenuItem_SelfDefine.Checked)
                {
                    //弹出输入框
                    using (FormDialogBox dialogBox = new FormDialogBox())
                    {
                        if (dialogBox.ShowDialog() == DialogResult.OK)
                        {
                            string input = dialogBox.InputResult;
                            if (input == null || input.Length == 0)
                            {
                                this.ToolStripMenuItem_SelfDefine.Checked = false;
                            }
                            else
                            {
                                if (int.TryParse(input, out _logLimit))
                                {

                                }
                                else
                                {
                                    // 显示弹窗提示用户
                                    System.Windows.MessageBox.Show("Input not valid number", "Error", (MessageBoxButton)MessageBoxButtons.OK, (MessageBoxImage)MessageBoxIcon.Error);
                                }
                            }
                        }
                        else
                        {
                            this.ToolStripMenuItem_SelfDefine.Checked = false;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                MyLogManager.Log($"Exception: {ex.Message}");
            }
        }

        private void comboBox_SerialPort_SelectedIndexChanged(object sender, EventArgs e)
        {
            //获取当前选中的串口号，设置到ViewModel中
            try
            {
                _viewModel.SelectedPortName = comboBox_SerialPort.SelectedItem.ToString();
                richTextBox1.Text += richTextBox1.Text + _viewModel.SelectedPortName + " selected" + Environment.NewLine;
                MyLogManager.Log(_viewModel.SelectedPortName + "已选中");
            }
            catch (Exception ex) 
            {
                MyLogManager.Log($"选择串口异常:{ex.Message}");
            }
        }

        private void comboBox_SerialPort_DropDown(object sender, EventArgs e)
        {
            //获取所有可用串口号
            string[] ports = SerialPort.GetPortNames();
            if (ports.Length == 0)
            {
                System.Windows.MessageBox.Show("No serial port available", "Error", (MessageBoxButton)MessageBoxButtons.OK, (MessageBoxImage)MessageBoxIcon.Error);
                MyLogManager.Log("No serial port available");
                return;
            }
            //把串口号添加到下拉框
            comboBox_SerialPort.Items.Clear();
            foreach (string port in ports)
            {
                comboBox_SerialPort.Items.Add(port);
            }
        }

        private void comboBox_IPAddr_DropDown(object sender, EventArgs e)
        {
            //获取本机所有可用的IPv4地址
            comboBox_IPAddr.Items.Clear();
            foreach (System.Net.IPAddress ip in System.Net.Dns.GetHostAddresses(System.Net.Dns.GetHostName()))
            {
                if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                {
                    comboBox_IPAddr.Items.Add(ip.ToString());
                }
            }
            //如果没有可用的IPv4地址，弹出提示框
            if (comboBox_IPAddr.Items.Count == 0)
            {
                System.Windows.MessageBox.Show("No IPv4 address available", "Error", (MessageBoxButton)MessageBoxButtons.OK, (MessageBoxImage)MessageBoxIcon.Error);
                MyLogManager.Log("No IPv4 address available");
            }
        }

        private void comboBox_IPAddr_SelectedIndexChanged(object sender, EventArgs e)
        {
            //获取当前选中的IP地址，设置到ViewModel中
            _viewModel.ServerIPAddr = comboBox_IPAddr.SelectedItem.ToString();
            richTextBox1.Text += richTextBox1.Text + _viewModel.ServerIPAddr + "已选中" + Environment.NewLine;
            MyLogManager.Log(_viewModel.ServerIPAddr + "已选中");
        }

        private void InitializeCardGroupMenu()
        {
            ApplyCardGroup(CardGroupCatalog.Mastercard, true);
        }

        private void ApplyCardGroup(CardGroup group, bool initial)
        {
            mastercardToolStripMenuItem.Checked = group.Id == CardGroupCatalog.MastercardId;
            pureToolStripMenuItem.Checked = group.Id == CardGroupCatalog.PureId;

            _viewModel.SwitchCardGroup(group);
            if (_manualTestPanel != null)
            {
                _manualTestPanel.SetCardGroup(group);
            }
            RefreshConfigList(group, false);
            RefreshAuxiliaryLists(group);

            if (!initial)
            {
                MyLogManager.Log($"Card group changed to {group.DisplayName}");
            }
        }

        private void RefreshConfigList(CardGroup group, bool showMessage)
        {
            string[] names = group.GetConfigNames();
            if (names.Length == 0 && showMessage)
            {
                System.Windows.MessageBox.Show("No config file available", "Error", (MessageBoxButton)MessageBoxButtons.OK, (MessageBoxImage)MessageBoxIcon.Error);
                MyLogManager.Log($"No config file available in {group.ConfigDirectory}");
            }
            if (names.Length == 0)
            {
                MyLogManager.Log($"No config file available in {group.ConfigDirectory}");
            }

            _suppressFileSelectionEvents = true;
            try
            {
                comboBox_Config.Items.Clear();
                comboBox_Config.Items.AddRange(names);
            }
            finally
            {
                _suppressFileSelectionEvents = false;
            }

            string desired = null;
            string remembered;
            if (_lastSelectedConfigByGroup.TryGetValue(group.Id, out remembered) && names.Contains(remembered, StringComparer.OrdinalIgnoreCase))
            {
                desired = remembered;
            }
            else if (!string.IsNullOrEmpty(group.DefaultConfigName) && names.Contains(group.DefaultConfigName, StringComparer.OrdinalIgnoreCase))
            {
                desired = group.DefaultConfigName;
            }
            else if (names.Length > 0)
            {
                desired = names[0];
            }

            if (desired != null)
            {
                string actual = names.First(name => string.Equals(name, desired, StringComparison.OrdinalIgnoreCase));
                _suppressFileSelectionEvents = true;
                try
                {
                    comboBox_Config.SelectedItem = actual;
                }
                finally
                {
                    _suppressFileSelectionEvents = false;
                }
                _viewModel.SelectConfig = actual;
                _lastSelectedConfigByGroup[group.Id] = actual;
                MyLogManager.Log($"Card group {group.DisplayName}: config list refreshed ({names.Length} files), selected '{actual}'");
            }
            else
            {
                comboBox_Config.SelectedIndex = -1;
                _viewModel.SelectConfig = null;
            }
        }

        private void RefreshAuxiliaryLists(CardGroup group)
        {
            string[] capkFiles = group.GetCapkFileNames();
            comboBox_CAPK.Items.Clear();
            foreach (string file in capkFiles)
            {
                comboBox_CAPK.Items.Add(file);
            }
            if (capkFiles.Length > 0)
            {
                comboBox_CAPK.SelectedItem = capkFiles.Contains(group.CapkFileName, StringComparer.OrdinalIgnoreCase)
                    ? capkFiles.First(file => string.Equals(file, group.CapkFileName, StringComparison.OrdinalIgnoreCase))
                    : capkFiles[0];
            }

            string[] revokeyFiles = group.GetRevocationFileNames();
            comboBox_Revokey.Items.Clear();
            foreach (string file in revokeyFiles)
            {
                comboBox_Revokey.Items.Add(file);
            }
            if (revokeyFiles.Length > 0)
            {
                comboBox_Revokey.SelectedItem = revokeyFiles.Contains(group.RevocationFileName, StringComparer.OrdinalIgnoreCase)
                    ? revokeyFiles.First(file => string.Equals(file, group.RevocationFileName, StringComparison.OrdinalIgnoreCase))
                    : revokeyFiles[0];
            }
        }

        private void mastercardToolStripMenuItem_Click(object sender, EventArgs e)
        {
            ApplyCardGroup(CardGroupCatalog.Mastercard, false);
        }

        private void pureToolStripMenuItem_Click(object sender, EventArgs e)
        {
            ApplyCardGroup(CardGroupCatalog.Pure, false);
        }

        private void comboBox_Config_DropDown(object sender, EventArgs e)
        {
            RefreshConfigList(_viewModel.CurrentCardGroup, true);
        }

        private void comboBox_Config_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_suppressFileSelectionEvents)
            {
                return;
            }
            if (comboBox_Config.SelectedItem == null)
            {
                _viewModel.SelectConfig = null;
                return;
            }
            string selected = comboBox_Config.SelectedItem.ToString();
            _viewModel.SelectConfig = selected;
            _lastSelectedConfigByGroup[_viewModel.CurrentCardGroup.Id] = selected;
            richTextBox1.Text += richTextBox1.Text + "Download config " + _viewModel.SelectConfig + Environment.NewLine;
            MyLogManager.Log($"Selected {_viewModel.CurrentCardGroup.DisplayName} config: {selected}");
        }

        /// <summary>
        /// Embeds the former TestForm manual-test workspace in the main window:
        /// [Connection / Config] | [Manual Test] | [Log]. No separate TestForm is opened.
        /// </summary>
        private void InitializeIntegratedManualTest()
        {
            this.SuspendLayout();
            try
            {
                // Fit the default window to the current desktop while keeping the three columns usable.
                System.Drawing.Rectangle workArea = Screen.PrimaryScreen.WorkingArea;
                int clientWidth = Math.Min(1500, Math.Max(1100, workArea.Width - 24));
                int clientHeight = Math.Min(760, Math.Max(650, workArea.Height - 56));
                this.ClientSize = new System.Drawing.Size(clientWidth, clientHeight);
                this.MinimumSize = new System.Drawing.Size(Math.Min(1180, clientWidth), Math.Min(680, clientHeight));

                _manualTestPanel = new ManualTestPanel(_viewModel);
                _manualTestPanel.Name = "manualTestPanel";
                _manualTestPanel.Dock = DockStyle.Fill;

                if (richTextBox1.Parent != null)
                {
                    richTextBox1.Parent.Controls.Remove(richTextBox1);
                }

                _manualLogSplitContainer = new SplitContainer();
                _manualLogSplitContainer.Name = "splitContainerManualLog";
                _manualLogSplitContainer.Dock = DockStyle.Fill;
                _manualLogSplitContainer.Orientation = Orientation.Vertical;
                _manualLogSplitContainer.SplitterWidth = 6;
                _manualLogSplitContainer.FixedPanel = FixedPanel.Panel1;
                _manualLogSplitContainer.Panel1.Controls.Add(_manualTestPanel);

                richTextBox1.Dock = DockStyle.Fill;
                _manualLogSplitContainer.Panel2.Controls.Add(richTextBox1);

                splitContainer1.Panel2.Controls.Add(_manualLogSplitContainer);
                splitContainer1.FixedPanel = FixedPanel.Panel1;
                splitContainer1.SplitterWidth = 6;

                _viewModel.OnLoopACTSend += _manualTestPanel.HandleLoopActRequest;
                this.FormClosed += MainForm_FormClosed;

                ConfigureIntegratedManualLayout();
            }
            finally
            {
                this.ResumeLayout(true);
            }
        }

        private void ConfigureIntegratedManualLayout()
        {
            if (_manualLogSplitContainer == null)
            {
                return;
            }
            try
            {
                this.splitContainer1.Panel1MinSize = 330;
                this.splitContainer1.Panel2MinSize = 620;
                int leftWidth = Math.Max(340, Math.Min(388, this.splitContainer1.Width / 4));
                if (this.splitContainer1.Width > leftWidth + this.splitContainer1.Panel2MinSize + this.splitContainer1.SplitterWidth)
                {
                    this.splitContainer1.SplitterDistance = leftWidth;
                }

                this._manualLogSplitContainer.Panel1MinSize = 480;
                this._manualLogSplitContainer.Panel2MinSize = 260;
                int rightAreaWidth = this._manualLogSplitContainer.Width;
                int manualWidth = Math.Max(this._manualLogSplitContainer.Panel1MinSize,
                    Math.Min(756, rightAreaWidth - this._manualLogSplitContainer.Panel2MinSize - this._manualLogSplitContainer.SplitterWidth));
                if (rightAreaWidth > manualWidth + this._manualLogSplitContainer.Panel2MinSize + this._manualLogSplitContainer.SplitterWidth)
                {
                    this._manualLogSplitContainer.SplitterDistance = manualWidth;
                }
            }
            catch (Exception ex)
            {
                MyLogManager.Log("ConfigureIntegratedManualLayout exception: " + ex.Message);
            }
        }

        private void MainForm_FormClosed(object sender, FormClosedEventArgs e)
        {
            if (_manualTestPanel != null)
            {
                _viewModel.OnLoopACTSend -= _manualTestPanel.HandleLoopActRequest;
            }
        }

        private void MainForm_Load(object sender, EventArgs e)
        {
            ConfigureIntegratedManualLayout();
        }
    }
}
