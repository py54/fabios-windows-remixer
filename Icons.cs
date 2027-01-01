using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;

namespace Remixer
{
    // One icon set for the whole app: same 24 px grid, same rounded line.
    public static class Glyph
    {
        static readonly Dictionary<string, string> Lines = new Dictionary<string, string> {
            { "min", "M6,12 H18" }, { "close", "M7,7 L17,17 M17,7 L7,17" },
            { "max", "M9.5,5.5 H17 A1.5,1.5 0 0 1 18.5,7 V14.5 M7,9 H13.5 A1.5,1.5 0 0 1 15,10.5 V17 A1.5,1.5 0 0 1 13.5,18.5 H7 A1.5,1.5 0 0 1 5.5,17 V10.5 A1.5,1.5 0 0 1 7,9 Z" },
            { "one", "M7,5.5 H17 A1.5,1.5 0 0 1 18.5,7 V17 A1.5,1.5 0 0 1 17,18.5 H7 A1.5,1.5 0 0 1 5.5,17 V7 A1.5,1.5 0 0 1 7,5.5 Z" },
            { "bolt", "M13,3 L5,14 H11 L10,21 L19,10 H13 Z" }, { "power", "M12,3 V12 M7,6 A8,8 0 1 0 17,6" },
            { "game", "M7,7 H17 A5,5 0 0 1 17,17.5 C15,17.5 14.5,15 13,15 H11 C9.5,15 9,17.5 7,17.5 A5,5 0 0 1 7,7 Z M8,10 V13 M6.5,11.5 H9.5 M15,12.5 H15.1 M17,10.5 H17.1" },
            { "desktop", "M4.5,5 H19.5 A1.5,1.5 0 0 1 21,6.5 V14.5 A1.5,1.5 0 0 1 19.5,16 H4.5 A1.5,1.5 0 0 1 3,14.5 V6.5 A1.5,1.5 0 0 1 4.5,5 Z M9,20 H15 M12,16 V20" },
            { "style", "M12,3 A9,9 0 1 0 12,21 C13.7,21 13.6,19.2 13,18 C12.3,16.5 13.5,15 15,15 H18 A3,3 0 0 0 21,12 A9,9 0 0 0 12,3 Z M7.5,11.5 H7.6 M10.5,7.5 H10.6 M15.5,8.5 H15.6" },
            { "sliders", "M4,7.5 H12.5 M17.5,7.5 H20 M4,16.5 H6.5 M11.5,16.5 H20 M15,5 A2.5,2.5 0 1 1 15,10 A2.5,2.5 0 1 1 15,5 Z M9,14 A2.5,2.5 0 1 1 9,19 A2.5,2.5 0 1 1 9,14 Z" },
            { "undo", "M8,5 L4,9 L8,13 M4,9 H14 A5.5,5.5 0 0 1 14,20 H9" }, { "trash", "M4,6.5 H20 M9,6.5 V4 H15 V6.5 M6,6.5 L7,20 H17 L18,6.5 M10,10.5 V16 M14,10.5 V16" },
            { "wifi", "M3,9.5 A13,13 0 0 1 21,9.5 M6,13 A9,9 0 0 1 18,13 M9,16.3 A4.6,4.6 0 0 1 15,16.3 M12,19.5 H12.1" }, { "bluetooth", "M7,8 L17,16 L12,20.5 V3.5 L17,8 L7,16" },
            { "moon", "M20,14 A8.5,8.5 0 1 1 10,4 A7,7 0 0 0 20,14 Z" }, { "crop", "M7,3 V17 H21 M3,7 H17 V21" }, { "lock", "M7.5,11 H16.5 A1.5,1.5 0 0 1 18,12.5 V18.5 A1.5,1.5 0 0 1 16.5,20 H7.5 A1.5,1.5 0 0 1 6,18.5 V12.5 A1.5,1.5 0 0 1 7.5,11 Z M8.5,11 V7.5 A3.5,3.5 0 0 1 15.5,7.5 V11" },
            { "sound", "M4,9.5 V14.5 H7.5 L12,18.5 V5.5 L7.5,9.5 Z M15.5,9 A4,4 0 0 1 15.5,15 M18,6.5 A7.5,7.5 0 0 1 18,17.5" },
            { "bell", "M6,16.5 V11 A6,6 0 0 1 18,11 V16.5 L19.5,18 H4.5 Z M10,21 H14" }, { "person", "M12,4 A4,4 0 1 1 12,12 A4,4 0 1 1 12,4 Z M4.5,20.5 A7.5,6 0 0 1 19.5,20.5" }, { "clock", "M12,3.5 A8.5,8.5 0 1 1 12,20.5 A8.5,8.5 0 1 1 12,3.5 Z M12,7.5 V12 L15,14" }, { "mouse", "M12,3 A6,6 0 0 1 18,9 V15 A6,6 0 0 1 6,15 V9 A6,6 0 0 1 12,3 Z M12,7 V10.5" }, { "mic", "M12,3 A3,3 0 0 1 15,6 V11 A3,3 0 0 1 9,11 V6 A3,3 0 0 1 12,3 Z M6,11 A6,6 0 0 0 18,11 M12,17 V20.5 M9,20.5 H15" }, { "keys", "M3,7 H21 V17 H3 Z M7,10.5 H7.1 M10.5,10.5 H10.6 M14,10.5 H14.1 M17.5,10.5 H17.6 M8,14 H16" },
            { "sun", "M12,8 A4,4 0 1 1 12,16 A4,4 0 1 1 12,8 Z M12,3 V4.5 M12,19.5 V21 M3,12 H4.5 M19.5,12 H21 M5.6,5.6 L6.7,6.7 M17.3,17.3 L18.4,18.4 M18.4,5.6 L17.3,6.7 M6.7,17.3 L5.6,18.4" },
            { "search", "M10.5,4 A6.5,6.5 0 1 1 10.5,17 A6.5,6.5 0 1 1 10.5,4 Z M15.5,15.5 L20,20" }, { "back", "M15,5 L8,12 L15,19" }, { "next", "M9,5 L16,12 L9,19" }, { "up", "M12,19 V5 M6,11 L12,5 L18,11" }, { "plus", "M12,5 V19 M5,12 H19" },
            { "grid", "M5,5 H10 V10 H5 Z M14,5 H19 V10 H14 Z M5,14 H10 V19 H5 Z M14,14 H19 V19 H14 Z" }, { "rows", "M4,6.5 H20 M4,12 H20 M4,17.5 H20" }, { "pc", "M6,5 H18 V15 H6 Z M3,19 H21" }, { "folder", "M3.5,6 H9.5 L11.5,8.5 H20.5 V18.5 H3.5 Z" },
            { "cloud", "M7.5,18.5 H17 A4,4 0 0 0 17.5,10.5 A5.5,5.5 0 0 0 7,9.5 A4.5,4.5 0 0 0 7.5,18.5 Z" }, { "home", "M4,11 L12,4 L20,11 V20 H14.5 V14.5 H9.5 V20 H4 Z" }, { "download", "M12,4 V15 M7.5,11 L12,15.5 L16.5,11 M5,20 H19" }, { "doc", "M6,3 H14 L18,7 V21 H6 Z M14,3 V7 H18" },
            { "picture", "M4,5 H20 V19 H4 Z M4,16 L9,11 L13,15 L16,12.5 L20,16 M15.5,8.5 H15.6" }, { "music", "M9,17.5 V6 L19,4 V15.5 M9,17.5 A2.5,2.5 0 1 1 4,17.5 A2.5,2.5 0 1 1 9,17.5 M19,15.5 A2.5,2.5 0 1 1 14,15.5 A2.5,2.5 0 1 1 19,15.5" },
            { "video", "M3,6 H15 V18 H3 Z M15,10.5 L21,7 V17 L15,13.5" }, { "drive", "M4,5 H20 V19 H4 Z M4,14 H20 M16.5,16.5 H16.6" } };

