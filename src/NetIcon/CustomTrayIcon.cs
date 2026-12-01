using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using TrayIconLibrary;

namespace NetIcon
{
    class CustomTrayIcon: TrayIcon
    {
        private CustomSettings settings;
        List<float> measurementsPercents = new List<float>();
        List<PerformanceCounter> counters = new List<PerformanceCounter>();
        private bool countersInitialized;

        public CustomTrayIcon()
        {
            settings = CustomSettings.Instance;

            // periodical check for new network interfaces
            Timer checkNICTimer = new Timer();
            checkNICTimer.Interval = 60 * 1000;
            checkNICTimer.Tick += CheckNICList;
            checkNICTimer.Start();

            SetUpdateInterval(settings.updateInterval);
            EnableIcon();
        }

        public override void ContextMenuSettings(object sender, EventArgs e)
        {
            new SettingsForm().ShowDialog();
            // immediatly see changes
            SetUpdateInterval(settings.updateInterval);
            UpdateIconTick();
        }

        public override void IconMouseDoubleClickAction()
        {
            Task.Run(() => Utils.StartProgram("perfmon.exe", "/res"));
        }

        private void CheckNICList(object sender, EventArgs e)
        {
            if (!countersInitialized)
            {
                return;
            }

            try
            {
                var pcg = new PerformanceCounterCategory("Network Adapter");
                if (counters.Count != pcg.GetInstanceNames().Length)
                {
                    UpdateNICList();
                    ShowCounterUnavailable("Network", null, settings.foregroundColor, settings.backgroundColor, settings.borderColor);
                }
            }
            catch (Exception error) when (IsCounterError(error))
            {
                ResetCounters();
                ShowCounterUnavailable("Network", error, settings.foregroundColor, settings.backgroundColor, settings.borderColor);
            }
        }

        private void ResetCounters()
        {
            countersInitialized = false;
            foreach (var counter in counters)
            {
                counter.Dispose();
            }
            counters.Clear();
        }

        private void UpdateNICList()
        {
            ResetCounters();
            var pcg = new PerformanceCounterCategory("Network Adapter");
            foreach (var networkInterface in pcg.GetInstanceNames())
            {
                var counter = new PerformanceCounter("Network Adapter", "Bytes Total/sec", networkInterface);
                counters.Add(counter);
                counter.NextValue();
            }
            countersInitialized = true;
        }

        public float GetNetworkLoad()
        {
            float totalBytes = 0;
            foreach (var counter in counters)
            {
                totalBytes += counter.NextValue();
            }
            return totalBytes;
        }

        public override void UpdateIconTick(object sender = null, EventArgs e = null)
        {
            Color foregroundColor = settings.foregroundColor;
            Color backgroundColor = settings.backgroundColor;
            Color borderColor = settings.borderColor;

            float newValueMbit;
            try
            {
                if (!countersInitialized)
                {
                    UpdateNICList();
                    ShowCounterUnavailable("Network", null, foregroundColor, backgroundColor, borderColor);
                    return;
                }

                newValueMbit = GetNetworkLoad() * 8 / 1024 / 1024;
            }
            catch (Exception error) when (IsCounterError(error))
            {
                ResetCounters();
                ShowCounterUnavailable("Network", error, foregroundColor, backgroundColor, borderColor);
                return;
            }

            int pointWidth = WidthSingleMeasurement();
            long bandwidthMaxMbit = settings.maxBandwithBitPerSecond / 1024 / 1024;

            int iconSize = GetTrayIconsSize();
            using (Bitmap bitmap = new Bitmap(iconSize, iconSize))
            {
                using (Graphics graphics = Graphics.FromImage(bitmap))
                {
                    graphics.Clear(backgroundColor);

                    measurementsPercents.Add(100 * newValueMbit / bandwidthMaxMbit);
                    if (measurementsPercents.Count > bitmap.Width / pointWidth)
                    {
                        measurementsPercents.RemoveAt(0);
                    }

                    for (int i = measurementsPercents.Count - 1; i >= 0; i--)
                    {
                        float value = measurementsPercents[i];
                        var pos = bitmap.Width - (measurementsPercents.Count - 1 - i) * pointWidth;
                        graphics.DrawLine(new Pen(foregroundColor, pointWidth), pos, bitmap.Height, pos, bitmap.Height - bitmap.Height * value / 100);
                    }

                    int borderWidth = 1;
                    graphics.DrawRectangle(new Pen(borderColor, borderWidth), 0, 0, (int)bitmap.Width - borderWidth, (int)bitmap.Height - borderWidth);

                    graphics.Save();
                    float averageBandwithMbit = measurementsPercents.Average() * bandwidthMaxMbit / 100;
                    int averageTime = measurementsPercents.Count * settings.updateInterval / 1000;
                    string tooltip = String.Format("Network\nCurrent: {0:F0} Mbit/s\nAvg ({2}s): {1:F0} Mbit/s", newValueMbit, averageBandwithMbit, averageTime);
                    ChangeIcon(bitmap, tooltip);
                }
            }
        }
    }
}
