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
        private Task<float> gpuUsageTask;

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
            
            return Math.Min(totalLoad, 100);
        }

        public override void UpdateIconTick(object sender = null, EventArgs e = null)
        {
            float? newValue = null;
            if (gpuUsageTask != null)
            {
                if (!gpuUsageTask.IsCompleted)
                {
                    return;
                }
                try
                {
                    newValue = gpuUsageTask.GetAwaiter().GetResult();
                }
                catch (Exception error) when (IsCounterError(error) || error is ManagementException)
                {
                    gpuUsageTask = Task.Run(GetGpuUsage);
                    ShowCounterUnavailable("GPU", error, settings.foregroundColor, settings.backgroundColor, settings.borderColor);
                    return;
                }
            }
            gpuUsageTask = Task.Run(GetGpuUsage);

            Color foregroundColor = settings.foregroundColor;
            Color backgroundColor = settings.backgroundColor;
            Color borderColor = settings.borderColor;

            int pointWidth = WidthSingleMeasurement();

            int iconSize = GetTrayIconsSize();
            int borderWidth = 1;
            using (Bitmap bitmap = new Bitmap(iconSize, iconSize))
            {
                using (Graphics graphics = Graphics.FromImage(bitmap))
                using (Pen foregroundPen = new Pen(foregroundColor, pointWidth))
                using (Pen borderPen = new Pen(borderColor, borderWidth))
                {
                    graphics.Clear(backgroundColor);

                    if (newValue.HasValue)
                    {
                        measurements.Add(newValue.Value);
                    }
                    if (measurements.Count > (bitmap.Width / pointWidth))
                    {
                        measurements.RemoveAt(0);
                    }

                    for (int i = measurements.Count - 1; i >= 0; i--)
                    {
                        float value = measurements[i];
                        var pos = bitmap.Width - (measurements.Count - 1 - i) * pointWidth;

                        graphics.DrawLine(foregroundPen, pos, bitmap.Height, pos, bitmap.Height - bitmap.Height * value / 100);
                    }

                    graphics.DrawRectangle(borderPen, 0, 0, (int)bitmap.Width - borderWidth, (int)bitmap.Height - borderWidth);

                    graphics.Save();
                    string tooltip = newValue.HasValue
                        ? String.Format("GPU: {0:F0}%\nAvg: {1:F0}%", newValue.Value, measurements.Average())
                        : "GPU: Measuring...";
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
