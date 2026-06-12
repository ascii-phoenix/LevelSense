using System;

namespace LevelSense
{
    /// <summary>
    /// Provides ambient light readings where available.
    /// On Android uses the device light sensor.
    /// On iOS there is no public ambient light sensor API — UIScreen.Brightness is used as a fallback.
    /// </summary>
    public class LightSensor : IDisposable
    {
        public event Action<float>? BrightnessChanged;

        public float CurrentLux { get; private set; } = 0f;

        bool _started;
        bool _disposed;

        public void Start()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(LightSensor));
            if (_started) return;
            _started = true;

#if ANDROID
            PlatformAndroid_Start();
#elif IOS
            PlatformIOS_Start();
#else
            // not supported on this platform
#endif
        }

        public void Stop()
        {
            if (!_started) return;
            _started = false;

#if ANDROID
            PlatformAndroid_Stop();
#elif IOS
            PlatformIOS_Stop();
#endif
        }

        public void Dispose()
        {
            if (_disposed) return;
            Stop();
            _disposed = true;
        }

#if ANDROID
        // Android implementation
        private Android.Hardware.SensorManager? sensorManager;
        private Android.Hardware.Sensor? lightSensor;
        private SensorListener? listener;

        private void PlatformAndroid_Start()
        {
            var ctx = Android.App.Application.Context;
            sensorManager = (Android.Hardware.SensorManager?)ctx.GetSystemService(Android.Content.Context.SensorService);
            if (sensorManager == null) return;

            lightSensor = sensorManager.GetDefaultSensor(Android.Hardware.SensorType.Light);
            if (lightSensor == null) return;

            // implement the C# binding interface ISensorEventListener
            listener = new SensorListener(this);
            sensorManager.RegisterListener(listener, lightSensor, Android.Hardware.SensorDelay.Ui);
        }

        private void PlatformAndroid_Stop()
        {
            try
            {
                if (sensorManager != null && listener != null)
                {
                    sensorManager.UnregisterListener(listener, lightSensor);
                }
            }
            catch { /* swallow */ }
            finally
            {
                listener?.Dispose(); // release native refs
                listener = null;
                lightSensor = null;
                sensorManager = null;
            }
        }

        // Inner listener implementing the Android ISensorEventListener (correct C# binding)
        private sealed class SensorListener : Java.Lang.Object, Android.Hardware.ISensorEventListener
        {
            readonly WeakReference<LightSensor> _parentRef;
            public SensorListener(LightSensor parent) => _parentRef = new WeakReference<LightSensor>(parent);

            public void OnAccuracyChanged(Android.Hardware.Sensor sensor, Android.Hardware.SensorStatus accuracy) { }

            public void OnSensorChanged(Android.Hardware.SensorEvent e)
            {
                if (e?.Values == null || e.Values.Count == 0) return;
                if (!_parentRef.TryGetTarget(out var parent)) return;

                var lux = e.Values[0];
                parent.CurrentLux = lux;
                parent.BrightnessChanged?.Invoke(lux);
            }
        }
#endif

#if IOS
        private Foundation.NSObject? brightnessObserver;

        private void PlatformIOS_Start()
        {
            CurrentLux = (float)UIKit.UIScreen.MainScreen.Brightness * 1000f; // heuristic scaling
            BrightnessChanged?.Invoke(CurrentLux);

            brightnessObserver = Foundation.NSNotificationCenter.DefaultCenter.AddObserver(
                UIKit.UIScreen.BrightnessDidChangeNotification,
                _ =>
                {
                    var b = (float)UIKit.UIScreen.MainScreen.Brightness;
                    CurrentLux = b * 1000f;
                    BrightnessChanged?.Invoke(CurrentLux);
                });
        }

        private void PlatformIOS_Stop()
        {
            if (brightnessObserver != null)
            {
                Foundation.NSNotificationCenter.DefaultCenter.RemoveObserver(brightnessObserver);
                brightnessObserver.Dispose();
                brightnessObserver = null;
            }
        }
#endif
    }
}