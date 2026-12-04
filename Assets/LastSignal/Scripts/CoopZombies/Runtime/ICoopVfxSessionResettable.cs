namespace LastSignal.CoopZombies.Runtime
{
    /// <summary>
    /// Allows CoopZombies.Runtime lifecycle controllers to reset all active VFX sessions
    /// (including bridged legacy VFX pools) without referencing LastSignal.Runtime directly.
    /// </summary>
    public interface ICoopVfxSessionResettable
    {
        void ResetAllVfxSessions();
    }
}
