public class BootState : IState
{
    public void Enter()
    {
        if (ApkUpdateGate.Begin(ContinueBoot)) return;
        ContinueBoot();
    }

    private void ContinueBoot()
    {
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