namespace ClassicUO.Game.Managers
{
    internal enum AutomationMode
    {
        None,
        AutoHunt,
        AutoTraining,
        AutoGathering
    }

    // One owner prevents future automation modes from issuing conflicting actions.
    internal sealed class AutomationCoordinator
    {
        public AutomationMode ActiveMode { get; private set; }

        public bool TryAcquire(AutomationMode mode)
        {
            if (mode == AutomationMode.None || (ActiveMode != AutomationMode.None && ActiveMode != mode))
            {
                return false;
            }

            ActiveMode = mode;
            return true;
        }

        public void Release(AutomationMode mode)
        {
            if (ActiveMode == mode)
            {
                ActiveMode = AutomationMode.None;
            }
        }
    }
}
