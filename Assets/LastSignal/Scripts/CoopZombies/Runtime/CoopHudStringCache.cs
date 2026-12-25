using System.Globalization;
using System.Text;
using TMPro;

namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Zero-allocation (0 B/frame) dirty-checked TMP_Text formatting cache for Co-op Zombies HUD.
    /// Uses a pre-allocated StringBuilder and manual invariant ASCII digit formatting with
    /// TMP_Text.SetText(StringBuilder) / SetCharArray so steady-state HUD updates allocate zero heap memory.
    /// </summary>
    public sealed class CoopHudStringCache
    {
        private readonly StringBuilder _sb = new(64);
        private readonly char[] _digitScratch = new char[16];

        /// <summary>
        /// Updates target with an integer value only when it differs from cached.
        /// </summary>
        public void SetIntDirty(TMP_Text target, ref int cached, int value)
        {
            if (target == null || cached == value)
                return;

            cached = value;
            _sb.Clear();
            AppendIntInvariant(_sb, value);
            target.SetText(_sb);
        }

        /// <summary>
        /// Updates target with a static prefix followed by an integer value when dirty.
        /// </summary>
        public void SetPrefixedIntDirty(TMP_Text target, ref int cached, string prefix, int value)
        {
            if (target == null || cached == value)
                return;

            cached = value;
            _sb.Clear();
            if (!string.IsNullOrEmpty(prefix))
                _sb.Append(prefix);
            AppendIntInvariant(_sb, value);
            target.SetText(_sb);
        }

        /// <summary>
        /// Updates target with "WAVE {wave}" only when wave changes.
        /// </summary>
        public void SetWaveDirty(TMP_Text target, ref int cachedWave, int wave)
        {
            SetPrefixedIntDirty(target, ref cachedWave, "WAVE ", wave);
        }

        /// <summary>
        /// Updates target with "{a}{separator}{b}" (e.g. "30 / 120" ammo) only when either value changes.
        /// </summary>
        public void SetRatioDirty(
            TMP_Text target,
            ref int cachedA,
            ref int cachedB,
            int a,
            int b,
            string prefix = null,
            string separator = " / ",
            string suffix = null)
        {
            if (target == null || (cachedA == a && cachedB == b))
                return;

            cachedA = a;
            cachedB = b;
            _sb.Clear();
            if (!string.IsNullOrEmpty(prefix))
                _sb.Append(prefix);
            AppendIntInvariant(_sb, a);
            if (!string.IsNullOrEmpty(separator))
                _sb.Append(separator);
            AppendIntInvariant(_sb, b);
            if (!string.IsNullOrEmpty(suffix))
                _sb.Append(suffix);
            target.SetText(_sb);
        }

        /// <summary>
        /// Updates target with ammo display "{mag} / {reserve}" only when dirty.
        /// </summary>
        public void SetAmmoDirty(TMP_Text target, ref int cachedMag, ref int cachedReserve, int mag, int reserve)
        {
            SetRatioDirty(target, ref cachedMag, ref cachedReserve, mag, reserve, null, " / ", null);
        }

        /// <summary>
        /// Updates target with latency display "{pingMs} ms" only when dirty.
        /// </summary>
        public void SetPingDirty(TMP_Text target, ref int cachedPingMs, int pingMs)
        {
            int clamped = pingMs < 0 ? 0 : pingMs;
            if (target == null || cachedPingMs == clamped)
                return;

            cachedPingMs = clamped;
            _sb.Clear();
            AppendIntInvariant(_sb, clamped);
            _sb.Append(" ms");
            target.SetText(_sb);
        }

        /// <summary>
        /// Updates target with a tenths-of-second timer ("00.0s") only when the rounded tenths value changes.
        /// </summary>
        public void SetTimerTenthsDirty(TMP_Text target, ref int cachedTenths, float seconds, string prefix = null)
        {
            int tenths = SecondsToCeilTenths(seconds);
            if (target == null || cachedTenths == tenths)
                return;

            cachedTenths = tenths;
            _sb.Clear();
            if (!string.IsNullOrEmpty(prefix))
                _sb.Append(prefix);
            AppendTimerTenthsInvariant(_sb, tenths);
            target.SetText(_sb);
        }

        /// <summary>
        /// Updates target with a MM:SS clock string only when whole seconds change.
        /// </summary>
        public void SetClockDirty(TMP_Text target, ref int cachedSeconds, float seconds, string prefix = null)
        {
            int totalSeconds = SecondsToCeilInt(seconds);
            if (target == null || cachedSeconds == totalSeconds)
                return;

            cachedSeconds = totalSeconds;
            int mins = totalSeconds / 60;
            int remSec = totalSeconds % 60;
            _sb.Clear();
            if (!string.IsNullOrEmpty(prefix))
                _sb.Append(prefix);
            if (mins < 10)
                _sb.Append('0');
            AppendIntInvariant(_sb, mins);
            _sb.Append(':');
            if (remSec < 10)
                _sb.Append('0');
            AppendIntInvariant(_sb, remSec);
            target.SetText(_sb);
        }

        /// <summary>
        /// Updates target with an integer percentage ("{prefix}{pct}%") only when dirty.
        /// </summary>
        public void SetPercentDirty(TMP_Text target, ref int cachedPercent, int percent, string prefix = null)
        {
            int clamped = percent < 0 ? 0 : (percent > 100 ? 100 : percent);
            if (target == null || cachedPercent == clamped)
                return;

            cachedPercent = clamped;
            _sb.Clear();
            if (!string.IsNullOrEmpty(prefix))
                _sb.Append(prefix);
            AppendIntInvariant(_sb, clamped);
            _sb.Append('%');
            target.SetText(_sb);
        }

        /// <summary>
        /// Updates target with a fixed 2-decimal invariant value (e.g. wire rate KB/s) only when hundredths change.
        /// </summary>
        public void SetFixedTwoDecimalsDirty(
            TMP_Text target,
            ref int cachedHundredths,
            double value,
            string prefix = null,
            string suffix = null)
        {
            int hundredths = (int)(value * 100.0 + (value >= 0.0 ? 0.5 : -0.5));
            if (target == null || cachedHundredths == hundredths)
                return;

            cachedHundredths = hundredths;
            _sb.Clear();
            if (!string.IsNullOrEmpty(prefix))
                _sb.Append(prefix);
            AppendFixedTwoDecimalsInvariant(_sb, hundredths);
            if (!string.IsNullOrEmpty(suffix))
                _sb.Append(suffix);
            target.SetText(_sb);
        }

        /// <summary>
        /// Updates target with a static string reference only when reference or ordinal content changes.
        /// </summary>
        public void SetStaticTextDirty(TMP_Text target, ref string cachedText, string text)
        {
            string safe = text ?? string.Empty;
            if (target == null || string.Equals(cachedText, safe, System.StringComparison.Ordinal))
                return;

            cachedText = safe;
            target.SetText(safe);
        }

        /// <summary>
        /// Writes the internal StringBuilder directly into target. Useful for composite zero-alloc rows.
        /// </summary>
        public StringBuilder BeginBuild()
        {
            _sb.Clear();
            return _sb;
        }

        public void CommitBuild(TMP_Text target)
        {
            if (target != null)
                target.SetText(_sb);
        }

        /// <summary>
        /// Appends a signed 32-bit integer in CultureInfo.InvariantCulture ASCII format with zero allocation.
        /// </summary>
        public void AppendIntInvariant(StringBuilder sb, int value)
        {
            if (value == 0)
            {
                sb.Append('0');
                return;
            }

            long v = value;
            if (v < 0)
            {
                sb.Append(CultureInfo.InvariantCulture.NumberFormat.NegativeSign);
                v = -v;
            }

            int idx = 0;
            while (v > 0 && idx < _digitScratch.Length)
            {
                _digitScratch[idx++] = (char)('0' + (v % 10));
                v /= 10;
            }

            for (int i = idx - 1; i >= 0; i--)
                sb.Append(_digitScratch[i]);
        }

        /// <summary>
        /// Appends a long integer in invariant ASCII format with zero allocation.
        /// </summary>
        public void AppendLongInvariant(StringBuilder sb, long value)
        {
            if (value == 0)
            {
                sb.Append('0');
                return;
            }

            bool neg = value < 0;
            ulong v = neg ? (ulong)(-(value + 1)) + 1UL : (ulong)value;
            if (neg)
                sb.Append('-');

            int idx = 0;
            while (v > 0 && idx < _digitScratch.Length)
            {
                _digitScratch[idx++] = (char)('0' + (v % 10UL));
                v /= 10UL;
            }

            for (int i = idx - 1; i >= 0; i--)
                sb.Append(_digitScratch[i]);
        }

        /// <summary>
        /// Appends tenths-of-seconds as invariant "00.0s" (zero heap allocation).
        /// </summary>
        public void AppendTimerTenthsInvariant(StringBuilder sb, int tenths)
        {
            int clamped = tenths < 0 ? 0 : tenths;
            int whole = clamped / 10;
            int frac = clamped % 10;
            if (whole < 10)
                sb.Append('0');
            AppendIntInvariant(sb, whole);
            sb.Append('.');
            sb.Append((char)('0' + frac));
            sb.Append('s');
        }

        /// <summary>
        /// Appends a fixed 2-decimal integer hundredths value (e.g. 1234 -> "12.34") with zero allocation.
        /// </summary>
        public void AppendFixedTwoDecimalsInvariant(StringBuilder sb, int hundredths)
        {
            int v = hundredths;
            if (v < 0)
            {
                sb.Append('-');
                v = -v;
            }
            AppendIntInvariant(sb, v / 100);
            sb.Append('.');
            int rem = v % 100;
            sb.Append((char)('0' + (rem / 10)));
            sb.Append((char)('0' + (rem % 10)));
        }

        private static int SecondsToCeilTenths(float seconds)
        {
            if (seconds <= 0f || float.IsNaN(seconds) || float.IsInfinity(seconds))
                return 0;
            float scaled = seconds * 10f;
            int truncated = (int)scaled;
            return scaled > truncated ? truncated + 1 : truncated;
        }

        private static int SecondsToCeilInt(float seconds)
        {
            if (seconds <= 0f || float.IsNaN(seconds) || float.IsInfinity(seconds))
                return 0;
            int truncated = (int)seconds;
            return seconds > truncated ? truncated + 1 : truncated;
        }
    }
}
