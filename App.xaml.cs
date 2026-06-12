using Microsoft.Maui.Controls;
using Microsoft.Maui.ApplicationModel;
using System.Collections.Generic;
using System.Diagnostics;

namespace LevelSense;

public partial class App : Application
{
    private readonly LightSensor _lightSensor = new();
    private AppTheme? _lastAppliedTheme;

    // Tune thresholds (with hysteresis) and smoothing
    private const float LuxEnterLight = 300f; // switch to Light when avg >= this
    private const float LuxEnterDark  = 100f; // switch to Dark  when avg <= this
    private const int   SampleCount   = 5;    // moving average window

    private readonly Queue<float> _samples = new();

    public App()
    {
        InitializeComponent();

        Application.Current.UserAppTheme = AppTheme.Unspecified;

        _lightSensor.BrightnessChanged += OnBrightnessChanged;
        _lightSensor.Start(); // no-op on unsupported platforms

        MainPage = new MainPage();
    }

    private void OnBrightnessChanged(float lux)
    {
        Enqueue(lux);
        var avg = Average();

        Debug.WriteLine($"[Theme] Lux={lux:F0}, Avg={avg:F0}");

        var desired = _lastAppliedTheme ?? InferInitial(avg);

        if (avg >= LuxEnterLight) desired = AppTheme.Light;
        else if (avg <= LuxEnterDark) desired = AppTheme.Dark;
        else if (desired == null) desired = InferInitial(avg);

        if (desired != _lastAppliedTheme)
        {
            _lastAppliedTheme = desired;
            MainThread.BeginInvokeOnMainThread(() =>
            {
                if (Application.Current != null)
                {
                    Application.Current.UserAppTheme = desired;
                    Debug.WriteLine($"[Theme] Switched to {desired}");
                }
            });
        }
    }

    private AppTheme InferInitial(float avg)
        => avg >= (LuxEnterLight + LuxEnterDark) / 2f ? AppTheme.Light : AppTheme.Dark;

    private void Enqueue(float v)
    {
        _samples.Enqueue(v);
        while (_samples.Count > SampleCount) _samples.Dequeue();
    }

    private float Average()
    {
        if (_samples.Count == 0) return 0f;
        float sum = 0f;
        foreach (var s in _samples) sum += s;
        return sum / _samples.Count;
    }
}