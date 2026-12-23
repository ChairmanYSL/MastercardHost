using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Newtonsoft.Json.Linq;

namespace MastercardHost
{
    /// <summary>
    /// Embedded manual test workspace (formerly TestForm). It keeps the ACT /
    /// Loop ACT / Stop / DET controls in the main window and loads the correct
    /// default transaction data for the active card group.
    /// </summary>
    public class ManualTestPanel : UserControl
    {
        private sealed class ManualParameterDefinition
        {
            public ManualParameterDefinition(string tag, string description,
                string mastercardValue, string pureValue,
                bool mastercardChecked, bool pureChecked, string hint,
                bool autoDate, bool autoTime)
            {
                Tag = tag;
                Description = description;
                MastercardValue = mastercardValue;
                PureValue = pureValue;
                MastercardChecked = mastercardChecked;
                PureChecked = pureChecked;
                Hint = hint;
                IsAutoDate = autoDate;
                IsAutoTime = autoTime;
            }

            public string Tag { get; private set; }
            public string Description { get; private set; }
            public string MastercardValue { get; private set; }
            public string PureValue { get; private set; }
            public bool MastercardChecked { get; private set; }
            public bool PureChecked { get; private set; }
            public string Hint { get; private set; }
            public bool IsAutoDate { get; private set; }
            public bool IsAutoTime { get; private set; }
        }

        private sealed class ManualParameterRow
        {
            public ManualParameterDefinition Definition;
            public CheckBox IncludeCheckBox;
            public Label DescriptionLabel;
            public TextBox ValueTextBox;
            public string Tag { get { return Definition.Tag; } }
        }

        private static readonly ManualParameterDefinition[] TransactionData =
        {
            new ManualParameterDefinition("9F02", "Amount Authorized",
                "000000000001", "000000001000", true, true,
                "Amount authorized (9F02). PURE default: 00 00 00 00 10 00 (10.00). Type 10.00 or the 12-digit value.", false, false),
            new ManualParameterDefinition("9F03", "Amount Other",
                "000000000000", "000000000000", false, true,
                "Amount other (9F03). PURE default: 00 00 00 00 00 00.", false, false),
            new ManualParameterDefinition("9C", "Transaction Type",
                "00", "00", true, true,
                "Transaction type (9C). PURE default: 00 (Goods and services). Other examples: 01 cash, 09 cashback, 20 refund.", false, false),
            new ManualParameterDefinition("5F2A", "Transaction Currency Code",
                "0978", "0978", true, true,
                "Transaction currency code (5F2A). PURE default: 09 78 (Euro).", false, false),
            new ManualParameterDefinition("9A", "Transaction Date (auto current)",
                "", "", true, true,
                "Transaction date (9A). PURE default: Current. Leave unchanged to send the current date at each ACT.", true, false),
            new ManualParameterDefinition("9F21", "Transaction Time (auto current)",
                "", "", true, true,
                "Transaction time (9F21). PURE default: Current. Leave unchanged to send the current time at each ACT.", false, true),
            new ManualParameterDefinition("5F36", "Currency Exponent",
                "02", "02", true, false,
                "Transaction currency exponent (5F36). Legacy default: 02 (not part of the PURE Table 2 default data).", false, false),
            new ManualParameterDefinition("5F57", "Account Type",
                "00", "00", false, false,
                "Account type (5F57). Optional legacy parameter.", false, false),
            new ManualParameterDefinition("9F7C", "Merchant Custom Data",
                "1122334455667788990011223344556677889900", "1122334455667788990011223344556677889900", true, false,
                "Merchant custom data (9F7C), up to 20 bytes. Legacy TestForm parameter. Not part of the PURE Table 2 defaults.", false, false),
            new ManualParameterDefinition("9F53", "Transaction Category Code",
                "46", "46", true, false,
                "Transaction category code (9F53). Legacy TestForm parameter. Not part of the PURE Table 2 defaults.", false, false),
            new ManualParameterDefinition("DF8122", "TAC-Online",
                "0000000000", "0000000000", false, false,
                "TAC-Online (DF8122), 5 bytes. Optional legacy parameter.", false, false),
            new ManualParameterDefinition("DF9901", "Proprietary Tags",
                "", "", false, false,
                "Optional proprietary tag data (DF9901), even-length hex.", false, false)
        };

