using System;
using System.Windows;
using System.Windows.Controls.Primitives;

namespace ROECommunityLauncher.Controls;

/// <summary>UniformGrid, dessen Spaltenzahl sich nach der verfügbaren Breite richtet (Kacheln bleiben etwa gleich groß).</summary>
public class AutoGrid : UniformGrid
{
    public static readonly DependencyProperty MinItemWidthProperty =
        DependencyProperty.Register(nameof(MinItemWidth), typeof(double), typeof(AutoGrid),
            new FrameworkPropertyMetadata(280.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public static readonly DependencyProperty MaxColumnsProperty =
        DependencyProperty.Register(nameof(MaxColumns), typeof(int), typeof(AutoGrid),
            new FrameworkPropertyMetadata(5, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double MinItemWidth { get => (double)GetValue(MinItemWidthProperty); set => SetValue(MinItemWidthProperty, value); }
    public int MaxColumns { get => (int)GetValue(MaxColumnsProperty); set => SetValue(MaxColumnsProperty, value); }

    protected override Size MeasureOverride(Size available)
    {
        if (!double.IsInfinity(available.Width) && available.Width > 0)
        {
            var cols = Math.Clamp((int)(available.Width / MinItemWidth), 1, Math.Max(1, MaxColumns));
            if (Columns != cols) Columns = cols;
        }
        return base.MeasureOverride(available);
    }
}
