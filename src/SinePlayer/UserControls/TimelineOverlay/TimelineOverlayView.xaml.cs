// Copyright (c) aicd0. All rights reserved.
// Licensed under the GNU General Public License v3.0 or later.

using System;
using System.Collections.Generic;

using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;

using SinePlayer.Common.BaseUI;

using Windows.UI;

namespace SinePlayer.UserControls.TimelineOverlay;

internal sealed partial class TimelineOverlayView : BaseUserControl
{
    private const double MarkerOffset = -9.0;
    private const double PointSize = 6.0;
    private const double RangeHeight = 4.0;

    private static readonly Color sChapterColor = Color.FromArgb(128, 0, 0x78, 0xD4);

    private static readonly TimelineOverlayLayer[] sLayerOrder =
    [
        TimelineOverlayLayer.WatchedRegion,
        TimelineOverlayLayer.Chapter,
        TimelineOverlayLayer.Bookmark,
    ];

    private readonly Dictionary<TimelineOverlayLayer, TimelineOverlayItem[]> _layers = [];
    private TimeSpan _duration = TimeSpan.Zero;

    public TimelineOverlayView()
    {
        InitializeComponent();
        SizeChanged += TimelineOverlayView_SizeChanged;
    }

    public void SetDuration(TimeSpan duration)
    {
        if (_duration == duration)
        {
            return;
        }

        _duration = duration;
        Rebuild();
    }

    public void SetLayer(TimelineOverlayLayer layer, IReadOnlyList<TimelineOverlayItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);

        if (items.Count == 0)
        {
            _layers.Remove(layer);
        }
        else
        {
            _layers[layer] = [.. items];
        }

        Rebuild();
    }

    private void TimelineOverlayView_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        Rebuild();
    }

    private void Rebuild()
    {
        MarkerCanvas.Children.Clear();

        if (_duration <= TimeSpan.Zero || ActualWidth <= 0.0 || ActualHeight <= 0.0)
        {
            return;
        }

        double durationSeconds = _duration.TotalSeconds;
        double markerCenterY = (ActualHeight / 2.0) + MarkerOffset;
        int layerIndex = 0;
        foreach (TimelineOverlayLayer layer in sLayerOrder)
        {
            if (!_layers.TryGetValue(layer, out TimelineOverlayItem[]? items))
            {
                continue;
            }

            Color color = GetLayerColor(layer);
            foreach (TimelineOverlayItem item in items)
            {
                if (item.Start < TimeSpan.Zero || item.Start > _duration)
                {
                    continue;
                }

                if (item.End is { } end)
                {
                    AddRange(item, end, color, markerCenterY, durationSeconds, layerIndex);
                }
                else
                {
                    AddPoint(item, color, markerCenterY, durationSeconds, layerIndex);
                }
            }

            layerIndex++;
        }
    }

    private static Color GetLayerColor(TimelineOverlayLayer layer)
    {
        return layer switch
        {
            TimelineOverlayLayer.Chapter => sChapterColor,
            _ => Color.FromArgb(255, 255, 255, 255),
        };
    }

    private void AddPoint(TimelineOverlayItem item, Color color, double markerCenterY, double durationSeconds, int layerIndex)
    {
        double centerX = item.Start.TotalSeconds / durationSeconds * ActualWidth;
        double left = Math.Clamp(centerX - (PointSize / 2.0), 0.0, Math.Max(ActualWidth - PointSize, 0.0));
        double top = Math.Clamp(markerCenterY - (PointSize / 2.0), 0.0, Math.Max(ActualHeight - PointSize, 0.0));

        Ellipse marker = new()
        {
            Width = PointSize,
            Height = PointSize,
            Fill = new SolidColorBrush(color),
            IsHitTestVisible = false,
        };

        Canvas.SetLeft(marker, left);
        Canvas.SetTop(marker, top);
        Canvas.SetZIndex(marker, layerIndex);
        MarkerCanvas.Children.Add(marker);
    }

    private void AddRange(TimelineOverlayItem item, TimeSpan end, Color color, double markerCenterY, double durationSeconds, int layerIndex)
    {
        if (end <= item.Start)
        {
            return;
        }

        double startX = item.Start.TotalSeconds / durationSeconds * ActualWidth;
        double endX = Math.Min(end.TotalSeconds, _duration.TotalSeconds) / durationSeconds * ActualWidth;
        double width = endX - startX;
        if (width <= 0.0)
        {
            return;
        }

        double top = Math.Clamp(markerCenterY - (RangeHeight / 2.0), 0.0, Math.Max(ActualHeight - RangeHeight, 0.0));

        Rectangle marker = new()
        {
            Width = width,
            Height = RangeHeight,
            RadiusX = RangeHeight / 2.0,
            RadiusY = RangeHeight / 2.0,
            Fill = new SolidColorBrush(color),
            IsHitTestVisible = false,
        };

        Canvas.SetLeft(marker, startX);
        Canvas.SetTop(marker, top);
        Canvas.SetZIndex(marker, layerIndex);
        MarkerCanvas.Children.Add(marker);
    }
}
