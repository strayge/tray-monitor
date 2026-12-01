using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using TrayIconLibrary;
using NAudio.Wave;
using NAudio.CoreAudioApi;

namespace MicIcon
{
    class CustomTrayIcon: TrayIcon
    {
        private CustomSettings settings;
        List<float> measurementsPercents = new List<float>();
        List<PerformanceCounter> counters = new List<PerformanceCounter>();
        private readonly object captureLock = new object();
        WaveInEvent waveIn;
        float value = 0;
        bool sampleAvailable;
        bool captureStopped;
        bool captureStopping;
        Exception captureError;
        bool checkDevice = true;
        string deviceId = "";
        string deviceName = "";

        public CustomTrayIcon()
        {
            settings = CustomSettings.Instance;

            // periodical check for changed default device
            var checkDeviceTimer = new System.Windows.Forms.Timer();
            checkDeviceTimer.Interval = 60 * 1000;
            checkDeviceTimer.Tick += (sender, args) => { checkDevice = true; };
            checkDeviceTimer.Start();

            SetUpdateInterval(settings.updateInterval);
            EnableIcon();
        }

        public void UpdateDeviceList()
        {
            string nextId;
            string nextName;
            using (var enumerator = new MMDeviceEnumerator())
            using (var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Capture, Role.Communications))
            {
                nextId = device.ID;
                nextName = device.FriendlyName;
            }
            if (waveIn != null)
            {
                if (deviceId == nextId)
                {
                    deviceName = nextName;
                    checkDevice = false;
                }
                else
                {
                    StopCapture();
                }
                return;
            }

            int count = WaveIn.DeviceCount;
            if (count == 0)
            {
                throw new InvalidOperationException("No microphone input device is available.");
            }
            int deviceNumber = -1;
            for (int n = 0; n < count; n++)
            {
                if (nextName.Contains(WaveIn.GetCapabilities(n).ProductName))
                {
                    deviceNumber = n;
                    break;
                }
            }
            var capture = new WaveInEvent { DeviceNumber = deviceNumber };
            capture.DataAvailable += CaptureDataAvailable;
            capture.RecordingStopped += CaptureRecordingStopped;
            lock (captureLock)
            {
                waveIn = capture;
            }
            try
            {
                capture.StartRecording();
            }
            catch (Exception error)
            {
                // A failed native open/start has not launched the recording worker.
                lock (captureLock)
                {
                    captureStopped = true;
                    captureError = error;
                }
                throw;
            }
            deviceId = nextId;
            deviceName = nextName;
            checkDevice = false;
        }

        private void CaptureDataAvailable(object sender, WaveInEventArgs args)
        {
            float peak = 0;
            for (int index = 0; index + 1 < args.BytesRecorded; index += 2)
            {
                short sample = (short)((args.Buffer[index + 1] << 8) | args.Buffer[index]);
                peak = Math.Max(peak, Math.Abs(sample / 32768f));
            }
            lock (captureLock)
            {
                if (ReferenceEquals(sender, waveIn) && !captureStopping && !captureStopped && captureError == null && args.BytesRecorded >= 2)
                {
                    value = Math.Max(value, peak);
                    sampleAvailable = true;
                }
            }
        }

        private void CaptureRecordingStopped(object sender, StoppedEventArgs args)
        {
            lock (captureLock)
            {
                if (!ReferenceEquals(sender, waveIn)) return;
                captureStopped = true;
                if (!captureStopping)
                {
                    captureError = args.Exception ?? new InvalidOperationException("Microphone recording stopped.");
                }
                else if (captureError == null)
                {
                    captureError = args.Exception;
                }
            }
        }

        private void StopCapture()
        {
            lock (captureLock)
            {
                if (waveIn == null || captureStopped) return;
                captureStopping = true;
                sampleAvailable = false;
                value = 0;
            }
            try
            {
                waveIn.StopRecording();
            }
            catch (Exception error) when (IsCounterError(error) || error is NAudio.MmException)
            {
                lock (captureLock)
                {
                    captureError = error;
                    captureStopping = false;
                }
            }
        }

