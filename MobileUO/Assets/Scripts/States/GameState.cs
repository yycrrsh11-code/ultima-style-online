using System;
using System.IO;
using System.Linq;
using UnityEngine;

public class GameState : IState
{
    private readonly ClientRunner clientRunner;
    private readonly ErrorPresenter errorPresenter;

    public GameState(ClientRunner clientRunner, ErrorPresenter errorPresenter)
    {
        this.clientRunner = clientRunner;
        this.errorPresenter = errorPresenter;
    }
    public void Enter()
    {
        errorPresenter.BackButtonClicked += GoBackToServerConfigurationState;
        clientRunner.OnExiting += GoBackToServerConfigurationState;
        clientRunner.OnError += OnError;

        try
        {
            var config = ServerConfigurationModel.ActiveConfiguration;
            if (config == null) throw new InvalidOperationException("서버 설정이 없습니다.");

            if (Application.isMobilePlatform || string.IsNullOrEmpty(config.ClientPathForUnityEditor))
            {
                var configPath = config.GetPathToSaveFiles();
                var configurationDirectory = new DirectoryInfo(configPath);
                var files = configurationDirectory.Exists
                    ? configurationDirectory.GetFiles().Where(x => x.Length > 0).Select(x => x.Name).ToList()
                    : new System.Collections.Generic.List<string>();
                if (!UtilityMethods.EssentialUoFilesExist(files))
                {
                    config.AllFilesDownloaded = false;
                    ServerConfigurationModel.SaveServerConfigurations();
                    OnError("필수 게임 파일이 없습니다. 다운로드를 다시 진행해 주세요.\n" + configPath);
                    return;
                }
            }

            clientRunner.enabled = true;
            clientRunner.StartGame(config);
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            OnError("게임 시작 실패: " + ex.Message);
        }
    }

    private void GoBackToServerConfigurationState()
    {
        StateManager.GoToState<ServerConfigurationState>();
    }

    private void OnError(string error)
    {
        clientRunner.enabled = false;
        errorPresenter.gameObject.SetActive(true);
        errorPresenter.SetErrorText(error);
    }

    public void Exit()
    {
        clientRunner.enabled = false;
        errorPresenter.gameObject.SetActive(false);
        errorPresenter.BackButtonClicked -= GoBackToServerConfigurationState;
        clientRunner.OnExiting -= GoBackToServerConfigurationState;
        clientRunner.OnError -= OnError;
    }
}