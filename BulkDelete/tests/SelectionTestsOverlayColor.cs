using System;

namespace BulkDelete
{
    internal static partial class Program
    {
        private static void TestSelectionFillColor()
        {
            Rgb24 ground = ColorLibrary.ResolveRgb(null, ColorLibrary.DefaultMarqueeGroundFill);
            Rgb24 underground = ColorLibrary.ResolveRgb(null, ColorLibrary.DefaultMarqueeUndergroundFill);
            const float configuredAlpha = 0.12f;
            const double periodSeconds = 12;
            var first = ColorLibrary.SampleMarqueeFill(0, ground, configuredAlpha);
            var acrossWrap = ColorLibrary.SampleMarqueeFill(periodSeconds, ground, configuredAlpha);
            AssertEqual(first, acrossWrap, "The fill returns to the same color after a 12-second cycle");

            var previous = first;
            float maxFrameChange = 0f;
            double darkest = 1;
            double lightest = 0;
            bool staysTranslucent = true;
            for (int frame = 0; frame <= periodSeconds * 60; frame++)
            {
                var next = ColorLibrary.SampleMarqueeFill(frame / 60.0, ground, configuredAlpha);
                var alternateLayer = ColorLibrary.SampleMarqueeFill(frame / 60.0, underground, configuredAlpha);
                staysTranslucent &= next.Alpha == configuredAlpha && alternateLayer.Alpha == configuredAlpha;
                maxFrameChange = Math.Max(maxFrameChange, Math.Abs(next.Red - previous.Red));
                maxFrameChange = Math.Max(maxFrameChange, Math.Abs(next.Green - previous.Green));
                maxFrameChange = Math.Max(maxFrameChange, Math.Abs(next.Blue - previous.Blue));
                double luminance = 0.2126 * SrgbToLinear(next.Red) + 0.7152 * SrgbToLinear(next.Green)
                    + 0.0722 * SrgbToLinear(next.Blue);
                darkest = Math.Min(darkest, luminance);
                lightest = Math.Max(lightest, luminance);
                previous = next;
            }

            AssertTrue(staysTranslucent, "The fill keeps the configured alpha throughout the color cycle on both layers");
            AssertTrue(maxFrameChange < 0.005f, "The color moves smoothly from frame to frame including the cycle wrap");
            AssertTrue(lightest - darkest < 0.05, "The muted hues stay close in luminance");

            var green = ColorLibrary.SampleMarqueeFill(4, ground, configuredAlpha);
            var blue = ColorLibrary.SampleMarqueeFill(8, ground, configuredAlpha);
            AssertTrue(first.Red > first.Green && green.Green > green.Red && blue.Blue > blue.Red,
                "The fill moves through warm, green, and cool hues");
            AssertTrue(ColorLibrary.SampleMarqueeFill(8, underground, configuredAlpha).Blue > blue.Blue,
                "The configured layer tint is still visible in the color cycle");
            AssertEqual(0f, ColorLibrary.SampleMarqueeFill(2, ground, 0f).Alpha, "Zero alpha hides the fill");
            AssertEqual(0.28f, ColorLibrary.SampleMarqueeFill(2, ground, 1f).Alpha,
                "Even maximum opacity leaves the terrain visible");
            AssertEqual(ColorLibrary.DefaultAlphaMarqueeFill,
                ColorLibrary.SampleMarqueeFill(2, ground, float.NaN).Alpha, "Invalid alpha uses the existing default");
        }

        private static double SrgbToLinear(float channel) =>
            channel <= 0.04045f ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
    }
}
