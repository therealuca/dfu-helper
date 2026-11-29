using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Media;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("DFU Guide")]
[assembly: System.Reflection.AssemblyDescription("Apple device DFU timing assistant")]
[assembly: System.Reflection.AssemblyVersion("2.4.0.0")]

namespace DfuGuide
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new GuideWindow());
        }
    }

    internal sealed class GuideWindow : Form
    {
        private enum ExitPhase { None, Requesting, Waiting, Buttons, Check }

        private static readonly Color Background = Theme.Canvas;
        private static readonly Color Surface = Theme.Card;
        private static readonly Color Line = Theme.Border;
        private static readonly Color TextColor = Theme.Ink;
        private static readonly Color Secondary = Theme.Muted;
        private static readonly Color Accent = Theme.Blue;
        private readonly GuideButton[] navigation = new GuideButton[Guides.Families.Length];
        private readonly ComboBox models = new ComboBox();
        private readonly CheckBox sounds = new CheckBox(), autoDetect = new CheckBox();
        private readonly Label status, statusDetail, eyebrow, title, detail, sequenceHeading;
        private readonly CountdownDial dial;
        private readonly Label[] rowNames = new Label[3], rowTimes = new Label[3], rowMarks = new Label[3];
        private readonly Panel[] rows = new Panel[3];
        private readonly GuideButton main, reset, exitMode;
        private readonly LinkLabel portLink, sourceLink, manualLink;
        private readonly Stopwatch clock = new Stopwatch();
        private readonly Timer animation = new Timer { Interval = 33 };
        private readonly Timer usbPoll = new Timer { Interval = 300 };
        private static readonly Step Prepare = new Step("Get ready", "", null, "3 s", 3);
        private int family, index = -2;
        private Guide guide;
        private UsbMode usbMode;
        private DeviceReading device = new DeviceReading(UsbMode.None);
        private string lastApplied;
        private bool probing, readingUsb, sendingRecovery, recoveryReady;
        private long nextProbe, recoveryDeadline;
        private string recoveryFailure, dialCaption;
        private readonly Stopwatch monitorClock = Stopwatch.StartNew();
        private readonly Func<UsbMode> readUsb;
        private readonly Func<int, int, string> requestRecovery;
        private readonly Func<RecoveryExitResult> restartRecovery;
        private ExitPhase exitPhase;
        private long exitDeadline;
        private string exitHint;

        internal GuideWindow() : this(Usb.Read, AppleDeviceService.RequestRecovery, RecoveryExit.Request) { }

        internal GuideWindow(Func<UsbMode> readUsb, Func<int, int, string> requestRecovery,
            Func<RecoveryExitResult> restartRecovery = null)
        {
            this.readUsb = readUsb;
            this.requestRecovery = requestRecovery;
            this.restartRecovery = restartRecovery ?? RecoveryExit.Request;
            SuspendLayout();
            Text = "DFU Guide";
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(1014, 706);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            BackColor = Background;
            Font = new Font("Segoe UI", 10);
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

            var sidebar = Block(this, 0, 0, 253, 706, Theme.Rail);
            Block(sidebar, 252, 0, 1, 706, Line);
            var logo = Card(sidebar, 23, 26, 43, 43, Theme.Primary, Color.FromArgb(47, 102, 190), Theme.Primary, 16);
            logo.Paint += PaintLogo;
            LabelAt(sidebar, "DFU Guide", 78, 24, 150, 30, 17, TextColor, true);
            LabelAt(sidebar, "Apple devices", 80, 54, 150, 20, 9, Secondary);
            LabelAt(sidebar, "DEVICE FAMILY", 24, 111, 199, 20, 9, Secondary, true);

            for (int i = 0; i < navigation.Length; i++)
            {
                int selected = i;
                navigation[i] = ButtonAt(sidebar, Guides.Families[i], 19, 139 + 45 * i, 215, 40, false);
                navigation[i].IsNavigation = true;
                navigation[i].Symbol = i;
                navigation[i].Click += delegate
                {
                    if (family != selected) SelectFamily(selected);
                };
            }

            var connection = Card(sidebar, 19, 345, 215, 224, Surface, Surface, Line, 13);
            LabelAt(connection, "USB CONNECTION", 31, 16, 167, 20, 9, Secondary, true);
            status = LabelAt(connection, "", 15, 45, 185, 51, 13, Accent, true);
            statusDetail = LabelAt(connection, "", 15, 96, 185, 82, 9.5f, Secondary);
            var indicator = Block(connection, 15, 20, 10, 10, Color.Transparent);
            indicator.Paint += delegate(object sender, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var brush = new SolidBrush(status.ForeColor))
                    e.Graphics.FillEllipse(brush, 1, 1, indicator.Width - 2, indicator.Height - 2);
            };
            status.ForeColorChanged += delegate { indicator.Invalidate(); };
            autoDetect.Text = "Auto-select model";
            autoDetect.SetBounds(13, 186, 186, 24);
            autoDetect.Checked = true;
            autoDetect.ForeColor = TextColor;
            autoDetect.BackColor = Color.Transparent;
            autoDetect.CheckedChanged += delegate
            {
                if (autoDetect.Checked)
                {
                    lastApplied = null;
                    RenderUsb();
                }
            };
            connection.Controls.Add(autoDetect);

            sounds.Text = "Sound cues";
            sounds.SetBounds(24, 601, 195, 25);
            sounds.Checked = true;
            sounds.ForeColor = TextColor;
            sounds.UseVisualStyleBackColor = false;
            sidebar.Controls.Add(sounds);
            sourceLink = LinkAt(sidebar, "Device instructions", 25, 648, 197);
            sourceLink.LinkClicked += delegate { OpenLink(family == 3 ? Guides.MacSource : Guides.MobileSource); };

            LabelAt(this, "Enter DFU mode", 282, 21, 683, 55, 29, TextColor, true);
            LabelAt(this, "Follow the button sequence for your device.", 285, 81, 683, 23, 11, Secondary);

            var modelCard = Card(this, 284, 117, 702, 66, Surface, Surface, Line, 13);
            LabelAt(modelCard, "Model", 17, 22, 69, 26, 10, TextColor, true);
            models.SetBounds(88, 19, 594, 32);
            models.DropDownStyle = ComboBoxStyle.DropDownList;
            models.FlatStyle = FlatStyle.Flat;
            models.DrawMode = DrawMode.OwnerDrawFixed;
            models.ItemHeight = 25;
            models.BackColor = Background;
            models.ForeColor = TextColor;
            models.AccessibleName = "Device model";
            models.DrawItem += DrawModel;
            models.SelectedIndexChanged += delegate
            {
                if (models.SelectedItem == null) return;
                guide = (Guide)models.SelectedItem;
                ResetGuide();
            };
            modelCard.Controls.Add(models);

            var stage = Card(this, 284, 201, 702, 267, Color.FromArgb(26, 51, 91), Color.FromArgb(18, 28, 53), Line, 23);
            eyebrow = LabelAt(stage, "", 25, 24, 447, 21, 9, Theme.Cyan, true);
            title = LabelAt(stage, "", 24, 48, 448, 75, 21, TextColor, true);
            detail = LabelAt(stage, "", 26, 117, 439, 102, 11, Secondary);
            title.AutoEllipsis = detail.AutoEllipsis = false;
            portLink = LinkAt(stage, "Find your Mac’s DFU port", 26, 220, 280);
            portLink.LinkClicked += delegate { OpenLink(Guides.PortSource); };
            manualLink = LinkAt(stage, "Use the manual DFU guide", 26, 220, 310);
            manualLink.LinkClicked += delegate { ShowStep(-1); };
            dial = new CountdownDial();
            dial.SetBounds(477, 24, 208, 219);
            stage.Controls.Add(dial);

            main = ButtonAt(this, "Start guide", 284, 486, 238, 49, true);
            main.Click += delegate { InvokeMain(); };
            reset = ButtonAt(this, "Reset", 532, 486, 104, 49, false);
            reset.Click += delegate { ResetGuide(); };
            exitMode = ButtonAt(this, "Exit mode", 646, 486, 136, 49, false);
            exitMode.AccessibleDescription = "Exit Recovery Mode or show force restart instructions.";
            exitMode.Click += delegate { BeginExitMode(); };
            LabelAt(this, "Space · Continue   Esc · Reset", 789, 500, 197, 22, 9, Secondary).TextAlign = ContentAlignment.MiddleRight;

            sequenceHeading = LabelAt(this, "BUTTON SEQUENCE", 285, 551, 300, 21, 9, Secondary, true);
            for (int i = 0; i < rows.Length; i++)
            {
                rows[i] = Block(this, 284, 581 + 35 * i, 702, 32, Theme.Rail);
                rowMarks[i] = LabelAt(rows[i], "", 13, 6, 31, 22, 9, Accent, true);
                rowNames[i] = LabelAt(rows[i], "", 51, 5, 485, 23, 10, TextColor);
                rowTimes[i] = LabelAt(rows[i], "", 537, 6, 148, 22, 9, Secondary);
                rowTimes[i].TextAlign = ContentAlignment.MiddleRight;
            }

            animation.Tick += delegate { TickCountdown(); };
            usbPoll.Tick += async delegate { await RefreshUsb(); };
            Shown += async delegate { animation.Start(); usbPoll.Start(); await RefreshUsb(); };
            SelectFamily(0);
            main.Select();
            AutoScaleMode = AutoScaleMode.None;
            using (var graphics = CreateGraphics())
                Scale(new SizeF(graphics.DpiX / 96f, graphics.DpiY / 96f));
            Size workArea = Screen.FromControl(this).WorkingArea.Size;
            if (Width > workArea.Width || Height > workArea.Height)
            {
                AutoScroll = true;
                Size = new Size(Math.Min(Width, workArea.Width), Math.Min(Height, workArea.Height));
            }
            ResumeLayout(true);
            models.ItemHeight = Math.Max(models.ItemHeight, Font.Height + 6);
            RenderStage();
        }

        private void SelectFamily(int selected)
        {
            family = selected;
            for (int i = 0; i < navigation.Length; i++)
            {
                navigation[i].IsCurrent = i == family;
                navigation[i].Invalidate();
            }
            models.Items.Clear();
            models.Items.AddRange(Guides.All[family]);
            models.SelectedIndex = 0;
            sourceLink.Text = family == 3 ? "Apple’s Mac instructions" : "Device instructions";
            RenderUsb(false);
        }

        private void ResetGuide()
        {
            if (sendingRecovery || exitPhase == ExitPhase.Requesting) return;
            exitPhase = ExitPhase.None;
            exitHint = null;
            index = -2;
            recoveryDeadline = 0;
            recoveryReady = false;
            recoveryFailure = null;
            clock.Reset();
            RenderStage();
            RenderUsb(false);
        }

        private void InvokeMain()
        {
            if (exitPhase != ExitPhase.None)
            {
                if (exitPhase == ExitPhase.Buttons || exitPhase == ExitPhase.Check) ResetGuide();
                return;
            }
            if (sendingRecovery || recoveryDeadline != 0) return;
            if (index == -2 || index >= guide.Steps.Length || IsVerificationStep(CurrentStep()))
                BeginGuide();
            else if (index >= 0 && guide.Steps[index].Action != null)
                ShowStep(index + 1);
        }

        private async void BeginExitMode()
        {
            if (sendingRecovery || recoveryDeadline != 0 || exitPhase != ExitPhase.None) return;
            clock.Reset();
            index = -2;
            recoveryReady = false;
            recoveryFailure = null;
            exitHint = null;

            if (family == 3 || usbMode != UsbMode.Recovery)
            {
                exitPhase = ExitPhase.Buttons;
                RenderStage();
                return;
            }

            exitPhase = ExitPhase.Requesting;
            RenderStage();
            var result = await Task.Run(restartRecovery);
            if (IsDisposed || Disposing) return;
            if (result == RecoveryExitResult.Requested)
            {
                exitDeadline = monitorClock.ElapsedMilliseconds + 15000;
                exitPhase = ExitPhase.Waiting;
            }
            else
            {
                exitPhase = ExitPhase.Buttons;
                exitHint = result == RecoveryExitResult.Multiple
                    ? "Several recovery devices are connected. Use the buttons on your target device."
                    : "The USB restart was unavailable. Use the buttons on your device.";
            }
            RenderStage();
        }

        private async void BeginGuide()
        {
            if (family == 3)
            {
                ShowStep(-1);
                return;
            }

            int targetFamily = family, targetGroup = models.SelectedIndex;
            sendingRecovery = true;
            recoveryReady = false;
            recoveryFailure = null;
            RenderStage();

            var initialMode = await Task.Run(readUsb);
            if (IsDisposed || Disposing) return;
            if (initialMode == UsbMode.Recovery || initialMode == UsbMode.Dfu)
            {
                sendingRecovery = false;
                ShowStep(initialMode == UsbMode.Dfu ? guide.Steps.Length : -1);
                return;
            }

            string error = await Task.Run(() => requestRecovery(targetFamily, targetGroup));
            if (IsDisposed || Disposing) return;
            sendingRecovery = false;
            if (error == null)
                recoveryDeadline = monitorClock.ElapsedMilliseconds + 20000;
            else
                ShowRecoveryFailure(error);
            RenderStage();
        }

        private void ShowRecoveryFailure(string message)
        {
            recoveryDeadline = 0;
            recoveryReady = false;
            index = -2;
            recoveryFailure = message;
        }

        private void ConfirmRecovery()
        {
            recoveryDeadline = 0;
            recoveryReady = true;
            index = -2;
            RenderStage();
            if (sounds.Checked) SystemSounds.Asterisk.Play();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (models.DroppedDown)
                return base.ProcessCmdKey(ref msg, keyData);
            if (keyData == Keys.Escape)
            {
                ResetGuide();
                return true;
            }
            if (keyData == Keys.Space &&
                ((index >= 0 && index < guide.Steps.Length && guide.Steps[index].Action != null) ||
                main.Focused))
            {
                InvokeMain();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void ShowStep(int next)
        {
            recoveryDeadline = 0;
            recoveryReady = false;
            recoveryFailure = null;
            if (next >= 0 && next < guide.Steps.Length && guide.Steps[next].WaitForDfu && usbMode == UsbMode.Dfu)
                next = guide.Steps.Length;
            index = next;
            clock.Reset();
            RenderStage();
            RenderUsb(false);
            if (sounds.Checked)
            {
                if (index == guide.Steps.Length || IsVerificationStep(CurrentStep()))
                    SystemSounds.Asterisk.Play();
                else
                    SystemSounds.Beep.Play();
            }
            Step step = CurrentStep();
            if (step != null && step.Seconds > 0)
                clock.Start();
        }

        private Step CurrentStep()
        {
            if (index == -1) return Prepare;
            if (index >= 0 && index < guide.Steps.Length) return guide.Steps[index];
            return null;
        }

        private static bool IsVerificationStep(Step step)
        {
            return step != null && step.Seconds == 0 && step.Action == null;
        }

        private void TickCountdown()
        {
            if (!clock.IsRunning) return;
            Step step = CurrentStep();
            if (step == null) return;
            double elapsed = clock.Elapsed.TotalSeconds;
            if (elapsed >= step.Seconds)
            {
                ShowStep(step.WaitForDfu ? guide.Steps.Length + 1 : index + 1);
                return;
            }
            UpdateCountdown((int)Math.Ceiling(step.Seconds - elapsed), 1 - elapsed / step.Seconds, true);
        }

        private void RenderStage()
        {
            exitMode.Enabled = !sendingRecovery && recoveryDeadline == 0 && exitPhase == ExitPhase.None;
            sequenceHeading.Visible = exitPhase == ExitPhase.None;
            if (exitPhase != ExitPhase.None)
            {
                RenderExitStage();
                return;
            }

            bool idle = index == -2;
            bool done = index == guide.Steps.Length;
            bool timedOut = index > guide.Steps.Length;
            Step step = CurrentStep();
            bool finderVerification = IsVerificationStep(step);
            if (sendingRecovery || recoveryDeadline != 0)
            {
                models.Enabled = main.Enabled = false;
                reset.Enabled = !sendingRecovery;
                foreach (var button in navigation) button.Enabled = false;
                portLink.Visible = manualLink.Visible = false;
                main.Text = "Entering Recovery…";
                eyebrow.Text = "RECOVERY MODE";
                title.Text = sendingRecovery ? "Checking your device" : "Waiting for Recovery Mode";
                detail.Text = "Keep the USB cable connected. You can start the DFU countdown once Windows detects Recovery Mode.";
                LayoutStageCopy(false);
                dial.SetFrame("—", "USB CHECK", 0, false);
                return;
            }

            bool selectable = idle || done || timedOut || finderVerification;
            models.Enabled = selectable;
            main.Enabled = selectable || (step != null && step.Action != null);
            main.Text = idle ? (recoveryReady ? "Start DFU countdown" : (recoveryFailure == null ? "Start guide" : "Retry recovery")) :
                (done || timedOut || finderVerification ? "Try again" :
                (step.Action ?? (index == -1 ? "Get ready…" : "Hold now…")));
            reset.Enabled = !idle || recoveryReady || recoveryFailure != null;
            foreach (var button in navigation) button.Enabled = selectable;
            if ((!idle || recoveryReady) && main.Enabled) main.Select();
            portLink.Visible = family == 3 && idle;
            manualLink.Visible = idle && recoveryFailure != null;
            eyebrow.Text = idle ? (recoveryReady ? "RECOVERY MODE" : "PREPARE YOUR DEVICE") : (done || timedOut ? "VERIFY" :
                (index == -1 ? "STARTING IN" : "STEP " + (index + 1) + " OF " + guide.Steps.Length));
            title.Text = idle ? (recoveryReady ? "Recovery Mode is ready" :
                (recoveryFailure == null ? "Before you start" : "Recovery Mode unavailable")) :
                (timedOut ? "DFU wasn’t detected" : (done ? (family == 3 ? "Check for DFU mode" : "DFU detected") : step.Title));
            detail.Text = idle ? (recoveryReady ? "Get your fingers in position, then select Start DFU countdown." :
                (recoveryFailure ?? guide.Setup)) : (timedOut ? "Release all buttons. Keep the USB cable connected and select Try again." :
                (done ? guide.Check : (index == -1 ? "Next: " + guide.Steps[0].Detail : step.Detail)));
            LayoutStageCopy(idle && (family == 3 || recoveryFailure != null));
            dialCaption = idle ? (recoveryReady ? "READY" : "COUNTDOWN") : (index == -1 ? "GET READY" :
                (finderVerification || done || timedOut ? "VERIFY" : (step.WaitForDfu ? "LOOKING FOR DFU" :
                    (step.Seconds > 0 ? "SECONDS LEFT" : "SCREEN CUE"))));

            UpdateCountdown(step == null ? 0 : step.Seconds, 1, step != null && step.Seconds > 0);
            if (timedOut) dial.SetFrame("00", "TIMED OUT", 0, false);
            for (int i = 0; i < rows.Length; i++)
            {
                bool hasStep = i < guide.Steps.Length;
                rows[i].Visible = hasStep;
                if (!hasStep) continue;
                rows[i].BackColor = i == index ? Theme.Selected : Theme.Rail;
                rowMarks[i].Text = timedOut && guide.Steps[i].WaitForDfu ? "–" : (i < index ? "✓" : (i + 1).ToString("00"));
                rowNames[i].Text = family == 3 && models.SelectedIndex < 2 && i == 0
                    ? "Tap Power → hold Power + left Ctrl + left Option + right Shift"
                    : guide.Steps[i].Title;
                rowTimes[i].Text = guide.Steps[i].Timing;
                rowNames[i].ForeColor = i == index ? Accent : TextColor;
            }
        }

        private void RenderExitStage()
        {
            bool instructions = exitPhase == ExitPhase.Buttons;
            bool check = exitPhase == ExitPhase.Check;
            models.Enabled = false;
            foreach (var button in navigation) button.Enabled = false;
            main.Enabled = instructions || check;
            main.Text = main.Enabled ? "Done" : "Restarting…";
            reset.Enabled = exitPhase != ExitPhase.Requesting;
            if (main.Enabled) main.Select();
            portLink.Visible = manualLink.Visible = false;
            eyebrow.Text = "EXIT MODE";
            title.Text = instructions ? "Force restart your device" :
                (check ? "Check your device" : "Restarting your device");
            detail.Text = instructions ?
                (string.IsNullOrEmpty(exitHint) ? guide.Restart : exitHint + "\n\n" + guide.Restart) :
                (check ? "Windows no longer sees the device in Recovery Mode. Look for the Apple logo or the lock screen." :
                    "Keep the USB cable connected and watch for the Apple logo.");
            LayoutStageCopy(false);
            dial.SetFrame("—", instructions || check ? "CHECK DEVICE" : "USB CHECK", 0, false);
            foreach (var row in rows) row.Visible = false;
        }

        private void LayoutStageCopy(bool hasLink)
        {
            int padding = Math.Max(1, title.Parent.Width / 56);
            int wrappedTitle = TextRenderer.MeasureText(title.Text, title.Font, new Size(title.Width, int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height;
            title.Height = wrappedTitle;
            int bottom = hasLink ? portLink.Top - padding / 2 : title.Parent.ClientSize.Height - padding;
            detail.SetBounds(detail.Left, title.Bottom + padding, detail.Width, Math.Max(1, bottom - title.Bottom - padding));
        }

        private void UpdateCountdown(int seconds, double remaining, bool timed)
        {
            dial.SetFrame(timed ? seconds.ToString("00") : "—", dialCaption, remaining, timed);
        }

        private async Task RefreshUsb()
        {
            if (readingUsb) return;
            UsbMode mode;
            readingUsb = true;
            try { mode = await Task.Run(readUsb); }
            finally { readingUsb = false; }
            if (IsDisposed || Disposing) return;
            if (mode != usbMode)
            {
                usbMode = mode;
                device = new DeviceReading(mode);
                nextProbe = 0;
                RenderUsb(false);
            }

            if (exitPhase == ExitPhase.Waiting)
            {
                if (mode == UsbMode.None || mode == UsbMode.Connected)
                    exitPhase = ExitPhase.Check;
                else if (monitorClock.ElapsedMilliseconds >= exitDeadline)
                {
                    exitPhase = ExitPhase.Buttons;
                    exitHint = "The device is still in a special mode according to Windows. Try a force restart.";
                }
                if (exitPhase != ExitPhase.Waiting) RenderStage();
                return;
            }
            if (exitPhase != ExitPhase.None) return;

            if (recoveryDeadline != 0)
            {
                if (mode == UsbMode.Dfu)
                    ShowStep(guide.Steps.Length);
                else if (mode == UsbMode.Recovery)
                    ConfirmRecovery();
                else if (monitorClock.ElapsedMilliseconds >= recoveryDeadline)
                {
                    ShowRecoveryFailure("Windows did not see Recovery Mode. Check the cable, then retry or use the manual guide.");
                    RenderStage();
                }
                return;
            }

            Step active = CurrentStep();
            if (mode == UsbMode.Dfu && active != null && active.WaitForDfu)
            {
                ShowStep(guide.Steps.Length);
                return;
            }

            if (sendingRecovery || probing || monitorClock.ElapsedMilliseconds < nextProbe || mode == UsbMode.Dfu || mode == UsbMode.Recovery)
                return;
            probing = true;
            try
            {
                var reading = await Task.Run(() => AppleDeviceService.Read(mode));
                if (IsDisposed || Disposing || usbMode != mode) return;
                device = reading;
                if (reading.Mode == UsbMode.None && !reading.Multiple) lastApplied = null;
                RenderUsb();
            }
            finally
            {
                if (usbMode == mode) nextProbe = monitorClock.ElapsedMilliseconds + 1600;
                probing = false;
            }
        }

        private void RenderUsb(bool canAutoSelect = true)
        {
            DeviceProfile profile = DeviceProfile.Resolve(device.Product);
            if (canAutoSelect && !sendingRecovery && recoveryDeadline == 0 && autoDetect.Checked && index == -2 && profile != null && profile.Group >= 0 &&
                !device.Multiple && device.Product != lastApplied)
            {
                lastApplied = device.Product;
                SelectFamily(profile.Family);
                models.SelectedIndex = profile.Group;
            }

            status.ForeColor = Accent;
            if (family == 3)
            {
                status.Text = "Check Finder";
                statusDetail.Text = "Confirm Mac DFU mode on the host Mac.";
                return;
            }
            if (device.Multiple)
            {
                status.ForeColor = Theme.Amber;
                status.Text = "Multiple devices";
                statusDetail.Text = "Connect just the Apple device you want to guide.";
                return;
            }

            switch (device.Mode)
            {
                case UsbMode.Dfu:
                    status.ForeColor = Theme.Mint;
                    status.Text = "DFU detected";
                    statusDetail.Text = "Windows sees DFU mode. The device screen should stay black.";
                    break;
                case UsbMode.Recovery:
                    status.ForeColor = Theme.Amber;
                    status.Text = "Recovery detected";
                    statusDetail.Text = index == -2 ? "The device is already in Recovery Mode. Select its guide to begin." :
                        "Follow the guide until Windows detects DFU.";
                    break;
                case UsbMode.Connected:
                    status.ForeColor = Theme.Mint;
                    status.Text = profile == null ? "Apple device connected" : profile.Name;
                    bool matches = profile != null && profile.Family == family && profile.Group == models.SelectedIndex;
                    statusDetail.Text = matches
                        ? "Connected over USB. The selected guide matches this device."
                        : profile != null && profile.Group >= 0
                            ? "Device identified. Select its guide or re-enable auto-select."
                            : "Model unavailable. Unlock the device and check Apple Devices or choose a model.";
                    break;
                case UsbMode.Unavailable:
                    status.Text = "USB unavailable";
                    statusDetail.Text = "Check the device screen and Apple Devices or iTunes.";
                    break;
                default:
                    status.Text = "Connect a device";
                    statusDetail.Text = "Use a USB data cable. Unlock your device for model detection.";
                    break;
            }
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int dark = 1;
            if (DwmSetWindowAttribute(Handle, 20, ref dark, sizeof(int)) != 0)
                DwmSetWindowAttribute(Handle, 19, ref dark, sizeof(int));
        }

        private static Panel Card(Control parent, int x, int y, int width, int height, Color start, Color end, Color border, int radius)
        {
            var panel = new CardPanel(start, end, border, radius);
            panel.SetBounds(x, y, width, height);
            parent.Controls.Add(panel);
            return panel;
        }

        private static Panel Block(Control parent, int x, int y, int width, int height, Color color)
        {
            var panel = new Panel { BackColor = color, TabStop = false };
            panel.SetBounds(x, y, width, height);
            parent.Controls.Add(panel);
            return panel;
        }

        private static Label LabelAt(Control parent, string text, int x, int y, int width, int height, float size, Color color, bool bold = false)
        {
            var label = new Label
            {
                BackColor = Color.Transparent, ForeColor = color, Text = text, UseMnemonic = false, AutoEllipsis = true,
                Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular)
            };
            label.SetBounds(x, y, width, height);
            parent.Controls.Add(label);
            return label;
        }

        private static GuideButton ButtonAt(Control parent, string text, int x, int y, int width, int height, bool primary)
        {
            var button = new GuideButton { Text = text, IsPrimary = primary, BackColor = parent.BackColor };
            button.SetBounds(x, y, width, height);
            parent.Controls.Add(button);
            return button;
        }

        private static LinkLabel LinkAt(Control parent, string text, int x, int y, int width)
        {
            var link = new LinkLabel { Text = text, BackColor = Color.Transparent, LinkColor = Accent, ActiveLinkColor = TextColor, VisitedLinkColor = Accent };
            link.SetBounds(x, y, width, 24);
            parent.Controls.Add(link);
            return link;
        }

        private void DrawModel(object sender, DrawItemEventArgs e)
        {
            e.DrawBackground();
            if (e.Index < 0) return;
            Rectangle bounds = Rectangle.Inflate(e.Bounds, -7, 0);
            TextRenderer.DrawText(e.Graphics, models.Items[e.Index].ToString(), Font, bounds,
                (e.State & DrawItemState.Selected) != 0 ? SystemColors.HighlightText : TextColor,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            e.DrawFocusRectangle();
        }

        private static void PaintLogo(object sender, PaintEventArgs e)
        {
            float scale = ((Control)sender).Width / 42f;
            e.Graphics.TranslateTransform(2 * scale, 1 * scale);
            e.Graphics.ScaleTransform(scale, scale);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(TextColor, 2f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                e.Graphics.DrawLines(pen, new[] { new Point(12, 12), new Point(12, 23), new Point(26, 23), new Point(26, 12) });
                e.Graphics.DrawLine(pen, 16, 12, 16, 17);
                e.Graphics.DrawLine(pen, 22, 12, 22, 17);
                e.Graphics.DrawLine(pen, 19, 23, 19, 29);
            }
        }

        private void OpenLink(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception)
            {
                MessageBox.Show(this, url, "Open this address in your browser");
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                animation.Dispose();
                usbPoll.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}