        private static readonly ManualParameterDefinition[] PureData =
        {
            new ManualParameterDefinition("BF71", "Memory Slot Read Template",
                "", "", false, true,
                "Memory Slot Read Template (BF71). PURE Table 2: present if IO_Option1 supported, empty.", false, false),
            new ManualParameterDefinition("BF70", "Memory Slot Update Template",
                "", "", false, true,
                "Memory Slot Update Template (BF70). PURE Table 2: present if IO_Option2 supported, empty.", false, false),
            new ManualParameterDefinition("8A", "Auth Response Code (from Host)",
                "", "", false, false,
                "Authorization Response Code (8A), as received from Host. Optional.", false, false),
            new ManualParameterDefinition("91", "Issuer Auth Data (from Host)",
                "", "", false, false,
                "Issuer Authentication Data (91), as received from Host. Optional.", false, false),
            new ManualParameterDefinition("71", "Issuer Script 1 - Critical (Host)",
                "", "", false, false,
                "Critical issue scripts template (71), as received from Host. Optional.", false, false),
            new ManualParameterDefinition("72", "Non-Critical Script 2 (from Host)",
                "", "", false, false,
                "Non-critical issue scripts template (72), as received from Host. Optional.", false, false),
            new ManualParameterDefinition("9F76", "Terminal Transaction Data",
                "010203040506070809", "010203040506070809", false, true,
                "Terminal Transaction Data (9F76). PURE default: 01 02 03 04 05 06 07 08 09.", false, false)
        };

        private readonly MainViewModel _viewModel;
        private readonly ToolTip _toolTip = new ToolTip();
        private readonly List<ManualParameterRow> _parameterRows = new List<ManualParameterRow>();
        private readonly Dictionary<string, ManualParameterRow> _rowsByTag =
            new Dictionary<string, ManualParameterRow>(StringComparer.OrdinalIgnoreCase);
        private Button _buttonAct;
        private Button _buttonLoopAct;
        private Button _buttonStop;
        private Button _buttonDet;
        private Button _buttonResetDefaults;
        private Label _groupLabel;
        private Label _transactionSectionLabel;
        private Panel _scrollPanel;
        private TableLayoutPanel _paramsTable;
        private int _nextRowIndex;
        private string _activeGroupId;
        private string _lastAutoDate;
        private string _lastAutoTime;

        public ManualTestPanel(MainViewModel viewModel)
        {
            if (viewModel == null)
            {
                throw new ArgumentNullException(nameof(viewModel));
            }
            _viewModel = viewModel;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = SystemColors.Control;
            BuildUi();
            SetCardGroup(CardGroupCatalog.Mastercard);
        }

        public string ActiveGroupId
        {
            get { return _activeGroupId; }
        }

        private void BuildUi()
        {
            this.SuspendLayout();

            TableLayoutPanel root = new TableLayoutPanel();
            root.Name = "tableLayoutPanel_ManualTestRoot";
            root.Dock = DockStyle.Fill;
            root.ColumnCount = 1;
            root.RowCount = 2;
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 86F));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.Margin = new Padding(0);
            root.Padding = new Padding(0);