        // With no colour given, the icon follows the text colour of the button it sits in.
        public static FrameworkElement Of(string name, double size, Brush b = null, double line = 1.8)
        {
            var p = new Path { Data = Geometry.Parse(Lines[name]), StrokeThickness = line, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round, Width = 24, Height = 24 };
            if (b != null) p.Stroke = b; else p.SetBinding(Shape.StrokeProperty, new Binding("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Control), 1) });
            return new Viewbox { Child = p, Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        }
        public static FrameworkElement Tile(string name, string colour)
        {
            return new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(7), Background = Ui.Pick(colour, colour), Child = Of(name, 17, Brushes.White, 2), Margin = new Thickness(0, 0, 11, 0) };
        }
        public static StackPanel Row(FrameworkElement icon, string text)
        {
            var s = new StackPanel { Orientation = Orientation.Horizontal }; s.Children.Add(icon); s.Children.Add(new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 140 }); return s;
        }
    }

    // Four panes that ripple one after another.
    public class WinLogo : Grid
    {
        readonly ScaleTransform[] panes = new ScaleTransform[4]; readonly RotateTransform turn = new RotateTransform();
        public WinLogo(double size, Brush fill)
        {
            Width = Height = size; RenderTransform = turn; RenderTransformOrigin = new Point(0.5, 0.5); double pane = size * 0.41;
            for (int i = 0; i < 4; i++) Children.Add(new Rectangle { Width = pane, Height = pane, RadiusX = size * 0.07, RadiusY = size * 0.07, Fill = fill, HorizontalAlignment = i % 2 == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right, VerticalAlignment = i < 2 ? VerticalAlignment.Top : VerticalAlignment.Bottom, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = panes[i] = new ScaleTransform() });
        }
        public void Play(bool spin)
        {
            var order = new[] { 0, 1, 3, 2 };
            for (int n = 0; n < 4; n++)
            {
                var a = new DoubleAnimationUsingKeyFrames { BeginTime = TimeSpan.FromMilliseconds(n * 55) };
                a.KeyFrames.Add(new EasingDoubleKeyFrame(0.55, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(110)), new CubicEase { EasingMode = EasingMode.EaseOut }));
                a.KeyFrames.Add(new EasingDoubleKeyFrame(1, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(400)), new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.7 }));
                panes[order[n]].BeginAnimation(ScaleTransform.ScaleXProperty, a); panes[order[n]].BeginAnimation(ScaleTransform.ScaleYProperty, a);
            }
            if (spin) turn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 90, TimeSpan.FromMilliseconds(420)) { EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.4 } });
        }
    }
}
