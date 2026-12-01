using System;
using System.Drawing;
using System.Windows.Forms;

namespace TrayIconLibrary
{
    class TrayIcon
    {
        private NotifyIcon notifyIcon;

        // for store state and divide enable/disable clicks
        MenuItem contextMenuAutostartItem;

        public TrayIcon()
        {
            notifyIcon = new NotifyIcon();
            CreateContextMenu();

            updateIconTimer = new Timer();
            updateIconTimer.Interval = 100;
            updateIconTimer.Tick += new EventHandler(UpdateIconTick);

            // icon's tooltip
            notifyIcon.MouseMove += IconMouseMoveEvent;
            // balloon tip
            notifyIcon.MouseClick += IconMouseClickEvent;

            notifyIcon.MouseDoubleClick += IconMouseDoubleClickEvent;
        }

        public void SetUpdateInterval(int interval)
        {
            updateIconTimer.Interval = interval;
        }

        private void CreateContextMenu()
        {
            contextMenuAutostartItem = new MenuItem("&Autostart", ContextMenuAutostart)
            {
                Checked = Autostart.IsEnabled()
            };
            notifyIcon.ContextMenu = new ContextMenu(new[]
            {
                contextMenuAutostartItem,
                new MenuItem("-"),
                new MenuItem("&Settings", ContextMenuSettings),
                new MenuItem("E&xit", ContextMenuExit),
            });
        }

        private void ContextMenuExit(object sender, EventArgs e)
        {
            notifyIcon.Visible = false;
            notifyIcon.Dispose();
            Application.Exit();
        }

        // custom form with settings can be showed here
        public virtual void ContextMenuSettings(object sender, EventArgs e) { }

        private void ContextMenuAutostart(object sender, EventArgs e)
        {
            if (contextMenuAutostartItem.Checked)
            {
                Autostart.Disable();
            }
            else
            {
                Autostart.Enable();
            }
            contextMenuAutostartItem.Checked = Autostart.IsEnabled();
        }

        public void DisableIcon()
        {
            updateIconTimer.Stop();
            notifyIcon.Visible = false;
        }

        public void EnableIcon()
        {
            updateIconTimer.Start();
            notifyIcon.Visible = true;
            UpdateIconTick();
        }

        // for update icon
        public virtual void UpdateIconTick(object sender = null, EventArgs e = null) { }

        private Timer updateIconTimer;

        private string lastCounterError;

        protected static bool IsCounterError(Exception error)
        {
            return error is InvalidOperationException
                || error is ArgumentException
                || error is System.ComponentModel.Win32Exception
                || error is UnauthorizedAccessException
                || error is System.Security.SecurityException
                || error is System.Runtime.InteropServices.COMException;
        }

