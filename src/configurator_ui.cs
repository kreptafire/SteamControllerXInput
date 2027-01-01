using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace SCXInputBridge
{
    internal static class UiTheme
    {
        public static readonly Color Bg = Color.FromArgb(16, 20, 27);
        public static readonly Color PanelBg = Color.FromArgb(24, 30, 40);
        public static readonly Color CardBg = Color.FromArgb(29, 36, 48);
        public static readonly Color Border = Color.FromArgb(48, 60, 78);
        public static readonly Color Text = Color.FromArgb(228, 235, 245);
        public static readonly Color Muted = Color.FromArgb(148, 163, 184);
        public static readonly Color AccentBlue = Color.FromArgb(56, 189, 248);
        public static readonly Color AccentGreen = Color.FromArgb(34, 197, 94);
        public static readonly Color AccentPurple = Color.FromArgb(125, 95, 235);
        public static readonly Color AccentAmber = Color.FromArgb(245, 166, 35);
        public static readonly Color Danger = Color.FromArgb(190, 62, 62);
    }

    internal sealed class KeyCaptureDialog : Form
    {
        public ushort CapturedVk { get; private set; }
        public bool Ctrl { get; private set; }
        public bool Shift { get; private set; }
        public bool Alt { get; private set; }

        public KeyCaptureDialog()
        {
            Text = "Press a Key";
            ClientSize = new Size(300, 100);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            KeyPreview = true;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = UiTheme.PanelBg;
            ForeColor = UiTheme.Text;

            Label lbl = new Label
            {
                Text = "Press any keyboard key...\r\n(Esc alone cancels)",
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Fill,
                Font = new Font("Segoe UI", 9.5f)
            };
            Controls.Add(lbl);

            KeyDown += (s, e) =>
            {
                ushort vk = (ushort)e.KeyCode;
                if (vk == 0x10 || vk == 0x11 || vk == 0x12 || vk == 0xA0 || vk == 0xA1 || vk == 0xA2 || vk == 0xA3 || vk == 0xA4 || vk == 0xA5)
                    return;
                if (vk == 0x1B && !e.Control && !e.Shift && !e.Alt)
                {
                    DialogResult = DialogResult.Cancel;
                    Close();
                    return;
                }
                CapturedVk = vk;
                Ctrl = e.Control;
                Shift = e.Shift;
                Alt = e.Alt;
                e.SuppressKeyPress = true;
                DialogResult = DialogResult.OK;
                Close();
            };
        }
    }

    internal sealed class ActivatorEditorDialog : Form
    {
        private readonly ButtonBinding _binding;
        private readonly List<string> _setNames;
        private readonly ListBox _lst;
        private readonly ComboBox _cmbKind, _cmbHaptic;
        private readonly NumericUpDown _numMs, _numTurboMs;
        private readonly CheckBox _chkToggle, _chkTurbo, _chkInterrupt;
        private readonly BindingRowControl _targetRow;
        private bool _loading = false;

        public ActivatorEditorDialog(string title, ButtonBinding binding, List<string> setNames)
        {
            _binding = binding;
            _setNames = setNames;
            Text = "Activators — " + title;
            ClientSize = new Size(640, 310);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = UiTheme.Bg;
            ForeColor = UiTheme.Text;

            _lst = new ListBox
            {
                Location = new Point(12, 12),
                Size = new Size(195, 240),
                BackColor = UiTheme.CardBg,
                ForeColor = UiTheme.Text,
                BorderStyle = BorderStyle.FixedSingle
            };
            _lst.SelectedIndexChanged += (s, e) => LoadSelected();
            Controls.Add(_lst);

            Button btnAdd = MakeBtn("+ Add", 12, 260, 92, UiTheme.AccentGreen);
            Button btnRem = MakeBtn("Remove", 115, 260, 92, UiTheme.Danger);
            btnAdd.Click += (s, e) =>
            {
                ActivatorEntry ae = new ActivatorEntry();
                ae.Kind = ActivatorKind.LongPress;
                _binding.Activators.Add(ae);
                RefreshList(_binding.Activators.Count - 1);
            };
            btnRem.Click += (s, e) =>
            {
                if (_binding.Activators.Count <= 1 || _lst.SelectedIndex < 0) return;
                _binding.Activators.RemoveAt(_lst.SelectedIndex);
                RefreshList(Math.Max(0, _lst.SelectedIndex - 1));
            };
            Controls.Add(btnAdd);
            Controls.Add(btnRem);

            int rx = 224;
            Controls.Add(MakeLbl("Activator Type:", rx, 16));
            _cmbKind = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(rx + 106, 13), Size = new Size(150, 22) };
            _cmbKind.Items.AddRange(new object[] { "Regular Press", "Long Press", "Double Press", "Start Press", "Release Press" });
            _cmbKind.SelectedIndexChanged += (s, e) => SaveSelected();
            Controls.Add(_cmbKind);

            Controls.Add(MakeLbl("Timing (ms):", rx, 48));
            _numMs = new NumericUpDown { Location = new Point(rx + 106, 45), Size = new Size(80, 22), Minimum = 120, Maximum = 2500, Increment = 25, Value = 325 };
            _numMs.ValueChanged += (s, e) => SaveSelected();
            Controls.Add(_numMs);

            Controls.Add(MakeLbl("Haptics:", rx + 205, 48));
            _cmbHaptic = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(rx + 262, 45), Size = new Size(92, 22) };
            _cmbHaptic.Items.AddRange(new object[] { "Off", "Low", "Medium", "High" });
            _cmbHaptic.SelectedIndexChanged += (s, e) => SaveSelected();
            Controls.Add(_cmbHaptic);

            _chkToggle = new CheckBox { Text = "Toggle", Location = new Point(rx, 80), Size = new Size(80, 22), ForeColor = UiTheme.Text };
            _chkTurbo = new CheckBox { Text = "Turbo (Hold Repeat)", Location = new Point(rx + 88, 80), Size = new Size(146, 22), ForeColor = UiTheme.Text };
            _numTurboMs = new NumericUpDown { Location = new Point(rx + 236, 80), Size = new Size(64, 22), Minimum = 20, Maximum = 500, Increment = 10, Value = 80 };
            Controls.Add(MakeLbl("ms", rx + 306, 83));
            _chkInterrupt = new CheckBox { Text = "Interruptible", Location = new Point(rx, 108), Size = new Size(120, 22), ForeColor = UiTheme.Text };
            _chkToggle.CheckedChanged += (s, e) => SaveSelected();
            _chkTurbo.CheckedChanged += (s, e) => SaveSelected();
            _numTurboMs.ValueChanged += (s, e) => SaveSelected();
            _chkInterrupt.CheckedChanged += (s, e) => SaveSelected();
            Controls.Add(_chkToggle);
            Controls.Add(_chkTurbo);
            Controls.Add(_numTurboMs);
            Controls.Add(_chkInterrupt);

            _targetRow = new BindingRowControl("Output:", new ButtonBinding(), _setNames, false, null);
            _targetRow.Location = new Point(rx, 146);
            _targetRow.Width = 400;
            _targetRow.Changed += () => SaveSelectedTarget();
            Controls.Add(_targetRow);

            Button btnClose = MakeBtn("Done", 528, 260, 96, UiTheme.AccentBlue);
            btnClose.Click += (s, e) => { DialogResult = DialogResult.OK; Close(); };
            Controls.Add(btnClose);

            RefreshList(0);
        }

        private Label MakeLbl(string text, int x, int y)
        {
            return new Label { Text = text, Location = new Point(x, y), AutoSize = true, ForeColor = UiTheme.Muted };
        }

        private Button MakeBtn(string text, int x, int y, int w, Color bg)
        {
            return new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, 28),
                FlatStyle = FlatStyle.Flat,
                BackColor = bg,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
            };
        }

        private void RefreshList(int selIdx)
        {
            _loading = true;
            _lst.Items.Clear();
            for (int i = 0; i < _binding.Activators.Count; i++)
            {
                ActivatorEntry ae = _binding.Activators[i];
                _lst.Items.Add((i + 1) + ". " + ae.Kind.ToString() + " -> " + ae.Target.Summary());
            }
            if (_lst.Items.Count > 0)
                _lst.SelectedIndex = Math.Max(0, Math.Min(_lst.Items.Count - 1, selIdx));
            _loading = false;
            LoadSelected();
        }

        private void LoadSelected()
        {
            int idx = _lst.SelectedIndex;
            if (idx < 0 || idx >= _binding.Activators.Count) return;
            _loading = true;
            ActivatorEntry ae = _binding.Activators[idx];
            _cmbKind.SelectedIndex = (int)ae.Kind;
            _numMs.Value = Math.Max(120, Math.Min(2500, ae.HoldOrWindowMs));
            _numMs.Enabled = (ae.Kind == ActivatorKind.LongPress || ae.Kind == ActivatorKind.DoublePress);
            _cmbHaptic.SelectedIndex = (int)ae.Haptic;
            _chkToggle.Checked = ae.Toggle;
            _chkTurbo.Checked = ae.Turbo;
            _numTurboMs.Value = Math.Max(20, Math.Min(500, ae.TurboRateMs));
            _numTurboMs.Enabled = ae.Turbo;
            _chkInterrupt.Checked = ae.Interruptible;
            _targetRow.SetTarget(ae.Target);
            _loading = false;
        }

        private void SaveSelected()
        {
            if (_loading) return;
            int idx = _lst.SelectedIndex;
            if (idx < 0 || idx >= _binding.Activators.Count) return;
            ActivatorEntry ae = _binding.Activators[idx];
            ae.Kind = (ActivatorKind)_cmbKind.SelectedIndex;
            ae.HoldOrWindowMs = (int)_numMs.Value;
            _numMs.Enabled = (ae.Kind == ActivatorKind.LongPress || ae.Kind == ActivatorKind.DoublePress);
            ae.Haptic = (HapticStrength)_cmbHaptic.SelectedIndex;
            ae.Toggle = _chkToggle.Checked;
            ae.Turbo = _chkTurbo.Checked;
            ae.TurboRateMs = (int)_numTurboMs.Value;
            _numTurboMs.Enabled = ae.Turbo;
            ae.Interruptible = _chkInterrupt.Checked;
            _lst.Items[idx] = (idx + 1) + ". " + ae.Kind.ToString() + " -> " + ae.Target.Summary();
        }

        private void SaveSelectedTarget()
        {
            if (_loading) return;
            int idx = _lst.SelectedIndex;
            if (idx < 0 || idx >= _binding.Activators.Count) return;
            ActivatorEntry ae = _binding.Activators[idx];
            ae.Target = _targetRow.GetTargetCopy();
            _lst.Items[idx] = (idx + 1) + ". " + ae.Kind.ToString() + " -> " + ae.Target.Summary();
        }
    }

    internal sealed class BindingRowControl : UserControl
    {
        private readonly string _title;
        private readonly ButtonBinding _binding;
        private readonly List<string> _setNames;
        private readonly ComboBox _cmbKind;
        private readonly ComboBox _cmbGamepad;
        private readonly ComboBox _cmbKey;
        private readonly Button _btnCap;
        private readonly CheckBox _chkCtrl, _chkShift, _chkAlt;
        private readonly ComboBox _cmbMouse;
        private readonly ComboBox _cmbSet;
        private readonly CheckBox _chkSetHold;
        private readonly Label _lblUdp;
        private readonly Button _btnAct;
        private bool _updating = false;

        public event Action Changed;

        public BindingRowControl(string title, ButtonBinding binding, List<string> setNames, bool showActivatorsBtn, Action onChanged)
        {
            _title = title;
            _binding = binding != null ? binding : ButtonBinding.None();
            _setNames = setNames != null ? setNames : new List<string>();
            if (onChanged != null) Changed += onChanged;

            Height = 32;
            Width = 710;
            BackColor = Color.Transparent;

            Label lbl = new Label
            {
                Text = title,
                Location = new Point(2, 7),
                Size = new Size(124, 18),
                ForeColor = UiTheme.Text,
                Font = new Font("Segoe UI", 8.5f, FontStyle.Bold)
            };
            Controls.Add(lbl);

            _cmbKind = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(128, 4), Size = new Size(98, 22) };
            _cmbKind.Items.AddRange(new object[] { "None", "Gamepad", "Keyboard", "Mouse", "Action Set", "UDP (Plugin)" });
            _cmbKind.SelectedIndexChanged += (s, e) => { if (!_updating) { PushToBinding(); UpdateVisibility(); FireChanged(); } };
            Controls.Add(_cmbKind);

            int tx = 234;
            _cmbGamepad = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(tx, 4), Size = new Size(146, 22) };
            Array gpVals = Enum.GetValues(typeof(GamepadButton));
            for (int i = 0; i < gpVals.Length; i++) _cmbGamepad.Items.Add(gpVals.GetValue(i));
            _cmbGamepad.SelectedIndexChanged += (s, e) => { if (!_updating) { PushToBinding(); FireChanged(); } };
            Controls.Add(_cmbGamepad);

            _cmbKey = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(tx, 4), Size = new Size(112, 22) };
            for (int i = 0; i < KeyCatalog.All.Length; i++) _cmbKey.Items.Add(KeyCatalog.All[i]);
            _cmbKey.SelectedIndexChanged += (s, e) => { if (!_updating) { PushToBinding(); FireChanged(); } };
            Controls.Add(_cmbKey);

            _btnCap = new Button { Text = "Cap", Location = new Point(tx + 116, 4), Size = new Size(38, 22), FlatStyle = FlatStyle.Flat, BackColor = UiTheme.Border, ForeColor = UiTheme.Text, Font = new Font("Segoe UI", 7.2f) };
            _btnCap.Click += (s, e) =>
            {
                using (KeyCaptureDialog d = new KeyCaptureDialog())
                {
                    if (d.ShowDialog(FindForm()) == DialogResult.OK)
                    {
                        _updating = true;
                        SelectKeyVk(d.CapturedVk);
                        _chkCtrl.Checked = d.Ctrl;
                        _chkShift.Checked = d.Shift;
                        _chkAlt.Checked = d.Alt;
                        _updating = false;
                        PushToBinding();
                        FireChanged();
                    }
                }
            };
            Controls.Add(_btnCap);

            _chkCtrl = new CheckBox { Text = "C", Location = new Point(tx + 158, 6), Size = new Size(34, 18), ForeColor = UiTheme.Muted };
            _chkShift = new CheckBox { Text = "S", Location = new Point(tx + 192, 6), Size = new Size(34, 18), ForeColor = UiTheme.Muted };
            _chkAlt = new CheckBox { Text = "A", Location = new Point(tx + 226, 6), Size = new Size(34, 18), ForeColor = UiTheme.Muted };
            _chkCtrl.CheckedChanged += (s, e) => { if (!_updating) { PushToBinding(); FireChanged(); } };
            _chkShift.CheckedChanged += (s, e) => { if (!_updating) { PushToBinding(); FireChanged(); } };
            _chkAlt.CheckedChanged += (s, e) => { if (!_updating) { PushToBinding(); FireChanged(); } };
            Controls.Add(_chkCtrl);
            Controls.Add(_chkShift);
            Controls.Add(_chkAlt);

            _cmbMouse = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(tx, 4), Size = new Size(146, 22) };
            Array mVals = Enum.GetValues(typeof(MouseAction));
            for (int i = 0; i < mVals.Length; i++) _cmbMouse.Items.Add(mVals.GetValue(i));
            _cmbMouse.SelectedIndexChanged += (s, e) => { if (!_updating) { PushToBinding(); FireChanged(); } };
            Controls.Add(_cmbMouse);

            _cmbSet = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(tx, 4), Size = new Size(146, 22) };
            for (int i = 0; i < _setNames.Count; i++) _cmbSet.Items.Add(_setNames[i]);
            _cmbSet.SelectedIndexChanged += (s, e) => { if (!_updating) { PushToBinding(); FireChanged(); } };
            Controls.Add(_cmbSet);

            _chkSetHold = new CheckBox { Text = "Hold", Location = new Point(tx + 152, 6), Size = new Size(56, 18), ForeColor = UiTheme.Muted };
            _chkSetHold.CheckedChanged += (s, e) => { if (!_updating) { PushToBinding(); FireChanged(); } };
            Controls.Add(_chkSetHold);

            _lblUdp = new Label
            {
                Text = "UDP 127.0.0.1:41955 (Plugin)",
                Location = new Point(tx, 7),
                Size = new Size(210, 18),
                ForeColor = UiTheme.AccentBlue,
                Font = new Font("Segoe UI", 8.2f, FontStyle.Bold)
            };
            Controls.Add(_lblUdp);

            if (showActivatorsBtn)
            {
                _btnAct = new Button
                {
                    Text = "Act...",
                    Location = new Point(Width - 78, 3),
                    Size = new Size(74, 24),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Color.FromArgb(40, 50, 66),
                    ForeColor = UiTheme.Text,
                    Font = new Font("Segoe UI", 7.8f),
                    Anchor = AnchorStyles.Top | AnchorStyles.Right
                };
                _btnAct.Click += (s, e) =>
                {
                    using (ActivatorEditorDialog dlg = new ActivatorEditorDialog(_title, _binding, _setNames))
                    {
                        dlg.ShowDialog(FindForm());
                        LoadFromBinding();
                        FireChanged();
                    }
                };
                Controls.Add(_btnAct);
            }

            LoadFromBinding();
        }

        private void SelectKeyVk(ushort vk)
        {
            for (int i = 0; i < KeyCatalog.All.Length; i++)
            {
                if (KeyCatalog.All[i].Vk == vk)
                {
                    _cmbKey.SelectedIndex = i;
                    return;
                }
            }
            _cmbKey.SelectedIndex = 0;
        }

        public void SetTarget(BindingTarget t)
        {
            _binding.Primary.Target = t != null ? t.Clone() : BindingTarget.None();
            LoadFromBinding();
        }

        public BindingTarget GetTargetCopy()
        {
            return _binding.Primary.Target.Clone();
        }

        private void LoadFromBinding()
        {
            _updating = true;
            BindingTarget t = _binding.Primary.Target;
            _cmbKind.SelectedIndex = (int)t.Kind;
            _cmbGamepad.SelectedIndex = (int)t.Gamepad;
            SelectKeyVk(t.KeyVk);
            _chkCtrl.Checked = t.KeyCtrl;
            _chkShift.Checked = t.KeyShift;
            _chkAlt.Checked = t.KeyAlt;
            _cmbMouse.SelectedIndex = (int)t.Mouse;
            if (!string.IsNullOrEmpty(t.ActionSetName))
            {
                int idx = _cmbSet.Items.IndexOf(t.ActionSetName);
                _cmbSet.SelectedIndex = idx >= 0 ? idx : (_cmbSet.Items.Count > 0 ? 0 : -1);
            }
            else
            {
                _cmbSet.SelectedIndex = _cmbSet.Items.Count > 0 ? 0 : -1;
            }
            _chkSetHold.Checked = t.ActionSetHold;
            if (_btnAct != null)
            {
                int cnt = _binding.Activators.Count;
                _btnAct.Text = cnt > 1 ? ("Act (" + cnt + ")") : "Act...";
            }
            UpdateVisibility();
            _updating = false;
        }

        private void PushToBinding()
        {
            BindingTarget t = _binding.Primary.Target;
            t.Kind = (OutputKind)_cmbKind.SelectedIndex;
            t.Gamepad = _cmbGamepad.SelectedIndex >= 0 ? (GamepadButton)_cmbGamepad.SelectedIndex : GamepadButton.None;
            int kIdx = _cmbKey.SelectedIndex;
            t.KeyVk = (kIdx >= 0 && kIdx < KeyCatalog.All.Length) ? KeyCatalog.All[kIdx].Vk : (ushort)0;
            t.KeyCtrl = _chkCtrl.Checked;
            t.KeyShift = _chkShift.Checked;
            t.KeyAlt = _chkAlt.Checked;
            t.Mouse = _cmbMouse.SelectedIndex >= 0 ? (MouseAction)_cmbMouse.SelectedIndex : MouseAction.None;
            t.ActionSetName = _cmbSet.SelectedItem != null ? _cmbSet.SelectedItem.ToString() : "";
            t.ActionSetHold = _chkSetHold.Checked;
        }

        private void UpdateVisibility()
        {
            OutputKind k = (OutputKind)_cmbKind.SelectedIndex;
            _cmbGamepad.Visible = (k == OutputKind.Gamepad);
            _cmbKey.Visible = (k == OutputKind.Keyboard);
            _btnCap.Visible = (k == OutputKind.Keyboard);
            _chkCtrl.Visible = (k == OutputKind.Keyboard);
            _chkShift.Visible = (k == OutputKind.Keyboard);
            _chkAlt.Visible = (k == OutputKind.Keyboard);
            _cmbMouse.Visible = (k == OutputKind.Mouse);
            _cmbSet.Visible = (k == OutputKind.ActionSet);
            _chkSetHold.Visible = (k == OutputKind.ActionSet);
            _lblUdp.Visible = (k == OutputKind.UdpPlugin);
        }

        private void FireChanged()
        {
            if (Changed != null) Changed();
        }
    }

    internal sealed class OverviewSchematic : Panel
    {
        private ActionSetConfig _set;
        private readonly Action<string> _onNavigate;
        private readonly Font _fTitle = new Font("Segoe UI", 9.0f, FontStyle.Bold);
        private readonly Font _fTag = new Font("Consolas", 7.8f);
        private readonly List<KeyValuePair<Rectangle, string>> _hotspots = new List<KeyValuePair<Rectangle, string>>();

        public OverviewSchematic(Action<string> onNavigate)
        {
            _onNavigate = onNavigate;
            DoubleBuffered = true;
            BackColor = UiTheme.Bg;
            Size = new Size(710, 480);
            Cursor = Cursors.Hand;
            MouseClick += (s, e) =>
            {
                for (int i = 0; i < _hotspots.Count; i++)
                {
                    if (_hotspots[i].Key.Contains(e.Location) && _onNavigate != null)
                    {
                        _onNavigate(_hotspots[i].Value);
                        return;
                    }
                }
            };
        }

        public void SetActionSet(ActionSetConfig set)
        {
            _set = set;
            Invalidate();
        }

        private void DrawCard(Graphics g, int x, int y, int w, int h, string title, string line1, string line2, Color accent, string navPage)
        {
            Rectangle r = new Rectangle(x, y, w, h);
            _hotspots.Add(new KeyValuePair<Rectangle, string>(r, navPage));
            using (SolidBrush bg = new SolidBrush(UiTheme.CardBg)) g.FillRectangle(bg, r);
            using (Pen pen = new Pen(accent, 1.5f)) g.DrawRectangle(pen, r);
            using (SolidBrush bar = new SolidBrush(accent)) g.FillRectangle(bar, x, y, 4, h);
            using (SolidBrush tb = new SolidBrush(UiTheme.Text)) g.DrawString(title, _fTitle, tb, x + 10, y + 6);
            using (SolidBrush sb = new SolidBrush(UiTheme.Muted))
            {
                g.DrawString(line1, _fTag, sb, x + 10, y + 26);
                if (!string.IsNullOrEmpty(line2)) g.DrawString(line2, _fTag, sb, x + 10, y + 42);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            _hotspots.Clear();
            if (_set == null) return;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            // Stylized center controller silhouette
            Rectangle center = new Rectangle(215, 110, 280, 240);
            using (SolidBrush body = new SolidBrush(Color.FromArgb(34, 42, 56)))
                g.FillEllipse(body, center.X, center.Y + 12, center.Width, center.Height - 24);
            using (Pen rim = new Pen(UiTheme.Border, 2f))
                g.DrawEllipse(rim, center.X, center.Y + 12, center.Width, center.Height - 24);
            using (SolidBrush padB = new SolidBrush(Color.FromArgb(20, 26, 36)))
            using (Pen padP = new Pen(UiTheme.AccentBlue, 1.6f))
            {
                g.FillEllipse(padB, 238, 162, 74, 74); g.DrawEllipse(padP, 238, 162, 74, 74);
                g.FillEllipse(padB, 398, 162, 74, 74); g.DrawEllipse(padP, 398, 162, 74, 74);
            }
            using (Pen gp = new Pen(UiTheme.AccentGreen, 3f))
                g.DrawEllipse(gp, 336, 178, 38, 38);
            using (SolidBrush hint = new SolidBrush(UiTheme.Muted))
                g.DrawString("Click any box to edit", _fTag, hint, 290, 262);

            DrawCard(g, 14, 14, 195, 62, "L2 Trigger", "Analog: " + _set.LeftTrigger.AnalogMode, "Soft: " + _set.LeftTrigger.SoftPull.Summary(), UiTheme.AccentBlue, "Triggers");
            DrawCard(g, 501, 14, 195, 62, "R2 Trigger", "Analog: " + _set.RightTrigger.AnalogMode, "Soft: " + _set.RightTrigger.SoftPull.Summary(), UiTheme.AccentBlue, "Triggers");

            DrawCard(g, 14, 92, 195, 62, "L1 / Menu / STEAM", "L1: " + _set.GetButton(ControlSlot.L1).Summary(), "Menu: " + _set.GetButton(ControlSlot.Menu).Summary(), UiTheme.AccentGreen, "Buttons");
            DrawCard(g, 501, 92, 195, 62, "ABXY / R1 / View", "A/B: " + _set.GetButton(ControlSlot.A).Summary() + " / " + _set.GetButton(ControlSlot.B).Summary(), "X/Y: " + _set.GetButton(ControlSlot.X).Summary() + " / " + _set.GetButton(ControlSlot.Y).Summary(), UiTheme.AccentGreen, "Buttons");

            DrawCard(g, 14, 170, 195, 62, "Left Trackpad", "Mode: " + _set.LeftPad.Mode, "Click: " + _set.LeftPad.ClickAction.Summary(), _set.LeftPad.Mode == PadMode.UdpPlugin ? UiTheme.AccentBlue : UiTheme.AccentPurple, "Trackpads");
            DrawCard(g, 501, 170, 195, 62, "Right Trackpad", "Mode: " + _set.RightPad.Mode, "Click: " + _set.RightPad.ClickAction.Summary(), _set.RightPad.Mode == PadMode.UdpPlugin ? UiTheme.AccentBlue : UiTheme.AccentPurple, "Trackpads");

            DrawCard(g, 14, 248, 195, 62, "Left Joystick", "Mode: " + _set.LeftStick.Mode, "DZ: " + (int)(_set.LeftStick.InnerDeadzone * 100) + "% (" + _set.LeftStick.DeadzoneShape + ")", UiTheme.AccentGreen, "Joysticks");
            DrawCard(g, 501, 248, 195, 62, "Right Joystick", "Mode: " + _set.RightStick.Mode, "DZ: " + (int)(_set.RightStick.InnerDeadzone * 100) + "% (" + _set.RightStick.DeadzoneShape + ")", UiTheme.AccentGreen, "Joysticks");

            DrawCard(g, 14, 326, 195, 62, "Back Grips (L4 / L5)", "L4: " + _set.GetButton(ControlSlot.L4).Summary(), "L5: " + _set.GetButton(ControlSlot.L5).Summary(), UiTheme.AccentAmber, "Grips");
            DrawCard(g, 501, 326, 195, 62, "Back Grips (R4 / R5)", "R4: " + _set.GetButton(ControlSlot.R4).Summary(), "R5: " + _set.GetButton(ControlSlot.R5).Summary(), UiTheme.AccentAmber, "Grips");

            DrawCard(g, 240, 386, 230, 64, "Gyroscope", "Mode: " + _set.Gyro.Mode, "Act: " + _set.Gyro.Activation + " (" + _set.Gyro.SteerAxis + ")", _set.Gyro.Mode == GyroMode.UdpPlugin ? UiTheme.AccentBlue : UiTheme.AccentPurple, "Gyro");
            DrawCard(g, 14, 404, 195, 54, "D-Pad", _set.DpadUdpOverride ? "UDP (Plugin)" : ("Up: " + _set.GetButton(ControlSlot.DpadUp).Summary()), "", UiTheme.AccentGreen, "DPad");
            DrawCard(g, 501, 404, 195, 54, "Mode Switch & Steam", "View/QAM/STEAM + Toast", "", UiTheme.Border, "General");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _fTitle.Dispose(); _fTag.Dispose(); }
            base.Dispose(disposing);
        }
    }

    internal sealed class SteamImportDialog : Form
    {
        private readonly ProfileStore _store;
        private readonly ComboBox _cmbCat;
        private readonly TextBox _txtSearch;
        private readonly ListView _lv;
        private readonly TextBox _txtPreview;
        private readonly List<SteamConfigEntry> _all;
        private readonly List<SteamConfigEntry> _filtered = new List<SteamConfigEntry>();
        private string _selectedPath = "";

        public ControllerProfile ImportedProfile { get; private set; }

        public SteamImportDialog(ProfileStore store)
        {
            _store = store;
            Text = "Copy / Import Steam Controller Profile (.vdf)";
            ClientSize = new Size(780, 520);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            BackColor = UiTheme.Bg;
            ForeColor = UiTheme.Text;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            _all = SteamDiscovery.DiscoverConfigs();

            Controls.Add(new Label { Text = "Source:", Location = new Point(12, 16), AutoSize = true, ForeColor = UiTheme.Muted });
            _cmbCat = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(62, 12), Size = new Size(160, 22) };
            _cmbCat.Items.AddRange(new object[] { "All Sources", "My Steam Configs", "Steam Templates", "Workshop Layouts" });
            _cmbCat.SelectedIndex = 0;
            _cmbCat.SelectedIndexChanged += (s, e) => PopulateList();
            Controls.Add(_cmbCat);

            Controls.Add(new Label { Text = "Search:", Location = new Point(236, 16), AutoSize = true, ForeColor = UiTheme.Muted });
            _txtSearch = new TextBox { Location = new Point(286, 12), Size = new Size(210, 22), BackColor = UiTheme.CardBg, ForeColor = UiTheme.Text };
            _txtSearch.TextChanged += (s, e) => PopulateList();
            Controls.Add(_txtSearch);

            Button btnBrowse = new Button { Text = "Browse .vdf...", Location = new Point(508, 10), Size = new Size(110, 26), FlatStyle = FlatStyle.Flat, BackColor = UiTheme.PanelBg, ForeColor = UiTheme.Text };
            btnBrowse.Click += (s, e) => BrowseFile();
            Controls.Add(btnBrowse);

            Label lblCount = new Label { Text = _all.Count + " found", Location = new Point(628, 16), Size = new Size(140, 18), ForeColor = UiTheme.AccentBlue, TextAlign = ContentAlignment.MiddleRight };
            Controls.Add(lblCount);

            _lv = new ListView
            {
                Location = new Point(12, 46),
                Size = new Size(490, 418),
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                BackColor = UiTheme.CardBg,
                ForeColor = UiTheme.Text,
                BorderStyle = BorderStyle.FixedSingle
            };
            _lv.Columns.Add("Profile Name", 190);
            _lv.Columns.Add("Game / Source", 145);
            _lv.Columns.Add("Controller", 95);
            _lv.Columns.Add("Modified", 55);
            _lv.SelectedIndexChanged += (s, e) => PreviewSelected();
            Controls.Add(_lv);

            _txtPreview = new TextBox
            {
                Location = new Point(514, 46),
                Size = new Size(254, 418),
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = UiTheme.PanelBg,
                ForeColor = UiTheme.Text,
                Font = new Font("Consolas", 8.2f),
                BorderStyle = BorderStyle.FixedSingle
            };
            Controls.Add(_txtPreview);

            Button btnImport = new Button
            {
                Text = "Copy as New Profile",
                Location = new Point(514, 474),
                Size = new Size(164, 32),
                FlatStyle = FlatStyle.Flat,
                BackColor = UiTheme.AccentGreen,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9.0f, FontStyle.Bold)
            };
            btnImport.Click += (s, e) => DoImport();
            Controls.Add(btnImport);

            Button btnCancel = new Button
            {
                Text = "Cancel",
                Location = new Point(686, 474),
                Size = new Size(82, 32),
                FlatStyle = FlatStyle.Flat,
                BackColor = UiTheme.PanelBg,
                ForeColor = UiTheme.Text
            };
            btnCancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };
            Controls.Add(btnCancel);

            PopulateList();
        }

        private void PopulateList()
        {
            string cat = _cmbCat.SelectedIndex <= 0 ? "" : _cmbCat.SelectedItem.ToString();
            string q = (_txtSearch.Text ?? "").Trim().ToLowerInvariant();
            _filtered.Clear();
            _lv.Items.Clear();

            for (int i = 0; i < _all.Count; i++)
            {
                SteamConfigEntry e = _all[i];
                if (cat.Length > 0 && !string.Equals(e.SourceCategory, cat, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (q.Length > 0)
                {
                    string hay = (e.DisplayName + " " + e.GameOrFolder + " " + e.ControllerType).ToLowerInvariant();
                    if (!hay.Contains(q)) continue;
                }
                _filtered.Add(e);
                ListViewItem lvi = new ListViewItem(e.DisplayName);
                lvi.SubItems.Add(e.GameOrFolder);
                lvi.SubItems.Add(e.ControllerType.Replace("controller_", ""));
                lvi.SubItems.Add(e.ModifiedUtc.ToLocalTime().ToString("MM/dd"));
                _lv.Items.Add(lvi);
            }
            if (_lv.Items.Count > 0) _lv.Items[0].Selected = true;
            else _txtPreview.Text = "No matching Steam VDF configs found.\r\nUse 'Browse .vdf...' to open any file manually.";
        }

        private void BrowseFile()
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Filter = "Steam Controller Config (*.vdf)|*.vdf|All Files (*.*)|*.*";
                string sr = SteamDiscovery.FindSteamRoot();
                if (!string.IsNullOrEmpty(sr)) ofd.InitialDirectory = sr;
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    _selectedPath = ofd.FileName;
                    ShowPreview(_selectedPath);
                }
            }
        }

        private void PreviewSelected()
        {
            if (_lv.SelectedIndices.Count == 0) return;
            int idx = _lv.SelectedIndices[0];
            if (idx < 0 || idx >= _filtered.Count) return;
            _selectedPath = _filtered[idx].FilePath;
            ShowPreview(_selectedPath);
        }

        private void ShowPreview(string path)
        {
            try
            {
                SteamImportResult r = SteamVdfImporter.ImportFile(path);
                ControllerProfile p = r.Profile;
                StringWriter sw = new StringWriter();
                sw.WriteLine("Profile: " + p.Name);
                sw.WriteLine("File:    " + Path.GetFileName(path));
                sw.WriteLine("Sets:    " + p.ActionSets.Count);
                sw.WriteLine("Bound:   " + r.ImportedCount + " action(s)");
                if (r.SkippedSteamNativeCount > 0)
                    sw.WriteLine("Skipped: " + r.SkippedSteamNativeCount + " Steam-native API");
                sw.WriteLine("----------------------------");
                ActionSetConfig s = p.PrimarySet;
                sw.WriteLine("L-Stick: " + s.LeftStick.Mode);
                sw.WriteLine("R-Stick: " + s.RightStick.Mode);
                sw.WriteLine("L-Pad:   " + s.LeftPad.Mode);
                sw.WriteLine("R-Pad:   " + s.RightPad.Mode);
                sw.WriteLine("Gyro:    " + s.Gyro.Mode + " (" + s.Gyro.Activation + ")");
                sw.WriteLine("L2/R2:   " + s.LeftTrigger.AnalogMode + " / " + s.RightTrigger.AnalogMode);
                sw.WriteLine("L4/L5:   " + s.GetButton(ControlSlot.L4).Summary() + " / " + s.GetButton(ControlSlot.L5).Summary());
                sw.WriteLine("R4/R5:   " + s.GetButton(ControlSlot.R4).Summary() + " / " + s.GetButton(ControlSlot.R5).Summary());
                sw.WriteLine("A/B/X/Y: " + s.GetButton(ControlSlot.A).Summary() + " | " + s.GetButton(ControlSlot.B).Summary());
                sw.WriteLine("         " + s.GetButton(ControlSlot.X).Summary() + " | " + s.GetButton(ControlSlot.Y).Summary());
                _txtPreview.Text = sw.ToString();
            }
            catch (Exception ex)
            {
                _txtPreview.Text = "Could not parse VDF:\r\n" + ex.Message;
            }
        }

        private void DoImport()
        {
            if (string.IsNullOrEmpty(_selectedPath) || !File.Exists(_selectedPath))
            {
                MessageBox.Show(this, "Select a Steam profile or browse for a .vdf file first.", "Import Steam Profile", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try
            {
                SteamImportResult r = SteamVdfImporter.ImportFile(_selectedPath);
                ControllerProfile p = r.Profile;
                p.Id = _store.MakeSafeId(p.Name);
                _store.SaveProfile(p);
                ImportedProfile = p;
                string note = "Imported " + r.ImportedCount + " binding(s) into \"" + p.Name + "\".";
                if (r.SkippedSteamNativeCount > 0)
                    note += "\r\n\r\nSkipped " + r.SkippedSteamNativeCount + " Steam-native game_action binding(s) (not available outside Steam Input).";
                MessageBox.Show(this, note, "Steam Profile Imported", MessageBoxButtons.OK, MessageBoxIcon.Information);
                DialogResult = DialogResult.OK;
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Import failed:\r\n" + ex.Message, "Import Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    internal sealed class ConfiguratorForm : Form
    {
        private readonly DriverEngine _engine;
        private readonly Action _openTester;
        private readonly ComboBox _cmbProfile;
        private readonly ComboBox _cmbSet;
        private readonly TextBox _txtAppExe;
        private readonly Label _lblDirty;
        private readonly Panel _content;
        private readonly List<Button> _navBtns = new List<Button>();
        private ControllerProfile _editing;
        private int _setIdx = 0;
        private string _activePage = "Overview";
        private bool _updatingHeader = false;

        public ConfiguratorForm(DriverEngine engine, Action openTester)
        {
            _engine = engine;
            _openTester = openTester;

            Text = "Steam Controller (Xinput) — Configurator & Profiles";
            ClientSize = new Size(980, 650);
            MinimumSize = new Size(940, 600);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = UiTheme.Bg;
            ForeColor = UiTheme.Text;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

            // Top Toolbar
            Panel top = new Panel { Dock = DockStyle.Top, Height = 82, BackColor = UiTheme.PanelBg };
            Controls.Add(top);

            top.Controls.Add(new Label { Text = "Profile:", Location = new Point(12, 14), AutoSize = true, ForeColor = UiTheme.Muted });
            _cmbProfile = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(62, 10), Size = new Size(260, 24) };
            _cmbProfile.SelectedIndexChanged += (s, e) => OnProfileSelected();
            top.Controls.Add(_cmbProfile);

            Button btnNew = MakeTopBtn("New", 332, 9, 52, UiTheme.CardBg);
            Button btnDup = MakeTopBtn("Duplicate", 390, 9, 76, UiTheme.CardBg);
            Button btnImport = MakeTopBtn("Import from Steam...", 472, 9, 142, UiTheme.AccentBlue);
            Button btnSave = MakeTopBtn("Save", 620, 9, 64, UiTheme.AccentGreen);
            Button btnDel = MakeTopBtn("Delete", 690, 9, 64, UiTheme.Danger);
            Button btnTester = MakeTopBtn("Hardware Tester...", 830, 9, 136, Color.FromArgb(28, 72, 108));
            btnTester.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            btnNew.Click += (s, e) => CreateNewProfile();
            btnDup.Click += (s, e) => DuplicateCurrent();
            btnImport.Click += (s, e) => OpenSteamImport();
            btnSave.Click += (s, e) => SaveCurrent();
            btnDel.Click += (s, e) => DeleteCurrent();
            btnTester.Click += (s, e) => { if (_openTester != null) _openTester(); };
            top.Controls.AddRange(new Control[] { btnNew, btnDup, btnImport, btnSave, btnDel, btnTester });

            top.Controls.Add(new Label { Text = "Auto-Switch .exe:", Location = new Point(12, 48), AutoSize = true, ForeColor = UiTheme.Muted });
            _txtAppExe = new TextBox { Location = new Point(122, 45), Size = new Size(165, 22), BackColor = UiTheme.CardBg, ForeColor = UiTheme.Text };
            _txtAppExe.TextChanged += (s, e) => { if (!_updatingHeader && _editing != null) { _editing.AppExe = _txtAppExe.Text.Trim(); MarkDirty(); } };
            top.Controls.Add(_txtAppExe);

            Button btnPickApp = MakeTopBtn("Pick...", 292, 44, 54, UiTheme.CardBg);
            btnPickApp.Click += (s, e) => PickRunningApp();
            top.Controls.Add(btnPickApp);

            top.Controls.Add(new Label { Text = "Action Set:", Location = new Point(366, 48), AutoSize = true, ForeColor = UiTheme.Muted });
            _cmbSet = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(436, 45), Size = new Size(155, 22) };
            _cmbSet.SelectedIndexChanged += (s, e) => { if (!_updatingHeader) { _setIdx = Math.Max(0, _cmbSet.SelectedIndex); RenderPage(); } };
            top.Controls.Add(_cmbSet);

            Button btnAddSet = MakeTopBtn("+ Set", 597, 44, 52, UiTheme.CardBg);
            Button btnRemSet = MakeTopBtn("- Set", 654, 44, 52, UiTheme.CardBg);
            btnAddSet.Click += (s, e) => AddActionSet();
            btnRemSet.Click += (s, e) => RemoveActionSet();
            top.Controls.Add(btnAddSet);
            top.Controls.Add(btnRemSet);

            _lblDirty = new Label { Text = "", Location = new Point(724, 48), Size = new Size(240, 18), ForeColor = UiTheme.AccentAmber, TextAlign = ContentAlignment.MiddleRight, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            top.Controls.Add(_lblDirty);

            // Left Nav Sidebar
            Panel nav = new Panel { Dock = DockStyle.Left, Width = 200, BackColor = Color.FromArgb(20, 25, 33) };
            Controls.Add(nav);

            string[] navPages = new string[] { "Overview", "Buttons", "Grips", "DPad", "Triggers", "Joysticks", "Trackpads", "Gyro", "General" };
            string[] navLabels = new string[]
            {
                "Overview",
                "Buttons (ABXY / L1-R1)",
                "Back Grips (L4/L5/R4/R5)",
                "D-Pad",
                "Triggers (L2 / R2)",
                "Joysticks (L / R)",
                "Trackpads (L / R)",
                "Gyroscope",
                "Mode Switch & General"
            };
            for (int i = 0; i < navPages.Length; i++)
            {
                string page = navPages[i];
                Button b = new Button
                {
                    Text = "  " + navLabels[i],
                    Tag = page,
                    TextAlign = ContentAlignment.MiddleLeft,
                    Location = new Point(6, 12 + i * 38),
                    Size = new Size(188, 32),
                    FlatStyle = FlatStyle.Flat,
                    BackColor = Color.Transparent,
                    ForeColor = UiTheme.Text,
                    Font = new Font("Segoe UI", 8.8f)
                };
                b.FlatAppearance.BorderSize = 0;
                b.Click += (s, e) => NavigateTo(page);
                nav.Controls.Add(b);
                _navBtns.Add(b);
            }

            // Right scrollable content
            _content = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = UiTheme.Bg, Padding = new Padding(12) };
            Controls.Add(_content);
            _content.BringToFront();

            FormClosing += (s, e) =>
            {
                if (e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
            };

            ReloadProfiles(_engine.Settings.ActiveProfileId);
        }

        private Button MakeTopBtn(string text, int x, int y, int w, Color bg)
        {
            return new Button
            {
                Text = text,
                Location = new Point(x, y),
                Size = new Size(w, 25),
                FlatStyle = FlatStyle.Flat,
                BackColor = bg,
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 8.2f, FontStyle.Bold)
            };
        }

        public void OpenSteamImport()
        {
            using (SteamImportDialog dlg = new SteamImportDialog(_engine.Profiles))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.ImportedProfile != null)
                {
                    _engine.Settings.SetActiveProfileId(dlg.ImportedProfile.Id);
                    ReloadProfiles(dlg.ImportedProfile.Id);
                }
            }
        }

        public void ReloadProfiles(string selectId)
        {
            _updatingHeader = true;
            ControllerProfile[] all = _engine.Profiles.ListAll();
            _cmbProfile.Items.Clear();
            int selIdx = 0;
            for (int i = 0; i < all.Length; i++)
            {
                _cmbProfile.Items.Add(all[i]);
                if (string.Equals(all[i].Id, selectId, StringComparison.OrdinalIgnoreCase))
                    selIdx = i;
            }
            if (_cmbProfile.Items.Count > 0) _cmbProfile.SelectedIndex = selIdx;
            _updatingHeader = false;
            OnProfileSelected();
        }

        private void OnProfileSelected()
        {
            if (_updatingHeader) return;
            ControllerProfile sel = _cmbProfile.SelectedItem as ControllerProfile;
            if (sel == null) return;
            _editing = sel;
            _engine.Settings.SetActiveProfileId(sel.Id);
            _setIdx = 0;
            _updatingHeader = true;
            _txtAppExe.Text = sel.AppExe ?? "";
            _txtAppExe.Enabled = !sel.BuiltIn;
            RefreshSetCombo();
            _lblDirty.Text = sel.BuiltIn ? "Built-in (Duplicate/Save to edit)" : "";
            _updatingHeader = false;
            NavigateTo(_activePage);
        }

        private void RefreshSetCombo()
        {
            _cmbSet.Items.Clear();
            if (_editing == null) return;
            for (int i = 0; i < _editing.ActionSets.Count; i++)
                _cmbSet.Items.Add(_editing.ActionSets[i].Name);
            if (_setIdx >= _cmbSet.Items.Count) _setIdx = 0;
            if (_cmbSet.Items.Count > 0) _cmbSet.SelectedIndex = _setIdx;
        }

        private ActionSetConfig CurrentSet
        {
            get
            {
                if (_editing == null) return null;
                if (_editing.ActionSets.Count == 0) _editing.ActionSets.Add(new ActionSetConfig("Default"));
                if (_setIdx < 0 || _setIdx >= _editing.ActionSets.Count) _setIdx = 0;
                return _editing.ActionSets[_setIdx];
            }
        }

        private List<string> SetNames()
        {
            List<string> l = new List<string>();
            if (_editing != null)
                for (int i = 0; i < _editing.ActionSets.Count; i++)
                    l.Add(_editing.ActionSets[i].Name);
            return l;
        }

        private void MarkDirty()
        {
            if (_editing == null) return;
            _lblDirty.Text = _editing.BuiltIn ? "Modified built-in — click Save as copy" : "Unsaved changes (live active)";
        }

        private void CreateNewProfile()
        {
            string id = _engine.Profiles.MakeSafeId("custom_profile");
            ControllerProfile p = ProfilePresets.CreateDefaultXbox().Clone(id, "Custom Profile");
            _engine.Profiles.SaveProfile(p);
            ReloadProfiles(p.Id);
        }

        private void DuplicateCurrent()
        {
            if (_editing == null) return;
            string newName = _editing.Name + " (Copy)";
            string id = _engine.Profiles.MakeSafeId(newName);
            ControllerProfile copy = _editing.Clone(id, newName);
            _engine.Profiles.SaveProfile(copy);
            ReloadProfiles(copy.Id);
        }

        private void SaveCurrent()
        {
            if (_editing == null) return;
            if (_editing.BuiltIn)
            {
                DuplicateCurrent();
                return;
            }
            _engine.Profiles.SaveProfile(_editing);
            _lblDirty.Text = "Saved!";
        }

        private void DeleteCurrent()
        {
            if (_editing == null || _editing.BuiltIn)
            {
                MessageBox.Show(this, "Built-in profiles cannot be deleted.", "Delete Profile", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (MessageBox.Show(this, "Delete profile \"" + _editing.Name + "\"?", "Confirm Delete", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            _engine.Profiles.DeleteProfile(_editing.Id);
            ReloadProfiles("builtin_default");
        }

        private void AddActionSet()
        {
            if (_editing == null) return;
            string name = "Set " + (_editing.ActionSets.Count + 1);
            _editing.ActionSets.Add(new ActionSetConfig(name));
            _setIdx = _editing.ActionSets.Count - 1;
            _updatingHeader = true;
            RefreshSetCombo();
            _updatingHeader = false;
            MarkDirty();
            RenderPage();
        }

        private void RemoveActionSet()
        {
            if (_editing == null || _editing.ActionSets.Count <= 1) return;
            _editing.ActionSets.RemoveAt(_setIdx);
            _setIdx = Math.Max(0, _setIdx - 1);
            _updatingHeader = true;
            RefreshSetCombo();
            _updatingHeader = false;
            MarkDirty();
            RenderPage();
        }

        private void PickRunningApp()
        {
            ContextMenuStrip m = new ContextMenuStrip();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Process[] procs = Process.GetProcesses();
            for (int i = 0; i < procs.Length; i++)
            {
                try
                {
                    if (procs[i].MainWindowHandle == IntPtr.Zero) continue;
                    string exe = procs[i].ProcessName + ".exe";
                    if (!seen.Add(exe)) continue;
                    ToolStripMenuItem mi = new ToolStripMenuItem(exe + " (" + procs[i].MainWindowTitle + ")");
                    string cap = exe;
                    mi.Click += (s, e) => { _txtAppExe.Text = cap; };
                    m.Items.Add(mi);
                }
                catch { }
            }
            if (m.Items.Count == 0) m.Items.Add(new ToolStripMenuItem("No windowed apps found") { Enabled = false });
            m.Show(Cursor.Position);
        }

        private void NavigateTo(string page)
        {
            _activePage = page;
            for (int i = 0; i < _navBtns.Count; i++)
            {
                bool active = string.Equals(_navBtns[i].Tag as string, page, StringComparison.OrdinalIgnoreCase);
                _navBtns[i].BackColor = active ? UiTheme.CardBg : Color.Transparent;
                _navBtns[i].ForeColor = active ? UiTheme.AccentBlue : UiTheme.Text;
                _navBtns[i].Font = new Font("Segoe UI", 8.8f, active ? FontStyle.Bold : FontStyle.Regular);
            }
            RenderPage();
        }

        private void RenderPage()
        {
            _content.SuspendLayout();
            _content.Controls.Clear();
            ActionSetConfig set = CurrentSet;
            if (set == null) { _content.ResumeLayout(); return; }

            if (_activePage == "Overview")
            {
                OverviewSchematic ov = new OverviewSchematic(NavigateTo);
                ov.Location = new Point(12, 10);
                ov.SetActionSet(set);
                _content.Controls.Add(ov);
            }
            else if (_activePage == "Buttons")
            {
                int y = AddHeading("Buttons — Face, Bumpers, System & Stick Clicks", 10);
                y = AddSlotRow(set, ControlSlot.A, "A Button", y);
                y = AddSlotRow(set, ControlSlot.B, "B Button", y);
                y = AddSlotRow(set, ControlSlot.X, "X Button", y);
                y = AddSlotRow(set, ControlSlot.Y, "Y Button", y);
                y = AddSlotRow(set, ControlSlot.L1, "L1 (Left Bumper)", y);
                y = AddSlotRow(set, ControlSlot.R1, "R1 (Right Bumper)", y);
                y = AddSlotRow(set, ControlSlot.View, "Hamburger (☰)", y);
                y = AddSlotRow(set, ControlSlot.Menu, "Back / Menu (⧉)", y);
                y = AddSlotRow(set, ControlSlot.Steam, "STEAM Button", y);
                y = AddSlotRow(set, ControlSlot.Qam, "QAM (•••)", y);
                y = AddSlotRow(set, ControlSlot.L3, "L3 (Stick Click)", y);
                AddSlotRow(set, ControlSlot.R3, "R3 (Stick Click)", y);
            }
            else if (_activePage == "Grips")
            {
                int y = AddHeading("Back Grips & Capacitive Grip Touch", 10);
                y = AddSlotRow(set, ControlSlot.L4, "L4 (Upper Left)", y);
                y = AddSlotRow(set, ControlSlot.L5, "L5 (Lower Left)", y);
                y = AddSlotRow(set, ControlSlot.R4, "R4 (Upper Right)", y);
                y = AddSlotRow(set, ControlSlot.R5, "R5 (Lower Right)", y);
                y += 10;
                y = AddSlotRow(set, ControlSlot.LeftGripTouch, "Left Grip Touch", y);
                AddSlotRow(set, ControlSlot.RightGripTouch, "Right Grip Touch", y);
            }
            else if (_activePage == "DPad")
            {
                int y = AddHeading("Directional Pad (D-Pad)", 10);
                CheckBox chkUdp = AddCheck("Send entire D-Pad via UDP (Plugin) only", set.DpadUdpOverride, 16, y, v => { set.DpadUdpOverride = v; MarkDirty(); });
                y += 28;
                AddCheck("8-Way Overlap (diagonals)", set.DpadOverlap8Way, 16, y, v => { set.DpadOverlap8Way = v; MarkDirty(); });
                y += 32;
                y = AddSlotRow(set, ControlSlot.DpadUp, "D-Pad Up", y);
                y = AddSlotRow(set, ControlSlot.DpadDown, "D-Pad Down", y);
                y = AddSlotRow(set, ControlSlot.DpadLeft, "D-Pad Left", y);
                AddSlotRow(set, ControlSlot.DpadRight, "D-Pad Right", y);
                chkUdp.ForeColor = UiTheme.AccentBlue;
            }
            else if (_activePage == "Triggers")
            {
                int y = AddHeading("Dual-Stage Triggers (Analog + Soft Pull + Full Pull Click)", 10);
                y = AddTriggerCard("Left Trigger (L2)", set.LeftTrigger, y);
                AddTriggerCard("Right Trigger (R2)", set.RightTrigger, y + 12);
            }
            else if (_activePage == "Joysticks")
            {
                int y = AddHeading("Joysticks — Deadzone Shapes, Curves, Outer Ring & Modes", 10);
                y = AddStickCard("Left Joystick", set.LeftStick, y);
                AddStickCard("Right Joystick", set.RightStick, y + 12);
            }
            else if (_activePage == "Trackpads")
            {
                int y = AddHeading("Trackpads — Trackball Mouse, Joystick, D-Pad, Scroll & UDP", 10);
                y = AddPadCard("Left Trackpad", set.LeftPad, y);
                AddPadCard("Right Trackpad", set.RightPad, y + 12);
            }
            else if (_activePage == "Gyro")
            {
                AddGyroPage(set.Gyro);
            }
            else if (_activePage == "General")
            {
                AddGeneralPage();
            }

            _content.ResumeLayout();
        }

        private int AddHeading(string text, int y)
        {
            Label l = new Label
            {
                Text = text,
                Location = new Point(14, y),
                Size = new Size(710, 24),
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                ForeColor = UiTheme.AccentBlue
            };
            _content.Controls.Add(l);
            return y + 32;
        }

        private int AddSlotRow(ActionSetConfig set, ControlSlot slot, string label, int y)
        {
            BindingRowControl row = new BindingRowControl(label, set.GetButton(slot), SetNames(), true, MarkDirty);
            row.Location = new Point(14, y);
            row.Width = 710;
            _content.Controls.Add(row);
            return y + 35;
        }

        private CheckBox AddCheck(string text, bool value, int x, int y, Action<bool> onSet)
        {
            CheckBox cb = new CheckBox { Text = text, Checked = value, Location = new Point(x, y), AutoSize = true, ForeColor = UiTheme.Text };
            cb.CheckedChanged += (s, e) => onSet(cb.Checked);
            _content.Controls.Add(cb);
            return cb;
        }

        private ComboBox AddEnumRow<T>(Panel parent, string label, T current, int x, int y, int labelW, int boxW, Action<T> onSet)
        {
            parent.Controls.Add(new Label { Text = label, Location = new Point(x, y + 3), Size = new Size(labelW, 18), ForeColor = UiTheme.Muted });
            ComboBox cb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(x + labelW, y), Size = new Size(boxW, 22) };
            Array vals = Enum.GetValues(typeof(T));
            for (int i = 0; i < vals.Length; i++) cb.Items.Add(vals.GetValue(i));
            cb.SelectedItem = current;
            cb.SelectedIndexChanged += (s, e) => { if (cb.SelectedItem != null) onSet((T)cb.SelectedItem); };
            parent.Controls.Add(cb);
            return cb;
        }

        private void AddSliderRow(Panel parent, string label, double val, double min, double max, string fmt, int x, int y, Action<double> onSet)
        {
            Label lbl = new Label { Text = label, Location = new Point(x, y + 3), Size = new Size(92, 18), ForeColor = UiTheme.Muted };
            TrackBar tb = new TrackBar { Location = new Point(x + 92, y - 2), Size = new Size(140, 26), Minimum = 0, Maximum = 100, TickStyle = TickStyle.None };
            tb.Value = (int)Math.Max(0, Math.Min(100, Math.Round((val - min) / (max - min) * 100.0)));
            Label valLbl = new Label { Text = val.ToString(fmt), Location = new Point(x + 236, y + 3), Size = new Size(52, 18), ForeColor = UiTheme.Text };
            tb.Scroll += (s, e) =>
            {
                double nv = min + (max - min) * (tb.Value / 100.0);
                valLbl.Text = nv.ToString(fmt);
                onSet(nv);
            };
            parent.Controls.Add(lbl);
            parent.Controls.Add(tb);
            parent.Controls.Add(valLbl);
        }

        private Panel MakeCard(string title, int y, int h)
        {
            Panel p = new Panel { Location = new Point(14, y), Size = new Size(722, h), BackColor = UiTheme.CardBg };
            p.Controls.Add(new Label { Text = title, Location = new Point(10, 8), AutoSize = true, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), ForeColor = UiTheme.AccentGreen });
            _content.Controls.Add(p);
            return p;
        }

        private int AddTriggerCard(string title, TriggerConfig tc, int y)
        {
            Panel card = MakeCard(title, y, 182);
            AddEnumRow(card, "Analog:", tc.AnalogMode, 10, 34, 52, 120, v => { tc.AnalogMode = v; MarkDirty(); });
            AddEnumRow(card, "Style:", tc.ThresholdStyle, 198, 34, 42, 110, v => { tc.ThresholdStyle = v; MarkDirty(); });
            AddEnumRow(card, "Full Pull:", tc.FullPullStyle, 368, 34, 62, 105, v => { tc.FullPullStyle = v; MarkDirty(); });
            AddEnumRow(card, "Haptic:", tc.Haptic, 548, 34, 50, 100, v => { tc.Haptic = v; MarkDirty(); });
            AddSliderRow(card, "Soft Threshold:", tc.SoftThreshold, 0.05, 0.95, "0%", 10, 68, v => { tc.SoftThreshold = v; MarkDirty(); });

            List<string> sn = SetNames();
            BindingRowControl rSoft = new BindingRowControl("Soft Pull Action", tc.SoftPull, sn, true, MarkDirty) { Location = new Point(8, 102), Width = 704 };
            BindingRowControl rFull = new BindingRowControl("Full Pull Click", tc.FullPull, sn, true, MarkDirty) { Location = new Point(8, 138), Width = 704 };
            card.Controls.Add(rSoft);
            card.Controls.Add(rFull);
            return y + card.Height;
        }

        private int AddStickCard(string title, StickConfig sc, int y)
        {
            Panel card = MakeCard(title, y, 348);
            AddEnumRow(card, "Mode:", sc.Mode, 10, 34, 48, 126, v => { sc.Mode = v; MarkDirty(); });
            AddEnumRow(card, "DZ Shape:", sc.DeadzoneShape, 198, 34, 66, 94, v => { sc.DeadzoneShape = v; MarkDirty(); });
            AddEnumRow(card, "Curve:", sc.Curve, 372, 34, 48, 106, v => { sc.Curve = v; MarkDirty(); });
            AddEnumRow(card, "Haptic:", sc.Haptic, 540, 34, 50, 96, v => { sc.Haptic = v; MarkDirty(); });

            AddSliderRow(card, "Inner DZ:", sc.InnerDeadzone, 0.0, 0.45, "0%", 10, 66, v => { sc.InnerDeadzone = v; MarkDirty(); });
            AddSliderRow(card, "Outer DZ:", sc.OuterDeadzone, 0.55, 1.0, "0%", 320, 66, v => { sc.OuterDeadzone = v; MarkDirty(); });
            AddSliderRow(card, "Mouse Sens:", sc.MouseSensitivity, 0.3, 2.5, "0.0x", 10, 96, v => { sc.MouseSensitivity = v; MarkDirty(); });
            AddSliderRow(card, "Outer Ring:", sc.OuterRingRadius, 0.4, 1.0, "0%", 320, 96, v => { sc.OuterRingRadius = v; MarkDirty(); });

            CheckBox cbX = new CheckBox { Text = "Invert X", Checked = sc.InvertX, Location = new Point(12, 128), AutoSize = true, ForeColor = UiTheme.Text };
            CheckBox cbY = new CheckBox { Text = "Invert Y", Checked = sc.InvertY, Location = new Point(92, 128), AutoSize = true, ForeColor = UiTheme.Text };
            CheckBox cb8 = new CheckBox { Text = "8-Way Overlap", Checked = sc.Overlap8Way, Location = new Point(172, 128), AutoSize = true, ForeColor = UiTheme.Text };
            cbX.CheckedChanged += (s, e) => { sc.InvertX = cbX.Checked; MarkDirty(); };
            cbY.CheckedChanged += (s, e) => { sc.InvertY = cbY.Checked; MarkDirty(); };
            cb8.CheckedChanged += (s, e) => { sc.Overlap8Way = cb8.Checked; MarkDirty(); };
            card.Controls.AddRange(new Control[] { cbX, cbY, cb8 });

            List<string> sn = SetNames();
            int ry = 156;
            string[] labels = new string[] { "Click (L3/R3)", "Cap Touch", "Outer Ring", "Dir Up", "Dir Down", "Dir Left", "Dir Right" };
            ButtonBinding[] binds = new ButtonBinding[] { sc.ClickAction, sc.TouchAction, sc.OuterRingBinding, sc.DirUp, sc.DirDown, sc.DirLeft, sc.DirRight };
            for (int i = 0; i < labels.Length; i++)
            {
                if (i == 3) ry += 2;
                BindingRowControl r = new BindingRowControl(labels[i], binds[i], sn, true, MarkDirty) { Location = new Point(8, ry), Width = 704, Height = 26 };
                card.Controls.Add(r);
                ry += 27;
            }
            return y + card.Height;
        }

        private int AddPadCard(string title, TrackpadConfig pc, int y)
        {
            Panel card = MakeCard(title, y, 420);
            AddEnumRow(card, "Mode:", pc.Mode, 10, 34, 48, 126, v => { pc.Mode = v; MarkDirty(); });
            AddEnumRow(card, "Friction:", pc.Friction, 198, 34, 56, 94, v => { pc.Friction = v; MarkDirty(); });
            AddEnumRow(card, "Scroll:", pc.ScrollStyle, 362, 34, 46, 94, v => { pc.ScrollStyle = v; MarkDirty(); });
            AddEnumRow(card, "Haptic:", pc.Haptic, 518, 34, 50, 96, v => { pc.Haptic = v; MarkDirty(); });

            CheckBox cbTb = new CheckBox { Text = "Trackball Inertia", Checked = pc.Trackball, Location = new Point(12, 66), AutoSize = true, ForeColor = UiTheme.Text };
            CheckBox cbRc = new CheckBox { Text = "D-Pad Requires Click", Checked = pc.RequiresClick, Location = new Point(148, 66), AutoSize = true, ForeColor = UiTheme.Text };
            CheckBox cb8 = new CheckBox { Text = "8-Way Overlap", Checked = pc.Overlap8Way, Location = new Point(316, 66), AutoSize = true, ForeColor = UiTheme.Text };
            cbTb.CheckedChanged += (s, e) => { pc.Trackball = cbTb.Checked; MarkDirty(); };
            cbRc.CheckedChanged += (s, e) => { pc.RequiresClick = cbRc.Checked; MarkDirty(); };
            cb8.CheckedChanged += (s, e) => { pc.Overlap8Way = cb8.Checked; MarkDirty(); };
            card.Controls.AddRange(new Control[] { cbTb, cbRc, cb8 });

            AddSliderRow(card, "Sensitivity:", pc.Sensitivity, 0.3, 2.5, "0.0x", 10, 96, v => { pc.Sensitivity = v; MarkDirty(); });
            AddSliderRow(card, "Rotation:", pc.RotationDeg, -45.0, 45.0, "0°", 320, 96, v => { pc.RotationDeg = v; MarkDirty(); });
            AddSliderRow(card, "Deadzone:", pc.Deadzone, 0.0, 0.5, "0%", 10, 126, v => { pc.Deadzone = v; MarkDirty(); });
            AddSliderRow(card, "Scroll Speed:", pc.ScrollSensitivity, 0.3, 2.5, "0.0x", 320, 126, v => { pc.ScrollSensitivity = v; MarkDirty(); });

            List<string> sn = SetNames();
            string[] labels = new string[] { "Click", "Touch", "Double Tap", "Dir Up", "Dir Down", "Dir Left", "Dir Right", "Scroll CW", "Scroll CCW" };
            ButtonBinding[] binds = new ButtonBinding[] { pc.ClickAction, pc.TouchAction, pc.DoubleTapAction, pc.DirUp, pc.DirDown, pc.DirLeft, pc.DirRight, pc.ScrollCw, pc.ScrollCcw };
            int ry = 160;
            for (int i = 0; i < labels.Length; i++)
            {
                BindingRowControl r = new BindingRowControl(labels[i], binds[i], sn, true, MarkDirty) { Location = new Point(8, ry), Width = 704, Height = 26 };
                card.Controls.Add(r);
                ry += 28;
            }
            return y + card.Height;
        }

        private void AddGyroPage(GyroConfig gc)
        {
            int y = AddHeading("Gyroscope — Mouse, Joystick, Steering Axis & UDP", 10);
            Panel card = MakeCard("IMU Gyroscope Settings", y, 250);
            AddEnumRow(card, "Mode:", gc.Mode, 10, 36, 52, 148, v => { gc.Mode = v; MarkDirty(); });
            AddEnumRow(card, "Activation:", gc.Activation, 224, 36, 70, 144, v => { gc.Activation = v; MarkDirty(); });
            AddEnumRow(card, "Style:", gc.ActivationStyle, 456, 36, 46, 132, v => { gc.ActivationStyle = v; MarkDirty(); });

            AddEnumRow(card, "Steer Axis:", gc.SteerAxis, 10, 72, 74, 126, v => { gc.SteerAxis = v; MarkDirty(); });
            AddEnumRow(card, "Haptics:", gc.Haptic, 224, 72, 70, 106, v => { gc.Haptic = v; MarkDirty(); });
            CheckBox cbX = new CheckBox { Text = "Invert X", Checked = gc.InvertX, Location = new Point(456, 74), AutoSize = true, ForeColor = UiTheme.Text };
            CheckBox cbY = new CheckBox { Text = "Invert Y", Checked = gc.InvertY, Location = new Point(540, 74), AutoSize = true, ForeColor = UiTheme.Text };
            cbX.CheckedChanged += (s, e) => { gc.InvertX = cbX.Checked; MarkDirty(); };
            cbY.CheckedChanged += (s, e) => { gc.InvertY = cbY.Checked; MarkDirty(); };
            card.Controls.AddRange(new Control[] { cbX, cbY });

            AddSliderRow(card, "Sensitivity:", gc.Sensitivity, 0.2, 4.0, "0.0x", 10, 114, v => { gc.Sensitivity = v; MarkDirty(); });
            AddSliderRow(card, "Vert Scale:", gc.VerticalScale, 0.25, 1.5, "0.00x", 330, 114, v => { gc.VerticalScale = v; MarkDirty(); });
            AddSliderRow(card, "RT Dampen:", gc.TriggerDampening, 0.0, 0.9, "0%", 10, 152, v => { gc.TriggerDampening = v; MarkDirty(); });
            AddSliderRow(card, "Deadzone dps:", gc.DeadzoneDps, 0.0, 10.0, "0.0", 330, 152, v => { gc.DeadzoneDps = v; MarkDirty(); });

            card.Controls.Add(new Label
            {
                Text = "Tip: Select 'UdpPlugin' to forward raw 6-axis IMU gyro/accel to Joystick Gremlin or custom UDP plugins on 127.0.0.1:41955.",
                Location = new Point(12, 200),
                Size = new Size(696, 32),
                ForeColor = UiTheme.Muted
            });
        }

        private void AddGeneralPage()
        {
            int y = AddHeading("Mode Switch, Startup & Global Driver Options", 10);
            Panel card = MakeCard("Desktop / Controller Mode Switch & App Behavior", y, 220);

            AddEnumRow(card, "Desktop Switch:", _engine.Settings.DesktopSwitch, 12, 38, 102, 190, v => _engine.Settings.SetDesktopSwitch(v));

            card.Controls.Add(new Label { Text = "Hold Time:", Location = new Point(324, 41), Size = new Size(70, 18), ForeColor = UiTheme.Muted });
            ComboBox cmbHold = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(394, 38), Size = new Size(80, 22) };
            cmbHold.Items.AddRange(new object[] { "0.50s", "0.85s", "1.20s" });
            int ms = _engine.Settings.DesktopSwitchHoldMs;
            cmbHold.SelectedIndex = ms <= 650 ? 0 : (ms >= 1050 ? 2 : 1);
            cmbHold.SelectedIndexChanged += (s, e) => _engine.Settings.SetDesktopSwitchHoldMs(cmbHold.SelectedIndex == 0 ? 500 : (cmbHold.SelectedIndex == 2 ? 1200 : 850));
            card.Controls.Add(cmbHold);

            CheckBox cbToast = new CheckBox { Text = "Show HUD Mode Toasts", Checked = _engine.Settings.ShowModeToasts, Location = new Point(14, 82), AutoSize = true, ForeColor = UiTheme.Text };
            CheckBox cbAuto = new CheckBox { Text = "Auto-Switch Profiles by Focused App (.exe)", Checked = _engine.Settings.AutoSwitchProfiles, Location = new Point(14, 110), AutoSize = true, ForeColor = UiTheme.Text };
            CheckBox cbYield = new CheckBox { Text = "Yield to Steam (Auto-Pause when steam.exe runs)", Checked = _engine.Settings.YieldToSteam, Location = new Point(14, 138), AutoSize = true, ForeColor = UiTheme.Text };
            cbToast.CheckedChanged += (s, e) => _engine.Settings.SetShowModeToasts(cbToast.Checked);
            cbAuto.CheckedChanged += (s, e) => _engine.Settings.SetAutoSwitchProfiles(cbAuto.Checked);
            cbYield.CheckedChanged += (s, e) => _engine.Settings.SetYieldToSteam(cbYield.Checked);
            card.Controls.AddRange(new Control[] { cbToast, cbAuto, cbYield });

            card.Controls.Add(new Label
            {
                Text = "User profiles stored in: " + _engine.Profiles.ProfilesDir,
                Location = new Point(14, 178),
                Size = new Size(694, 24),
                ForeColor = UiTheme.Muted
            });
        }
    }
}
