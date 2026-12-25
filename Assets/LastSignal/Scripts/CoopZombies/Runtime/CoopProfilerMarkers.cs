using Unity.Profiling;

namespace LastSignal.CoopZombies.Runtime.Diagnostics
{
    /// <summary>
    /// Standard zero-allocation ProfilerMarker regions for Phase P02 Co-op Netcode & Simulation.
    /// </summary>
    public static class CoopProfilerMarkers
    {
        public static readonly ProfilerMarker HostTick                = new("LastSignal.Host.Tick30Hz");
        public static readonly ProfilerMarker SnapshotEncode          = new("LastSignal.Net.SnapshotEncode531B");
        public static readonly ProfilerMarker SnapshotBroadcast       = new("LastSignal.Net.SnapshotBroadcast");
        public static readonly ProfilerMarker SnapshotDecode          = new("LastSignal.Net.SnapshotDecode531B");
        public static readonly ProfilerMarker LagCompRewind           = new("LastSignal.Net.LagCompRewind200ms");
        public static readonly ProfilerMarker LagCompRecordFrame      = new("LastSignal.Net.LagCompRecord40Z");
        public static readonly ProfilerMarker WeaponNetworkDispatch   = new("LastSignal.Net.WeaponNetworkBridge");
        public static readonly ProfilerMarker ZombieAiBucket          = new("LastSignal.AI.TimeSlicedBucket");
        public static readonly ProfilerMarker BallisticsQuery         = new("LastSignal.Combat.DualRaycastNonAlloc");
        public static readonly ProfilerMarker HudDirtyRefresh         = new("LastSignal.UI.HudDirtyRefresh");
        public static readonly ProfilerMarker NetworkBootstrapHandshake = new("LastSignal.Net.BootstrapHandshake");
        public static readonly ProfilerMarker TransportSendFrame        = new("LastSignal.Net.TransportSendFrame");
        public static readonly ProfilerMarker TransportPump             = new("LastSignal.Net.TransportPump");
        public static readonly ProfilerMarker PredictionStep            = new("LastSignal.Net.PredictionStep");
        public static readonly ProfilerMarker PredictionReconcile       = new("LastSignal.Net.PredictionReconcile");
        public static readonly ProfilerMarker HostInputProcess          = new("LastSignal.Net.HostInputProcess");
        public static readonly ProfilerMarker RemotePlayerPushSnapshot  = new("LastSignal.Net.RemotePlayerPushSnapshot");
        public static readonly ProfilerMarker RemotePlayerInterpolate   = new("LastSignal.Net.RemotePlayerInterpolate");
        public static readonly ProfilerMarker RemoteZombiePoolSync      = new("LastSignal.Net.RemoteZombiePoolSync40");
        public static readonly ProfilerMarker RemoteZombiePushSnapshot  = new("LastSignal.Net.RemoteZombiePushSnapshot");
        public static readonly ProfilerMarker RemoteZombieInterpolate   = new("LastSignal.Net.RemoteZombieInterpolate");
        public static readonly ProfilerMarker RemoteZombieDismemberSync = new("LastSignal.Net.RemoteZombieDismemberSync");
        public static readonly ProfilerMarker EconomyRpcSubmit          = new("LastSignal.Net.EconomyRpcSubmit");
        public static readonly ProfilerMarker EconomyHostEvaluate       = new("LastSignal.Net.EconomyHostEvaluate");
        public static readonly ProfilerMarker EconomyLedgerSync         = new("LastSignal.Net.EconomyLedgerSync");
        public static readonly ProfilerMarker StationStatePublish       = new("LastSignal.Net.StationStatePublish");
        public static readonly ProfilerMarker StationStateApply         = new("LastSignal.Net.StationStateApply");
        public static readonly ProfilerMarker StationLateJoinHydrate    = new("LastSignal.Net.StationLateJoinHydrate");
        public static readonly ProfilerMarker ReviveHostTick            = new("LastSignal.Net.ReviveHostTick");
        public static readonly ProfilerMarker ReviveStatePublish        = new("LastSignal.Net.ReviveStatePublish");
        public static readonly ProfilerMarker ReviveStateApply          = new("LastSignal.Net.ReviveStateApply");
        public static readonly ProfilerMarker SpectatorCameraUpdate     = new("LastSignal.Camera.SpectatorUpdate");
        public static readonly ProfilerMarker ResilienceClientDrop      = new("LastSignal.Net.ResilienceClientDrop");
        public static readonly ProfilerMarker ResilienceStatePublish    = new("LastSignal.Net.ResilienceStatePublish");
        public static readonly ProfilerMarker ResilienceStateApply      = new("LastSignal.Net.ResilienceStateApply");
        public static readonly ProfilerMarker ResilienceHostDropFlush   = new("LastSignal.Net.ResilienceHostDropFlush");
        public static readonly ProfilerMarker NetworkBandwidthAudit     = new("LastSignal.Net.BandwidthAudit80KBps");
        public static readonly ProfilerMarker G2StressSoakTick          = new("LastSignal.Net.G2StressSoakTick");
        public static readonly ProfilerMarker RelayQuestTick            = new("LastSignal.Quest.RelayTick30Hz");
        public static readonly ProfilerMarker RelayQuestVisualSync      = new("LastSignal.Quest.RelayVisualSync");
        public static readonly ProfilerMarker ExfilSiegeTick            = new("LastSignal.Exfil.SiegeTick30Hz");
        public static readonly ProfilerMarker ExfilPadScan              = new("LastSignal.Exfil.PadZombieScan");
        public static readonly ProfilerMarker ArcDisruptorChain         = new("LastSignal.Combat.ArcDisruptorChain");
        public static readonly ProfilerMarker ArcChainVfxUpdate         = new("LastSignal.Vfx.ArcChainUpdate");
    }
}