        protected void ShowCounterUnavailable(string metric, Exception error, Color foregroundColor, Color backgroundColor, Color borderColor, string status = null)
        {
            if (error != null && error.ToString() != lastCounterError)
            {
                lastCounterError = error.ToString();
                try
                {
                    string directory = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TrayMonitor");
                    System.IO.Directory.CreateDirectory(directory);
                    System.IO.File.WriteAllText(System.IO.Path.Combine(directory, metric + "-counter-error.log"),
                        DateTime.Now.ToString("O") + Environment.NewLine + lastCounterError);
                }
                catch (Exception logError) when (logError is System.IO.IOException
                    || logError is UnauthorizedAccessException || logError is System.Security.SecurityException)
                {
                    // Diagnostics must not turn a recoverable counter error into a crash.
                }
            }

            int size = GetTrayIconsSize();
            using (Bitmap bitmap = new Bitmap(size, size))
            using (Graphics graphics = Graphics.FromImage(bitmap))
            using (Pen borderPen = new Pen(borderColor, 1))
            using (Brush brush = new SolidBrush(foregroundColor))
            using (Font font = new Font("Segoe UI", size * 0.7f, FontStyle.Bold, GraphicsUnit.Pixel))
            using (StringFormat format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            {
                graphics.Clear(backgroundColor);
                graphics.DrawString("?", font, brush, new RectangleF(0, 0, size, size), format);
                graphics.DrawRectangle(borderPen, 0, 0, size - 1, size - 1);
                string tooltip = metric + ": " + (error == null ? status ?? "Waiting for a counter sample" : error.Message);
                ChangeIcon(bitmap, tooltip);
            }
        }

        protected int GetTrayIconsSize()
        {
            // get size for tray icons on current system (depends on DPI)
            return WinApi.GetSystemMetrics(WinApi.SM_CXSMICON);
        }

        // depends on DPI
        public int WidthSingleMeasurement()
        {
            if (GetTrayIconsSize() <= 16)
            {
                return 1;
            }
            else
            {
                return 2;
            }
        }

        // old icon cached to allow changing only tooltip
        private Bitmap cachedIconBitmap;

        // update both icon and tooltip
        public void ChangeIcon(Bitmap bitmap = null, string tooltip = null)
        {
            // always get bitmap for set
            if (bitmap == null)
            {
                bitmap = cachedIconBitmap;
            }
            else
            {
                if (cachedIconBitmap != null)
                {
                    cachedIconBitmap.Dispose();
                }
                cachedIconBitmap = (Bitmap)bitmap.Clone();
            }
            if (bitmap == null)
            {
                return;
            }

            System.IntPtr intPtr = bitmap.GetHicon();
            try
            {
                using (Icon icon = Icon.FromHandle(intPtr))
                {
                    notifyIcon.Icon = icon;

                    // changing tooltip only while valid icon handler
                    if (tooltip != null)
                    {
                        // .NET Framework NotifyIcon limits text to 63 UTF-16 code units.
                        int length = Math.Min(tooltip.Length, 63);
                        if (length < tooltip.Length && char.IsHighSurrogate(tooltip[length - 1]) && char.IsLowSurrogate(tooltip[length]))
                        {
                            length--;
                        }
                        notifyIcon.Text = tooltip.Substring(0, length);
                    }
                }
            }
            finally
            {
                WinApi.DestroyIcon(intPtr);
            }
        }

        // update only icon
        public void SetIcon(Bitmap bitmap)
        {
            ChangeIcon(bitmap, null);
        }

        // update only tooltip
        public void SetTooltip(string text)
        {
            ChangeIcon(null, text);
        }

        // will be executed only after hovering mouse
        // it allow contains here more heavy calculations
        // than at each icon updating
        public virtual void IconHovered() { }

        private long latestTooltipHoverUpdate;

        protected int tooltipHoverMinimumDelay = 1000;

        private void IconMouseMoveEvent(object sender = null, EventArgs e = null)
        {
            long now = Utils.UtcNowMilliseconds();
            // fire TooltipHovered event with minimum delay equals 1000 ms
            if ((now - latestTooltipHoverUpdate) > tooltipHoverMinimumDelay)
            {
                // update timestamp immedialty to prevent several calculation at same time
                latestTooltipHoverUpdate = now + 10000;
                    
                IconHovered();
                // calculate time delta from end of calculation
                latestTooltipHoverUpdate = now;
            }
        }

        private Timer timerForWaitDoubleClick;

        // show balloontip on left moube button
        private void IconMouseClickEvent(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                // check time from latest double click
                if (timerForWaitDoubleClick != null)
                {
                    int latestDoubleClick = (int)timerForWaitDoubleClick.Tag;
                    int now = System.Environment.TickCount;
                    if ((now - latestDoubleClick) < SystemInformation.DoubleClickTime)
                    {
                        return;
                    }
                }
                timerForWaitDoubleClick = new Timer();
                timerForWaitDoubleClick.Interval = SystemInformation.DoubleClickTime;
                timerForWaitDoubleClick.Tag = 0; // double click timing
                timerForWaitDoubleClick.Tick += (s, a) =>
                {
                    IconMouseClickAction();
                    timerForWaitDoubleClick.Stop();
                };
                timerForWaitDoubleClick.Start();
            }
        }

        private void IconMouseDoubleClickEvent(object sender, MouseEventArgs e)
        {
            if (timerForWaitDoubleClick != null)
            {
                timerForWaitDoubleClick.Stop();
                // set time to prevent fire event on second click
                timerForWaitDoubleClick.Tag = System.Environment.TickCount;
            }
            IconMouseDoubleClickAction();
        }

        // default actions
        public virtual void IconMouseClickAction()
        {
            if (balloonText != null)
            {
                ShowBalloon(balloonText, balloonTitle);
            }
        }

        public virtual void IconMouseDoubleClickAction() { }

        private Timer balloonTimer;
        protected string balloonText;
        protected string balloonTitle;

        // set data for balloontip
        public void SetBalloon(string text = null, string title = null)
        {
            balloonText = text;
            balloonTitle = title;
        }

        protected void ShowBalloon(string text, string title = null)
        {
            if (balloonTimer != null)
            {
                return;
            }
            balloonTimer = new Timer();
            balloonTimer.Interval = 2000;
            balloonTimer.Tick += HideBalloon;
            balloonTimer.Start();
            notifyIcon.BalloonTipClosed += HideBalloon;
            notifyIcon.ShowBalloonTip(2000, title, text, ToolTipIcon.Info);
        }

        private void HideBalloon(object sender = null, EventArgs e = null)
        {
            if (balloonTimer == null)
            {
                return;
            }
            balloonTimer.Stop();
            balloonTimer.Dispose();
            balloonTimer = null;
        }

    }
}
