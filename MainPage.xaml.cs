using System;
using System.Diagnostics;
using Microsoft.Maui.Devices.Sensors;
using Microsoft.Maui.Controls;

namespace LevelSense;

public partial class MainPage : ContentPage
{
    LevelSensor sensor = new LevelSensor();
    LightSensor lightSensor = new LightSensor();

    // 0 = X, 1 = Y, 2 = Z
    int currentAxis = 0;
    readonly char[] axisNames = new[] { 'X', 'Y', 'Z' };

    // --- customization fields ---
    readonly double smoothing = 0.12;
    readonly double curveExponent = 1.0;
    readonly double snapToleranceDeg = 3.0;
    readonly double edgePadding = 10.0;

    // internal state for smooth interpolation
    double prevTx = 0.0;
    double prevTy = 0.0;

    public MainPage()
    {
        InitializeComponent();

        // Level sensor (existing)
        sensor.TiltChanged += UpdateLevelDisplay;
        sensor.Start();

        // Light sensor (new) — update UI if a Label named "BrightnessLabel" exists,
        // otherwise log to debug output.
        lightSensor.BrightnessChanged += OnBrightnessChanged;
        lightSensor.Start();

        UpdateAxisLabel();

        // initialize prev translations after layout
        this.SizeChanged += (_, _) =>
        {
            prevTx = Bubble.TranslationX;
            prevTy = Bubble.TranslationY;
        };
    }

    void OnBrightnessChanged(float lux)
    {
        // update UI on main thread safely
        Dispatcher.Dispatch(() =>
        {
            var label = this.FindByName<Label>("BrightnessLabel");
            if (label != null)
            {
                label.Text = $"Brightness: {lux:F0} lx";
            }
            else
            {
                Debug.WriteLine($"Brightness: {lux:F0} lx");
            }
        });
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        // be a good citizen: stop sensors and dispose listeners
        try
        {
            sensor.Stop();
        }
        catch { }

        try
        {
            lightSensor.Stop();
            lightSensor.Dispose();
        }
        catch { }
    }

    void OnGridTapped(object? sender, EventArgs e)
    {
        // Cycle axis on each tap
        currentAxis = (currentAxis + 1) % 3;
        UpdateAxisLabel();
    }

    void UpdateAxisLabel()
    {
        AxisLabel.Text = $"Axis: {axisNames[currentAxis]}";
    }

    // helper: linear interpolation
    static double Lerp(double a, double b, double t) => a + (b - a) * t;

