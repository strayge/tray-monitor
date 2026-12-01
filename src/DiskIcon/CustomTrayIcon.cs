using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Drawing;
using System.Diagnostics;
using TrayIconLibrary;

namespace DiskIcon
{
    class CustomTrayIcon: TrayIcon
    {
        private CustomSettings settings;
        PerformanceCounter disk1Counter;
        PerformanceCounter disk2Counter;
        PerformanceCounter disk3Counter;
        List<float> measurents_disk1 = new List<float>();
        List<float> measurents_disk2 = new List<float>();
        List<float> measurents_disk3 = new List<float>();

        public CustomTrayIcon()
        {
            settings = CustomSettings.Instance;

            SetUpdateInterval(settings.updateInterval);
            EnableIcon();
        }

        public override void ContextMenuSettings(object sender, EventArgs e)
        {
            SettingsForm form;
            try
            {
                form = new SettingsForm();
            }
            catch (Exception error) when (IsCounterError(error))
            {
                ResetCounters();
                Color foregroundColor = settings.name_disk1.Length > 0 ? settings.foregroundColor_disk1
                    : settings.name_disk2.Length > 0 ? settings.foregroundColor_disk2 : settings.foregroundColor_disk3;
                ShowCounterUnavailable("Disk", error, foregroundColor, settings.backgroundColor, settings.borderColor);
                return;
            }
            form.ShowDialog();
            // immediatly see changes
            SetUpdateInterval(settings.updateInterval);
            UpdateIconTick();
        }

        public override void IconMouseDoubleClickAction()
        {
            Task.Run(() => Utils.StartProgram("perfmon.exe", "/res"));
        }

        public static List<string> GetDisks()
        {
            var result = new List<string>();
            PerformanceCounterCategory pcg = new PerformanceCounterCategory("PhysicalDisk");
            foreach (string diskName in pcg.GetInstanceNames())
                result.Add(diskName);
            return result;
        }

        public float GetDiskUsage(PerformanceCounter counter)
        {
            return Math.Max(100 - counter.NextValue(), 0);
        }

        private float ReadDiskCounter(ref PerformanceCounter counter, string instanceName, ref bool warmingUp)
        {
            if (instanceName.Length == 0)
            {
                counter?.Dispose();
                counter = null;
                return 0;
            }
            if (counter == null || counter.InstanceName != instanceName)
            {
                counter?.Dispose();
                counter = null;
                counter = new PerformanceCounter("PhysicalDisk", "% Idle Time", instanceName);
                counter.NextValue();
                warmingUp = true;
                return 0;
            }
            return GetDiskUsage(counter);
        }

        private void ResetCounters()
        {
            disk1Counter?.Dispose();
            disk1Counter = null;
            disk2Counter?.Dispose();
            disk2Counter = null;
            disk3Counter?.Dispose();
            disk3Counter = null;
        }

        private string BeautifyDiskName(string name)
        {
            if (name == "_Total")
            {
                return "Total";
            }
            if (name.Length >= 2 && Char.IsDigit(name[0]) && name[1] == ' ')
            {
                return "Disk " + name[0].ToString();
            }
            return name;
        }

