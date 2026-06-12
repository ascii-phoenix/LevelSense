using System;
using Microsoft.Maui.Devices.Sensors;

namespace LevelSense
{
    public class LevelSensor
    {
        public event Action<double, double, double>? TiltChanged;

        public void Start()
        {
            Accelerometer.ReadingChanged += Accelerometer_ReadingChanged;
            Accelerometer.Start(SensorSpeed.UI);
        }

        private void Accelerometer_ReadingChanged(object sender, AccelerometerChangedEventArgs e)
        {
            var x = e.Reading.Acceleration.X;
            var y = e.Reading.Acceleration.Y;
            var z = e.Reading.Acceleration.Z;
            TiltChanged?.Invoke(x, y, z);
        }

        public void Stop()
        {
            Accelerometer.Stop();
            Accelerometer.ReadingChanged -= Accelerometer_ReadingChanged;
        }
    }
}