    void UpdateLevelDisplay(double x, double y, double z)
    {
        // Ensure UI updates happen on main thread
        Dispatcher.Dispatch(() =>
        {
            // compute angle between chosen axis and gravity vector for display
            double magnitude = Math.Sqrt(x * x + y * y + z * z);
            if (magnitude <= 0.0)
            {
                AngleLabel.Text = "Angle: 0°";
                return;
            }

            double component = currentAxis == 0 ? x : currentAxis == 1 ? y : z;
            double ratio = Math.Clamp(component / magnitude, -1.0, 1.0);
            double angleRad = Math.Acos(ratio); // 0 = axis aligned with gravity
            double angleDeg = angleRad * (180.0 / Math.PI);
            AngleLabel.Text = $"Angle: {angleDeg:F1}°";

            // --- semicircle path logic (quadrant-centered) ---
            double gridW = RootGrid.Width;
            double gridH = RootGrid.Height;
            if (gridW <= 0 || gridH <= 0)
                return; // layout not ready yet

            double centerX = gridW / 2.0;
            double centerY = gridH / 2.0;

            // Bubble diameter (use measured size or WidthRequest fallback)
            double bubbleDiameter = (Bubble.Width > 0) ? Bubble.Width : Bubble.WidthRequest;
            if (double.IsNaN(bubbleDiameter) || bubbleDiameter <= 0) bubbleDiameter = 50;
            double bubbleRadius = bubbleDiameter / 2.0;

            double radius = Math.Min(gridW, gridH) / 2.0 - bubbleRadius - edgePadding;
            if (radius < 10) radius = 10;

            // Compute a 0..360 bearing from accelerometer X/Y (Atan2 returns -PI..PI)
            double azimuthRad = Math.Atan2(y, x);
            double azimuthDeg = azimuthRad * (180.0 / Math.PI);
            double normalized = (azimuthDeg % 360.0 + 360.0) % 360.0; // 0..360

            // Determine nearest 90° center (0,90,180,270)
            double nearest90 = Math.Round(normalized / 90.0) * 90.0;
            nearest90 = (nearest90 % 360.0 + 360.0) % 360.0;

            // delta in range [-45,45] because of rounding
            double delta = normalized - nearest90;
            if (delta > 180.0) delta -= 360.0;
            if (delta < -180.0) delta += 360.0;

            // Map the local quadrant range [-45..+45] to semicircle phi [0..PI]
            // t==0 -> -45° -> phi=0 (right end), t==0.5 -> 0° -> phi=PI/2 (top), t==1 -> +45° -> phi=PI (left end)
            double t = (delta + 45.0) / 90.0; // 0..1
            t = Math.Clamp(t, 0.0, 1.0);

            if (curveExponent != 1.0)
                t = Math.Pow(t, curveExponent);

            double phi = t * Math.PI;

            // snap to top if very close to multiple of 90°
            if (Math.Abs(delta) <= snapToleranceDeg)
                phi = Math.PI / 2.0;

            // compute target position on upper semicircle (centered at grid center)
            double targetX = centerX + radius * Math.Cos(phi);
            double targetY = centerY - radius * Math.Sin(phi);

            double targetTx = targetX - centerX;
            double targetTy = targetY - centerY;

            // smooth interpolation
            prevTx = Lerp(prevTx, targetTx, smoothing);
            prevTy = Lerp(prevTy, targetTy, smoothing);

            Bubble.TranslationX = prevTx;
            Bubble.TranslationY = prevTy;

            // --- compute ±45° marker positions around the same nearest90 center ---
            double leftAngle = (nearest90 - 45.0 + 360.0) % 360.0;
            double rightAngle = (nearest90 + 45.0) % 360.0;

            // map left/right to phi ends (left -> phi=PI, right -> phi=0) via same t mapping
            double tLeft = 0.0;   // left end of semicircle (phi = 0) corresponds to -45? Using same mapping as above:
            double tRight = 1.0;  // right end of semicircle (phi = PI)
            // However to keep visual order consistent: right (+-45 negative) -> phi=0, left (+45 positive) -> phi=PI
            // Compute positions explicitly:
            double phiRight = 0.0; // nearest90 -45 -> right end
            double phiLeft = Math.PI; // nearest90 +45 -> left end

            double markerRightX = centerX + radius * Math.Cos(phiRight);
            double markerRightY = centerY - radius * Math.Sin(phiRight);
            double markerLeftX = centerX + radius * Math.Cos(phiLeft);
            double markerLeftY = centerY - radius * Math.Sin(phiLeft);

            // Place markers and labels
            MarkerRight.TranslationX = markerRightX - centerX;
            MarkerRight.TranslationY = markerRightY - centerY;
            MarkerLeft.TranslationX = markerLeftX - centerX;
            MarkerLeft.TranslationY = markerLeftY - centerY;

            double labelOffsetY = -18.0;
            MarkerRightLabel.TranslationX = markerRightX - centerX;
            MarkerRightLabel.TranslationY = markerRightY - centerY + labelOffsetY;
            MarkerLeftLabel.TranslationX = markerLeftX - centerX;
            MarkerLeftLabel.TranslationY = markerLeftY - centerY + labelOffsetY;

            // update marker labels if you want to show relative to nearest90 center
            MarkerLeftLabel.Text = $"-45°";
            MarkerRightLabel.Text = $"+45°";
        });
    }
}