        public override void UpdateIconTick(object sender = null, EventArgs e = null)
        {
            int iconSize = GetTrayIconsSize();
            const int borderWidth = 1;
            Color backgroundColor = settings.backgroundColor;
            Color borderColor = settings.borderColor;
            int pointWidth = WidthSingleMeasurement();

            float disk1Value;
            float disk2Value;
            float disk3Value;
            bool disk1WarmingUp = false;
            bool disk2WarmingUp = false;
            bool disk3WarmingUp = false;
            Color foregroundColor = settings.foregroundColor_disk1;
            try
            {
                disk1Value = ReadDiskCounter(ref disk1Counter, settings.name_disk1, ref disk1WarmingUp);
                foregroundColor = settings.foregroundColor_disk2;
                disk2Value = ReadDiskCounter(ref disk2Counter, settings.name_disk2, ref disk2WarmingUp);
                foregroundColor = settings.foregroundColor_disk3;
                disk3Value = ReadDiskCounter(ref disk3Counter, settings.name_disk3, ref disk3WarmingUp);
            }
            catch (Exception error) when (IsCounterError(error))
            {
                ResetCounters();
                ShowCounterUnavailable("Disk", error, foregroundColor, backgroundColor, borderColor);
                return;
            }
            if (disk1WarmingUp || disk2WarmingUp || disk3WarmingUp)
            {
                foregroundColor = disk1WarmingUp ? settings.foregroundColor_disk1
                    : disk2WarmingUp ? settings.foregroundColor_disk2 : settings.foregroundColor_disk3;
                ShowCounterUnavailable("Disk", null, foregroundColor, backgroundColor, borderColor);
                return;
            }

            using (Bitmap bitmap = new Bitmap(iconSize, iconSize))
            {
                using (Graphics graphics = Graphics.FromImage(bitmap))
                {
                    graphics.Clear(backgroundColor);
                    string tooltip = "Disks";
                    if (settings.name_disk1.Length > 0)
                    {
                        float newValue = disk1Value;
                        Console.WriteLine("disk1:" + newValue.ToString());
                        measurents_disk1.Add(newValue);
                        for (int i = measurents_disk1.Count - 1; i >= 0; i--)
                        {
                            float value = measurents_disk1[i];
                            var pos = bitmap.Width - (measurents_disk1.Count - 1 - i) * pointWidth;
                            graphics.DrawLine(new Pen(settings.foregroundColor_disk1, pointWidth), pos, bitmap.Height, pos, bitmap.Height - bitmap.Height * value / 100);
                        }
                        tooltip += String.Format("\n{0}: {1:F0}%", BeautifyDiskName(settings.name_disk1), newValue);
                        // clean oldest
                        if (measurents_disk1.Count > bitmap.Width / pointWidth)
                            measurents_disk1.RemoveAt(0);

                    }
                    if (settings.name_disk2.Length > 0)
                    {
                        float newValue = disk2Value;
                        Console.WriteLine("disk2:" + newValue.ToString());
                        measurents_disk2.Add(newValue);
                        for (int i = measurents_disk2.Count - 1; i >= 0; i--)
                        {
                            float value = measurents_disk2[i];
                            var pos = bitmap.Width - (measurents_disk2.Count - 1 - i) * pointWidth;
                            graphics.DrawLine(new Pen(settings.foregroundColor_disk3, pointWidth), pos, bitmap.Height, pos, bitmap.Height - bitmap.Height * value / 100);
                        }
                        tooltip += String.Format("\n{0}: {1:F0}%", BeautifyDiskName(settings.name_disk2), newValue);
                        // clean oldest
                        if (measurents_disk2.Count > bitmap.Width / pointWidth)
                            measurents_disk2.RemoveAt(0);
                    }
                    if (settings.name_disk3.Length > 0)
                    {
                        float newValue = disk3Value;
                        Console.WriteLine("disk3:" + newValue.ToString());
                        measurents_disk3.Add(newValue);
                        for (int i = measurents_disk3.Count - 1; i >= 0; i--)
                        {
                            float value = measurents_disk3[i];
                            var pos = bitmap.Width - (measurents_disk3.Count - 1 - i) * pointWidth;
                            graphics.DrawLine(new Pen(settings.foregroundColor_disk3, pointWidth), pos, bitmap.Height, pos, bitmap.Height - bitmap.Height * value / 100);
                        }
                        tooltip += String.Format("\n{0}: {1:F0}%", BeautifyDiskName(settings.name_disk3), newValue);
                        // clean oldest
                        if (measurents_disk3.Count > bitmap.Width / pointWidth)
                            measurents_disk3.RemoveAt(0);
                    }
                    graphics.DrawRectangle(new Pen(borderColor, borderWidth), 0, 0, (int)bitmap.Width - borderWidth, (int)bitmap.Height - borderWidth);
                    graphics.Save();
                    ChangeIcon(bitmap, tooltip);
                }
            }
        }
    }
}
