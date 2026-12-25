using System.Collections.Generic;
using System.Text;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using TMPro;
using UnityEngine;

namespace LastSignal.CoopZombies.PlayModeTests
{
    [TestFixture]
    public sealed class CoopHudZeroAllocPlayModeTests
    {
        private readonly List<Object> _createdObjects = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                    Object.DestroyImmediate(_createdObjects[i]);
            }
            _createdObjects.Clear();
        }

        private TextMeshProUGUI CreateTmp(string name)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
            _createdObjects.Add(go);
            return go.GetComponent<TextMeshProUGUI>();
        }

        [Test]
        public void StringCache_SetIntDirty_FormatsInvariantAndSkipsUnchanged()
        {
            var cache = new CoopHudStringCache();
            TextMeshProUGUI tmp = CreateTmp("IntText");
            int cached = int.MinValue;

            cache.SetIntDirty(tmp, ref cached, 0);
            Assert.That(cached, Is.EqualTo(0));

            cache.SetIntDirty(tmp, ref cached, 1250);
            Assert.That(cached, Is.EqualTo(1250));

            // Warmup & verify zero allocation on repeated unchanged calls
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
                cache.SetIntDirty(tmp, ref cached, 1250);
            long after = System.GC.GetAllocatedBytesForCurrentThread();
            Assert.That(after - before, Is.EqualTo(0L));
        }

        [Test]
        public void StringCache_Helpers_FormatAmmoWavePingAndTimerZeroAlloc()
        {
            var cache = new CoopHudStringCache();
            var sb = new StringBuilder(64);

            sb.Clear();
            cache.AppendIntInvariant(sb, -42);
            Assert.That(sb.ToString(), Is.EqualTo("-42"));

            sb.Clear();
            cache.AppendTimerTenthsInvariant(sb, 83);
            Assert.That(sb.ToString(), Is.EqualTo("08.3s"));

            sb.Clear();
            cache.AppendFixedTwoDecimalsInvariant(sb, 1234);
            Assert.That(sb.ToString(), Is.EqualTo("12.34"));

            TextMeshProUGUI ammoTmp = CreateTmp("Ammo");
            TextMeshProUGUI waveTmp = CreateTmp("Wave");
            TextMeshProUGUI pingTmp = CreateTmp("Ping");
            TextMeshProUGUI timerTmp = CreateTmp("Timer");

            int cMag = int.MinValue, cRes = int.MinValue, cWave = int.MinValue, cPing = int.MinValue, cTenths = int.MinValue;
            cache.SetAmmoDirty(ammoTmp, ref cMag, ref cRes, 30, 120);
            cache.SetWaveDirty(waveTmp, ref cWave, 7);
            cache.SetPingDirty(pingTmp, ref cPing, 35);
            cache.SetTimerTenthsDirty(timerTmp, ref cTenths, 12.4f);

            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 500; i++)
            {
                cache.SetAmmoDirty(ammoTmp, ref cMag, ref cRes, 30, 120);
                cache.SetWaveDirty(waveTmp, ref cWave, 7);
                cache.SetPingDirty(pingTmp, ref cPing, 35);
                cache.SetTimerTenthsDirty(timerTmp, ref cTenths, 12.4f);
            }
            long after = System.GC.GetAllocatedBytesForCurrentThread();
            Assert.That(after - before, Is.EqualTo(0L));
        }

        [Test]
        public void CoopZombiesHud_InitializesAllFiveProductionSections_AndTicksZeroAlloc()
        {
            var go = new GameObject("S034_TestHudRoot");
            _createdObjects.Add(go);

            var hud = go.AddComponent<CoopZombiesHud>();
            hud.ConfigureReferences(null, null, null);

            Assert.That(hud.IsUguiInitialized, Is.True);
            Assert.That(hud.HudCanvas, Is.Not.Null);
            Assert.That(hud.HudCanvas.renderMode, Is.EqualTo(RenderMode.ScreenSpaceOverlay));
            Assert.That(hud.SquadCardCount, Is.EqualTo(3));
            Assert.That(hud.PerkBadgeCount, Is.EqualTo(BalanceCatalog.ExpandedMaxPerkSlots));
            Assert.That(hud.PowerUpBadgeCount, Is.EqualTo(3));
            Assert.That(hud.ReloadStageBarCount, Is.EqualTo(5));
            Assert.That(hud.ScoreboardOverlay, Is.Not.Null);
            Assert.That(hud.ScoreboardOverlay.PlayerRowCount, Is.EqualTo(4));

            // Warmup ticks
            for (int i = 0; i < 10; i++)
                hud.TickHud();

            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
                hud.TickHud();
            long after = System.GC.GetAllocatedBytesForCurrentThread();
            Assert.That(after - before, Is.EqualTo(0L));
        }

        [Test]
        public void CoopScoreboardOverlay_TogglesAndDisplaysLedgerStatsZeroAlloc()
        {
            var go = new GameObject("S034_ScoreboardTest");
            _createdObjects.Add(go);

            var canvasGo = new GameObject("Canvas", typeof(RectTransform), typeof(Canvas));
            _createdObjects.Add(canvasGo);
            var canvas = canvasGo.GetComponent<Canvas>();

            var overlay = go.AddComponent<CoopScoreboardOverlay>();
            overlay.Initialize(canvas, new CoopHudStringCache());
            Assert.That(overlay.IsInitialized, Is.True);
            Assert.That(overlay.IsVisible, Is.False);

            overlay.SetVisible(true);
            Assert.That(overlay.IsVisible, Is.True);

            var escrow = new CoopEconomyEscrow(BalanceCatalog.CreateDefaultV2());
            PlayerMatchLedger ledger = escrow.RegisterPlayer(new MatchPlayerId(1), 750);
            ledger.RecordKill(true);
            ledger.RecordKill(false);
            ledger.RecordRevive();
            ledger.SetPingMs(28);

            overlay.Refresh(null, ledger);
            overlay.GetRowCachedValues(0, out string status, out int kills, out int headshots, out int revives, out int sp, out int pingMs);
            Assert.That(status, Is.EqualTo("ALIVE"));
            Assert.That(kills, Is.EqualTo(2));
            Assert.That(headshots, Is.EqualTo(1));
            Assert.That(revives, Is.EqualTo(1));
            Assert.That(sp, Is.EqualTo(750));
            Assert.That(pingMs, Is.EqualTo(28));

            // Warmup & check zero alloc when refreshing unchanged rows
            overlay.Refresh(null, ledger);
            long before = System.GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 200; i++)
                overlay.Refresh(null, ledger);
            long after = System.GC.GetAllocatedBytesForCurrentThread();
            Assert.That(after - before, Is.EqualTo(0L));

            overlay.SetVisible(false);
            Assert.That(overlay.IsVisible, Is.False);
        }
    }
}
