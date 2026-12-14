public class BootState : IState
{
    public void Enter()
    {
        if (ApkUpdateGate.Begin(ContinueBoot)) return;
        ContinueBoot();
    }

    private void ContinueBoot()
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        var dedicated = ServerConfigurationModel.GetDedicatedConfiguration();
        if (dedicated != null)
        {
            ServerConfigurationModel.ActiveConfiguration = dedicated;
            StateManager.GoToState<DownloadState>();
            return;
        }
#endif
        if (ServerConfigurationModel.DefaultConfiguration != null)
        {
            ServerConfigurationModel.ActiveConfiguration = ServerConfigurationModel.DefaultConfiguration;
            StateManager.GoToState<DownloadState>();
        }
        else
        {
            StateManager.GoToState<ServerConfigurationState>();
        }
    }

    public void Exit()
    {
        
    }
}