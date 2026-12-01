using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Drawing;
using System.Diagnostics;
using System.Management;
using TrayIconLibrary;

namespace GpuIcon
{
    class CustomTrayIcon: TrayIcon
    {
        private CustomSettings settings;
        List<float> measurements = new List<float>();

        public CustomTrayIcon()
        {
            settings = CustomSettings.Instance;

            SetUpdateInterval(settings.updateInterval);
            EnableIcon();
        }

        public override void ContextMenuSettings(object sender, EventArgs e)
        {
            new SettingsForm().ShowDialog();
            SetUpdateInterval(settings.updateInterval);
            UpdateIconTick();
        }

        public float GetGpuUsage()
        {
            float totalLoad = 0;

            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    "SELECT Name, UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine"))
                using (var results = searcher.Get())
                {
                    foreach (ManagementObject obj in results)
                    {
                        try
                        {
                            string instanceName = obj["Name"]?.ToString() ?? "";

                            if (instanceName.Contains("engtype_3D"))
                            {
                                object utilValue = obj["UtilizationPercentage"];
                                if (utilValue != null)
                                {
                                    totalLoad += Convert.ToSingle(utilValue);
                                }
                            }
                        }
                        finally
                        {
                            obj.Dispose();
                        }
                    }
                }
            }
            catch (ManagementException)
            {
            }
            catch (Exception)
            {
            }
            
            return Math.Min(totalLoad, 100);
        }

        public override void UpdateIconTick(object sender = null, EventArgs e = null)
        {
            Color foregroundColor = settings.foregroundColor;
            Color backgroundColor = settings.backgroundColor;
            Color borderColor = settings.borderColor;

            int pointWidth = WidthSingleMeasurement();

            float newValue = GetGpuUsage();

            int iconSize = GetTrayIconsSize();
            using (Bitmap bitmap = new Bitmap(iconSize, iconSize))
            {
                using (Graphics graphics = Graphics.FromImage(bitmap))
                {
                    graphics.Clear(backgroundColor);

                    measurements.Add(newValue);
                    if (measurements.Count > (bitmap.Width / pointWidth))
                    {
                        measurements.RemoveAt(0);
                    }

                    for (int i = measurements.Count - 1; i >= 0; i--)
                    {
                        float value = measurements[i];
                        var pos = bitmap.Width - (measurements.Count - 1 - i) * pointWidth;

                        graphics.DrawLine(new Pen(foregroundColor, pointWidth), pos, bitmap.Height, pos, bitmap.Height - bitmap.Height * value / 100);
                    }

                    int borderWidth = 1;
                    graphics.DrawRectangle(new Pen(borderColor, borderWidth), 0, 0, (int)bitmap.Width - borderWidth, (int)bitmap.Height - borderWidth);

                    graphics.Save();
                    string tooltip = String.Format("GPU: {0:F0}%\nAvg: {1:F0}%", newValue, measurements.Count > 0 ? measurements.Average() : 0);
                    ChangeIcon(bitmap, tooltip);
                }
            }
        }

        public override void IconHovered()
        {
        }

        public override void IconMouseDoubleClickAction()
        {
            Task.Run(() => Utils.StartProgram("taskmgr.exe"));
        }

        public override void IconMouseClickAction()
        {
        }
    }
}