            TableLayoutPanel actionLayout = new TableLayoutPanel();
            actionLayout.Name = "tableLayoutPanel_ManualActions";
            actionLayout.Dock = DockStyle.Fill;
            actionLayout.ColumnCount = 5;
            actionLayout.RowCount = 2;
            actionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22F));
            actionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 24F));
            actionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 15F));
            actionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 14F));
            actionLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            actionLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50F));
            actionLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30F));
            actionLayout.Margin = new Padding(0);
            actionLayout.Padding = new Padding(0);

            _buttonAct = CreateActionButton("button_ACT", "ACT", Color.FromArgb(0, 120, 215), Color.White);
            _buttonLoopAct = CreateActionButton("button_LoopACT", "Loop ACT", Color.FromArgb(0, 135, 100), Color.White);
            _buttonStop = CreateActionButton("button_Stop", "Stop", Color.FromArgb(192, 57, 43), Color.White);
            _buttonDet = CreateActionButton("button_DET", "DET", SystemColors.Control, SystemColors.ControlText);
            _buttonResetDefaults = CreateActionButton("button_ResetDefaults", "Reset Defaults", SystemColors.Control, SystemColors.ControlText);
            _buttonAct.Click += button_ACT_Click;
            _buttonLoopAct.Click += button_LoopACT_Click;
            _buttonStop.Click += button_Stop_Click;
            _buttonDet.Click += button_DET_Click;
            _buttonResetDefaults.Click += button_ResetDefaults_Click;
            _toolTip.SetToolTip(_buttonAct, "Send one manual ACT with the checked transaction parameters.");
            _toolTip.SetToolTip(_buttonLoopAct, "Send ACT with ManualTestFlag=loop; the host re-sends after each OUT/MSG.");
            _toolTip.SetToolTip(_buttonStop, "Stop the Loop ACT and clear pending serial operations.");
            _toolTip.SetToolTip(_buttonDet, "Download the config currently selected in the main Config list (legacy DET shortcut).");
            _toolTip.SetToolTip(_buttonResetDefaults, "Restore the ACT defaults of the active card group.");

            actionLayout.Controls.Add(_buttonAct, 0, 0);
            actionLayout.Controls.Add(_buttonLoopAct, 1, 0);
            actionLayout.Controls.Add(_buttonStop, 2, 0);
            actionLayout.Controls.Add(_buttonDet, 3, 0);
            actionLayout.Controls.Add(_buttonResetDefaults, 4, 0);

            _groupLabel = new Label();
            _groupLabel.Name = "label_ActiveGroupDefaults";
            _groupLabel.Dock = DockStyle.Fill;
            _groupLabel.AutoSize = false;
            _groupLabel.TextAlign = ContentAlignment.MiddleLeft;
            _groupLabel.Margin = new Padding(3, 2, 3, 0);
            _groupLabel.Font = new Font(this.Font, FontStyle.Bold);
            _groupLabel.Text = "Card group: Mastercard | Checked rows are sent by ACT";
            actionLayout.Controls.Add(_groupLabel, 0, 1);
            actionLayout.SetColumnSpan(_groupLabel, 5);

            _scrollPanel = new Panel();
            _scrollPanel.Name = "panel_ManualParams";
            _scrollPanel.Dock = DockStyle.Fill;
            _scrollPanel.AutoScroll = true;
            _scrollPanel.BackColor = SystemColors.Window;
            _scrollPanel.Padding = new Padding(1);

            _paramsTable = new TableLayoutPanel();
            _paramsTable.Name = "tableLayoutPanel_ManualParams";
            _paramsTable.Dock = DockStyle.Top;
            _paramsTable.AutoSize = true;
            _paramsTable.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            _paramsTable.GrowStyle = TableLayoutPanelGrowStyle.AddRows;
            _paramsTable.ColumnCount = 3;
            _paramsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86F));
            _paramsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 46F));
            _paramsTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 54F));
            _paramsTable.Margin = new Padding(0);
            _paramsTable.Padding = new Padding(2, 2, 2, 4);
            _paramsTable.BackColor = SystemColors.Window;

            _transactionSectionLabel = AddSection("TRANSACTION DATA - PURE defaults (Test Environment v2.0 Table 2)");
            AddDefinitions(TransactionData);
            AddSection("PURE OPTIONAL DATA - BF71/BF70 empty; 8A/91/71/72 from Host");
            AddDefinitions(PureData);

            _scrollPanel.Controls.Add(_paramsTable);
            _scrollPanel.Resize += scrollPanel_Resize;

            root.Controls.Add(actionLayout, 0, 0);
            root.Controls.Add(_scrollPanel, 0, 1);
            this.Controls.Add(root);

            this.ResumeLayout(true);
        }

        private static Button CreateActionButton(string name, string text, Color backColor, Color foreColor)
        {
            Button button = new Button();
            button.Name = name;
            button.Text = text;
            button.Dock = DockStyle.Fill;
            button.Margin = new Padding(2, 3, 2, 0);
            button.FlatStyle = FlatStyle.Flat;
            button.FlatAppearance.BorderSize = 1;
            button.UseVisualStyleBackColor = false;
            button.BackColor = backColor;
            button.ForeColor = foreColor;
            button.Font = new Font(button.Font, FontStyle.Bold);
            button.Cursor = Cursors.Hand;
            return button;
        }

        private Label AddSection(string title)
        {
            _paramsTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 28F));
            _paramsTable.RowCount = _nextRowIndex + 1;
            Label label = new Label();
            label.Name = "label_ManualSection_" + _nextRowIndex.ToString();
            label.Text = title;
            label.Dock = DockStyle.Fill;
            label.AutoSize = false;
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.Padding = new Padding(4, 0, 0, 0);
            label.Margin = new Padding(0, 2, 0, 0);
            label.Font = new Font(this.Font, FontStyle.Bold);
            label.BackColor = Color.FromArgb(225, 235, 245);
            label.ForeColor = Color.FromArgb(30, 70, 110);
            _paramsTable.Controls.Add(label, 0, _nextRowIndex);
            _paramsTable.SetColumnSpan(label, 3);
            _nextRowIndex++;
            return label;
        }

        private void AddDefinitions(ManualParameterDefinition[] definitions)
        {
            foreach (ManualParameterDefinition definition in definitions)
            {
                AddParameterRow(definition);
            }
        }

        private void AddParameterRow(ManualParameterDefinition definition)
        {
            _paramsTable.RowStyles.Add(new RowStyle(SizeType.Absolute, 29F));
            _paramsTable.RowCount = _nextRowIndex + 1;

            CheckBox include = new CheckBox();
            include.Name = "checkBox_" + definition.Tag;
            include.Text = definition.Tag;
            include.AutoSize = false;
            include.Dock = DockStyle.Fill;
            include.Margin = new Padding(4, 1, 2, 1);
            include.CheckAlign = ContentAlignment.MiddleLeft;
            include.TextAlign = ContentAlignment.MiddleLeft;
            include.Font = new Font("Consolas", 9F, FontStyle.Bold);
            include.UseVisualStyleBackColor = true;

            Label description = new Label();
            description.Name = "label_" + definition.Tag;
            description.Text = definition.Description;
            description.AutoSize = false;
            description.Dock = DockStyle.Fill;
            description.TextAlign = ContentAlignment.MiddleLeft;
            description.Margin = new Padding(4, 0, 4, 0);
            description.AutoEllipsis = true;

            TextBox value = new TextBox();
            value.Name = "textBox_" + definition.Tag;
            value.Dock = DockStyle.Fill;
            value.Margin = new Padding(3, 2, 3, 2);
            value.Font = new Font("Consolas", 9.5F);
            value.BorderStyle = BorderStyle.FixedSingle;

            _paramsTable.Controls.Add(include, 0, _nextRowIndex);
            _paramsTable.Controls.Add(description, 1, _nextRowIndex);
            _paramsTable.Controls.Add(value, 2, _nextRowIndex);

            ManualParameterRow row = new ManualParameterRow();
            row.Definition = definition;
            row.IncludeCheckBox = include;
            row.DescriptionLabel = description;
            row.ValueTextBox = value;
            _parameterRows.Add(row);
            _rowsByTag[definition.Tag] = row;

            _toolTip.SetToolTip(include, definition.Hint);
            _toolTip.SetToolTip(description, definition.Hint);
            _toolTip.SetToolTip(value, definition.Hint);
            _nextRowIndex++;
        }

        private void scrollPanel_Resize(object sender, EventArgs e)
        {
            if (_paramsTable != null && _scrollPanel.ClientSize.Width > 0)
            {
                int width = _scrollPanel.ClientSize.Width;
                if (_scrollPanel.VerticalScroll.Visible)
                {
                    width -= SystemInformation.VerticalScrollBarWidth;
                }
                _paramsTable.Width = Math.Max(200, width - 2);
            }
        }

        /// <summary>
        /// Called by MainForm when the card group changes. Loads the matching
        /// ACT default transaction data. System defaults are re-applied when
        /// switching to a different card group.
        /// </summary>
        public void SetCardGroup(CardGroup group)
        {
            if (group == null)
            {
                return;
            }
            if (string.Equals(_activeGroupId, group.Id, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            ResetToGroupDefaults(group);
        }

        private void ResetToGroupDefaults(CardGroup group)
        {
            DateTime now = DateTime.Now;
            string dateText = now.ToString("yyMMdd");
            string timeText = now.ToString("HHmmss");
            bool isPure = string.Equals(group.Id, CardGroupCatalog.PureId, StringComparison.OrdinalIgnoreCase);

            foreach (ManualParameterRow row in _parameterRows)
            {
                ManualParameterDefinition definition = row.Definition;
                row.IncludeCheckBox.Checked = isPure ? definition.PureChecked : definition.MastercardChecked;
                if (definition.IsAutoDate)
                {
                    row.ValueTextBox.Text = dateText;
                }
                else if (definition.IsAutoTime)
                {
                    row.ValueTextBox.Text = timeText;
                }
                else
                {
                    row.ValueTextBox.Text = isPure ? definition.PureValue : definition.MastercardValue;
                }
            }
            _lastAutoDate = dateText;
            _lastAutoTime = timeText;
            _activeGroupId = group.Id;

            if (isPure)
            {
                _groupLabel.Text = "PURE | ACT defaults: PURE Test Environment v2.0 Table 2 | Checked rows are sent";
                _groupLabel.BackColor = Color.FromArgb(222, 239, 255);
                _groupLabel.ForeColor = Color.FromArgb(20, 75, 130);
                if (_transactionSectionLabel != null)
                {
                    _transactionSectionLabel.Text = "TRANSACTION DATA - PURE defaults (Test Environment v2.0 Table 2)";
                }
            }
            else
            {
                _groupLabel.Text = "Mastercard | Legacy manual-test defaults | Checked rows are sent";
                _groupLabel.BackColor = Color.FromArgb(238, 238, 238);
                _groupLabel.ForeColor = SystemColors.ControlText;
                if (_transactionSectionLabel != null)
                {
                    _transactionSectionLabel.Text = "TRANSACTION DATA - Mastercard legacy TestForm defaults";
                }
            }
        }

        private void button_ResetDefaults_Click(object sender, EventArgs e)
        {
            ResetToGroupDefaults(_viewModel.CurrentCardGroup);
            _viewModel.UpdateLogText("Manual ACT parameters reset to defaults for " + _viewModel.CurrentCardGroup.DisplayName);
            MyLogManager.Log("Manual test parameters reset for " + _viewModel.CurrentCardGroup.DisplayName);
        }

        private void button_ACT_Click(object sender, EventArgs e)
        {
            SendActSignal(false, false);
        }

        private void button_LoopACT_Click(object sender, EventArgs e)
        {
            SendActSignal(true, false);
        }

        private void button_Stop_Click(object sender, EventArgs e)
        {
            _viewModel.LoopACTFlag = false;
            _viewModel.StopWorkerThread();
            _viewModel.ClearQueue();
            _viewModel.UpdateLogText("Manual test stopped (Loop ACT cleared, serial queue cleared)");
            MyLogManager.Log("Manual test Stop clicked");
        }

        private void button_DET_Click(object sender, EventArgs e)
        {
            _viewModel.DownloadSelectedConfigManually();
        }

        private bool SendActSignal(bool loop, bool automatic)
        {
            string signalJson;
            string error;
            if (!TryBuildActSignal(loop, out signalJson, out error))
            {
                string message = "Manual ACT input error: " + error;
                MyLogManager.Log(message);
                _viewModel.UpdateLogText(message);
                if (!automatic)
                {
                    MessageBox.Show(this, message, "Manual ACT", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                else
                {
                    _viewModel.LoopACTFlag = false;
                }
                return false;
            }

            try
            {
                if (loop)
                {
                    if (!_viewModel.GetWorkerThreadStatus())
                    {
                        _viewModel.StartWorkerThread();
                    }
                }
                else
                {
                    _viewModel.LoopACTFlag = false;
                }

                string label = automatic ? "Loop ACT auto-resend" : (loop ? "Loop ACT" : "Manual ACT");
                MyLogManager.Log(label + " JSON: " + signalJson);
                _viewModel.UpdateLogText(label + ": " + signalJson);
                _viewModel.SubmitManualTestSignal(signalJson);
                return true;
            }
            catch (Exception ex)
            {
                string message = "Manual ACT send failed: " + ex.Message;
                MyLogManager.Log(message);
                _viewModel.UpdateLogText(message);
                if (!automatic)
                {
                    MessageBox.Show(this, message, "Manual ACT", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                return false;
            }
        }

        /// <summary>
        /// Called (possibly from the serial receive thread) when the view model
        /// sees the end of a looped transaction and requests the next ACT.
        /// </summary>
        public void HandleLoopActRequest(string actionName)
        {
            if (IsDisposed)
            {
                return;
            }
            if (InvokeRequired)
            {
                if (IsHandleCreated)
                {
                    try
                    {
                        BeginInvoke(new Action<string>(HandleLoopActRequest), actionName);
                    }
                    catch (InvalidOperationException)
                    {
                    }
                }
                return;
            }
            if (!string.Equals(actionName, "Send", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            if (!_viewModel.LoopACTFlag)
            {
                return;
            }
            MyLogManager.Log("Manual Loop ACT auto-send requested by view model");
            SendActSignal(true, true);
        }

        /// <summary>
        /// Builds the ACT JSON from the current checked rows. Returns false with
        /// a readable error when a checked value is malformed, so invalid data
        /// is never sent to the terminal.
        /// </summary>
        public bool TryBuildActSignal(bool loop, out string signalJson, out string error)
        {
            signalJson = null;
            error = null;
            DateTime now = DateTime.Now;
            JArray signalData = new JArray();

            foreach (ManualParameterRow row in _parameterRows)
            {
                if (!row.IncludeCheckBox.Checked)
                {
                    continue;
                }

                string normalized;
                string rowError;
                if (!TryNormalizeValue(row, now, out normalized, out rowError))
                {
                    error = row.Tag + " " + rowError;
                    return false;
                }

                JObject item = new JObject();
                item["id"] = row.Tag;
                item["value"] = normalized ?? string.Empty;
                signalData.Add(item);
            }

            JObject flag = new JObject();
            flag["id"] = "ManualTestFlag";
            flag["value"] = loop ? "loop" : "true";
            signalData.Add(flag);

            JObject signal = new JObject();
            signal["signalType"] = "ACT";
            signal["signalData"] = signalData;
            signalJson = signal.ToString(Newtonsoft.Json.Formatting.None);
            return true;
        }

        private bool TryNormalizeValue(ManualParameterRow row, DateTime now, out string normalized, out string error)
        {
            normalized = null;
            error = null;
            string tag = row.Tag;
            string raw = row.ValueTextBox.Text ?? string.Empty;

            if (tag == "9A")
            {
                return TryNormalizeAutoDate(row, now, "yyMMdd", out normalized, out error);
            }
            if (tag == "9F21")
            {
                return TryNormalizeAutoTime(row, now, "HHmmss", out normalized, out error);
            }
            if (tag == "9F02" || tag == "9F03")
            {
                string digits = new string(raw.Where(char.IsDigit).ToArray());
                if (digits.Length == 0)
                {
                    error = "amount has no digits.";
                    return false;
                }
                if (digits.Length > 12)
                {
                    digits = digits.Substring(digits.Length - 12);
                }
                normalized = digits.PadLeft(12, '0');
                return true;
            }

            int expectedDigits = GetExpectedHexDigits(tag);
            if (expectedDigits > 0)
            {
                return TryNormalizeFixedHex(raw, expectedDigits, out normalized, out error);
            }
            return TryNormalizeVariableHex(raw, tag, out normalized, out error);
        }

        private bool TryNormalizeAutoDate(ManualParameterRow row, DateTime now, string format,
            out string normalized, out string error)
        {
            normalized = null;
            error = null;
            string text = StripWhitespace(row.ValueTextBox.Text ?? string.Empty);
            string nowText = now.ToString("yyMMdd");
            if (text.Length == 0 || string.Equals(text, "Current", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, _lastAutoDate, StringComparison.OrdinalIgnoreCase))
            {
                _lastAutoDate = nowText;
                row.ValueTextBox.Text = nowText;
                normalized = nowText;
                return true;
            }
            if (text.Length > 6)
            {
                text = text.Substring(text.Length - 6);
            }
            if (text.Length != 6 || !text.All(char.IsDigit))
            {
                error = "transaction date must be YYMMDD (6 digits).";
                return false;
            }
            normalized = text;
            return true;
        }

        private bool TryNormalizeAutoTime(ManualParameterRow row, DateTime now, string format,
            out string normalized, out string error)
        {
            normalized = null;
            error = null;
            string text = StripWhitespace(row.ValueTextBox.Text ?? string.Empty);
            string nowText = now.ToString("HHmmss");
            if (text.Length == 0 || string.Equals(text, "Current", StringComparison.OrdinalIgnoreCase)
                || string.Equals(text, _lastAutoTime, StringComparison.OrdinalIgnoreCase))
            {
                _lastAutoTime = nowText;
                row.ValueTextBox.Text = nowText;
                normalized = nowText;
                return true;
            }
            if (text.Length > 6)
            {
                text = text.Substring(text.Length - 6);
            }
            if (text.Length != 6 || !text.All(char.IsDigit))
            {
                error = "transaction time must be HHMMSS (6 digits).";
                return false;
            }
            normalized = text;
            return true;
        }

        private static int GetExpectedHexDigits(string tag)
        {
            switch (tag)
            {
                case "9C":
                    return 2;
                case "5F36":
                    return 2;
                case "5F57":
                    return 2;
                case "9F53":
                    return 2;
                case "5F2A":
                    return 4;
                case "DF8122":
                    return 10;
                default:
                    return 0;
            }
        }

        private static bool TryNormalizeFixedHex(string raw, int expectedDigits, out string normalized, out string error)
        {
            normalized = null;
            error = null;
            string text = StripWhitespace(raw).ToUpperInvariant();
            if (text.StartsWith("0X", StringComparison.Ordinal))
            {
                text = text.Substring(2);
            }
            if (text.Length == 0)
            {
                error = "value is required when checked.";
                return false;
            }
            if (!IsHex(text))
            {
                error = "value must be hexadecimal.";
                return false;
            }
            if (text.Length < expectedDigits)
            {
                text = text.PadLeft(expectedDigits, '0');
            }
            if (text.Length != expectedDigits)
            {
                error = "expects " + expectedDigits + " hex digits (got " + text.Length + ").";
                return false;
            }
            normalized = text;
            return true;
        }

        private static bool TryNormalizeVariableHex(string raw, string tag, out string normalized, out string error)
        {
            normalized = null;
            error = null;
            string text = StripWhitespace(raw).ToUpperInvariant();
            if (text.StartsWith("0X", StringComparison.Ordinal))
            {
                text = text.Substring(2);
            }
            if (text.Length == 0)
            {
                normalized = string.Empty;
                return true;
            }
            if (!IsHex(text))
            {
                error = "value must be hexadecimal.";
                return false;
            }
            if (text.Length % 2 != 0)
            {
                error = "hex value must contain whole bytes (even number of digits).";
                return false;
            }
            if (tag == "9F7C" && text.Length > 40)
            {
                error = "must not exceed 20 bytes (40 hex digits).";
                return false;
            }
            normalized = text;
            return true;
        }

        private static string StripWhitespace(string value)
        {
            if (value == null)
            {
                return string.Empty;
            }
            return new string(value.Where(c => !char.IsWhiteSpace(c)).ToArray());
        }

        private static bool IsHex(string value)
        {
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                bool digit = c >= '0' && c <= '9';
                bool upper = c >= 'A' && c <= 'F';
                bool lower = c >= 'a' && c <= 'f';
                if (!digit && !upper && !lower)
                {
                    return false;
                }
            }
            return true;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _toolTip.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
