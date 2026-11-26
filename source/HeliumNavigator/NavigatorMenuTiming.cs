using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Windows.Media;

namespace HeliumNavigator
{
    // Opt-in probe for the portable test host. The first rendering callback is a
    // WPF frame opportunity, not proof that the popup reached the screen.
    internal sealed class NavigatorMenuTiming
    {
        internal enum Phase { Target, Metadata, NativeActions, ExtensionActions, Icons }

        private readonly Action<string> write;
        private readonly long[] ticks = new long[5];
        private long start, prepared, opened;
        private int sample;

        internal NavigatorMenuTiming(Action<string> write) { this.write = write; }

        internal static bool Requested() => string.Equals(
            Environment.GetEnvironmentVariable("HELIUM_NAVIGATOR_MENU_TIMING"), "1", StringComparison.Ordinal);

        internal void Begin()
        {
            Cancel();
            Array.Clear(ticks, 0, ticks.Length);
            start = Stopwatch.GetTimestamp();
        }

        internal static Scope Measure(NavigatorMenuTiming timing, Phase phase) => new Scope(timing, phase);

        internal static IEnumerable<T> ReadMetadata<T>(IEnumerable<T> source, NavigatorMenuTiming timing) =>
            timing == null ? source : ObserveEnumeration(source, timing, Phase.Metadata);

        internal static IEnumerable<T> ObserveEnumeration<T>(IEnumerable<T> source, NavigatorMenuTiming timing, Phase phase)
        {
            IEnumerator<T> cursor;
            using (Measure(timing, phase)) cursor = source.GetEnumerator();
            using (cursor) {
                while (true) {
                    T current;
                    using (Measure(timing, phase)) {
                        if (!cursor.MoveNext()) yield break;
                        current = cursor.Current;
                    }
                    yield return current;
                }
            }
        }

        internal void Prepared() => prepared = Stopwatch.GetTimestamp();

        internal void Opened()
        {
            if (start == 0 || prepared == 0) return;
            opened = Stopwatch.GetTimestamp();
            CompositionTarget.Rendering += Render;
        }

        internal void Cancel()
        {
            if (opened != 0) CompositionTarget.Rendering -= Render;
            start = prepared = opened = 0;
        }

        private void Render(object sender, EventArgs args)
        {
            var frame = Stopwatch.GetTimestamp();
            var remainder = prepared - start;
            foreach (var elapsed in ticks) remainder -= elapsed;
            var message = string.Format(CultureInfo.InvariantCulture,
                "Helium Navigator menu sample={0} targetMs={1:F3} metadataMs={2:F3} nativeActionsMs={3:F3} extensionActionsMs={4:F3} iconsMs={5:F3} constructionAndUpdatesMs={6:F3} handlerMs={7:F3} wpfOpenMs={8:F3} openedToFrameMs={9:F3} routedToFrameMs={10:F3}",
                ++sample, Ms(ticks[0]), Ms(ticks[1]), Ms(ticks[2]), Ms(ticks[3]), Ms(ticks[4]), Ms(remainder),
                Ms(prepared - start), Ms(opened - prepared), Ms(frame - opened), Ms(frame - start));
            Cancel();
            try { write(message); }
            catch { /* Development logging must not interrupt WPF rendering. */ }
        }

        private static double Ms(long elapsed) => elapsed * 1000.0 / Stopwatch.Frequency;

        internal struct Scope : IDisposable
        {
            private readonly NavigatorMenuTiming timing;
            private readonly Phase phase;
            private readonly long start;

            internal Scope(NavigatorMenuTiming timing, Phase phase)
            {
                this.timing = timing;
                this.phase = phase;
                start = timing == null ? 0 : Stopwatch.GetTimestamp();
            }

            public void Dispose()
            {
                if (timing != null) timing.ticks[(int)phase] += Stopwatch.GetTimestamp() - start;
            }
        }
    }
}
