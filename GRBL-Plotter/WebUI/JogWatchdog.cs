/*  WebView2 surekli jog bekcisi (Jog Watchdog) — CLAUDE.md zorunlu guvenlik kurali.
 *
 *  Web arayuzunde pointerup / keyup olayinin kacma ihtimaline karsi (pencere odagi
 *  kaybi, fare disari cikisi, JS takilmasi) C# tarafinda bagimsiz bir zamanlayici
 *  calisir. Belirlenen sure (varsayilan 350 ms) icinde kalp atisi (Heartbeat)
 *  gelmezse otomatik olarak GRBL Jog Cancel (0x85) gonderir.
 */

using System;
using System.Threading;

namespace GrblPlotter.WebUI
{
    internal sealed class JogWatchdog : IDisposable
    {
        private readonly object sync = new object();
        private readonly Action onCancelJog;
        private readonly Func<long> clockMs;
        private readonly Timer timer;
        private readonly int timeoutMs;

        private bool armed;
        private long lastHeartbeatMs;
        private bool disposed;

        public JogWatchdog(
            Action cancelJogCallback,
            int watchdogTimeoutMs = 350,
            Func<long> monotonicClockMs = null,
            bool enableBackgroundTimer = true)
        {
            onCancelJog = cancelJogCallback ?? throw new ArgumentNullException(nameof(cancelJogCallback));
            timeoutMs = Math.Max(80, watchdogTimeoutMs);
            clockMs = monotonicClockMs ?? (() => Environment.TickCount & int.MaxValue);

            if (enableBackgroundTimer)
            {
                int checkInterval = Math.Max(40, timeoutMs / 3);
                timer = new Timer(_ => CheckExpired(), null, Timeout.Infinite, Timeout.Infinite);
                this.checkIntervalMs = checkInterval;
            }
        }

        private readonly int checkIntervalMs;

        public bool IsArmed
        {
            get { lock (sync) { return armed; } }
        }

        public int TimeoutMs => timeoutMs;

        public void ArmOrRefresh()
        {
            lock (sync)
            {
                if (disposed) return;
                armed = true;
                lastHeartbeatMs = clockMs();
                timer?.Change(checkIntervalMs, checkIntervalMs);
            }
        }

        public void Disarm(bool sendCancel)
        {
            bool shouldCancel = false;
            lock (sync)
            {
                if (armed)
                {
                    armed = false;
                    timer?.Change(Timeout.Infinite, Timeout.Infinite);
                    shouldCancel = sendCancel;
                }
                else if (sendCancel)
                {
                    shouldCancel = true;
                }
            }

            if (shouldCancel)
                onCancelJog();
        }

        /// <summary>Zamanlayici veya birim testi tarafindan cagrilir; suresi dolduysa 0x85 tetikler.</summary>
        public bool CheckExpired()
        {
            bool expired = false;
            lock (sync)
            {
                if (!armed || disposed) return false;
                long elapsed = clockMs() - lastHeartbeatMs;
                if (elapsed >= timeoutMs)
                {
                    armed = false;
                    timer?.Change(Timeout.Infinite, Timeout.Infinite);
                    expired = true;
                }
            }

            if (expired)
                onCancelJog();

            return expired;
        }

        public void Dispose()
        {
            lock (sync)
            {
                if (disposed) return;
                disposed = true;
                armed = false;
            }
            timer?.Dispose();
        }
    }
}