        private void ReleaseCapture()
        {
            var capture = waveIn;
            if (capture != null)
            {
                capture.DataAvailable -= CaptureDataAvailable;
                capture.RecordingStopped -= CaptureRecordingStopped;
                try
                {
                    capture.Dispose();
                }
                catch (Exception error) when (IsCounterError(error) || error is NAudio.MmException || error is NullReferenceException)
                {
                    // NAudio can leave null buffer entries after a failed native preparation.
                    // Retain ownership until cleanup succeeds, rather than opening another device.
                    throw new InvalidOperationException("Capture cleanup failed; restart MicIcon.", error);
                }
            }
            lock (captureLock)
            {
                waveIn = null;
                captureStopped = captureStopping = sampleAvailable = false;
                captureError = null;
                value = 0;
            }
        }

        private bool TryGetMicrophoneLevel(out float level)
        {
            level = 0;
            try
            {
                Exception error;
                bool stopped;
                lock (captureLock)
                {
                    error = captureError;
                    stopped = captureStopped;
                }
                if (stopped)
                {
                    // StopRecording is asynchronous; only this notification makes disposal safe.
                    ReleaseCapture();
                    if (error != null)
                    {
                        ShowCaptureUnavailable(error);
                        return false;
                    }
                }
                else if (error != null)
                {
                    StopCapture();
                    ShowCaptureUnavailable(error);
                    return false;
                }
                if (captureStopping)
                {
                    StopCapture();
                    lock (captureLock) error = captureError;
                    ShowCaptureUnavailable(error);
                    return false;
                }
                if (waveIn == null || checkDevice)
                {
                    UpdateDeviceList();
                }
                lock (captureLock)
                {
                    error = captureError;
                    if (!captureStopped && !captureStopping && error == null && sampleAvailable)
                    {
                        level = value;
                        value = 0;
                        sampleAvailable = false;
                        return true;
                    }
                    // The refresh timer can run faster than audio buffers arrive.
                    if (!captureStopped && !captureStopping && error == null && measurementsPercents.Count > 0)
                    {
                        return false;
                    }
                }
                ShowCaptureUnavailable(error);
            }
            catch (Exception error) when (IsCounterError(error) || error is NAudio.MmException)
            {
                lock (captureLock)
                {
                    if (waveIn != null) captureError = error;
                }
                StopCapture();
                ShowCaptureUnavailable(error);
            }
            return false;
        }

        private void ShowCaptureUnavailable(Exception error)
        {
            ShowCounterUnavailable("Microphone", error, settings.foregroundColor, settings.backgroundColor,
                settings.borderColor, "Waiting for microphone samples");
        }

        public override void ContextMenuSettings(object sender, EventArgs e)
        {
            new SettingsForm().ShowDialog();
            // immediatly see changes
            checkDevice = true;
            SetUpdateInterval(settings.updateInterval);
            UpdateIconTick();
        }

        public override void IconMouseDoubleClickAction() {}

        public override void UpdateIconTick(object sender = null, EventArgs e = null)
        {
            float peak;
            if (!TryGetMicrophoneLevel(out peak)) return;

            Color foregroundColor = settings.foregroundColor;
            Color backgroundColor = settings.backgroundColor;
            Color borderColor = settings.borderColor;

            int pointWidth = WidthSingleMeasurement();

            int iconSize = GetTrayIconsSize();
            using (Bitmap bitmap = new Bitmap(iconSize, iconSize))
            {
                using (Graphics graphics = Graphics.FromImage(bitmap))
                {
                    graphics.Clear(backgroundColor);

                    measurementsPercents.Add(peak * 100 * settings.boost / 10);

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
                    ChangeIcon(bitmap, deviceName);
                }
            }
        }
    }
}
