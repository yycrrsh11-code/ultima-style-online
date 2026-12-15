using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class DownloadPresenter : MonoBehaviour
{
    [SerializeField]
    private Text counterText;
    
    [SerializeField]
    private Text errorText;

    [SerializeField]
    private GameObject filesScrollView;
    
    [SerializeField]
    private FileNameView fileNameViewInstance;
    
    [SerializeField]
    private Button backOrCancelButton;
    
    [SerializeField]
    private Text backOrCancelButtonText;

    [SerializeField]
    private GameObject cellularWarningParent;

    [SerializeField]
    private Button cellularWarningYesButton;

    [SerializeField]
    private Button cellularWarningNoButton;

    public Action BackButtonPressed;
    public Action CellularWarningYesButtonPressed;
    public Action CellularWarningNoButtonPressed;

    private readonly Dictionary<string, FileNameView> fileNameToFileNameView = new Dictionary<string, FileNameView>();

    private void OnEnable()
    {
        KoreanUiFont.ApplyToHierarchy(gameObject);
        backOrCancelButton.onClick.AddListener(() => BackButtonPressed?.Invoke());
        cellularWarningYesButton.onClick.AddListener(() => CellularWarningYesButtonPressed?.Invoke());
        cellularWarningNoButton.onClick.AddListener(() => CellularWarningNoButtonPressed?.Invoke());
        
        cellularWarningParent.gameObject.SetActive(false);
        backOrCancelButton.gameObject.SetActive(false);
        errorText.gameObject.SetActive(false);
        fileNameViewInstance.gameObject.SetActive(false);
    }

    private void OnDisable()
    {
        backOrCancelButton.onClick.RemoveAllListeners();
            counterText.text = "다운로드할 파일 목록을 가져오는 중...";
    }

    public void ShowError(string error, bool canResume = false)
    {
        backOrCancelButton.gameObject.SetActive(true);
        backOrCancelButtonText.text = canResume ? "이어받기" : "뒤로";
        errorText.text = LocalizeDownloadError(error);
        errorText.gameObject.SetActive(true);
    }

    public void PrepareResourceDownload()
    {
        errorText.gameObject.SetActive(false);
        backOrCancelButton.gameObject.SetActive(true);
        backOrCancelButtonText.text = "취소";
        counterText.text = "저장된 리소스 확인 중...";
    }

    private static string LocalizeDownloadError(string error)
    {
        const string initialRequest = "Error while making initial request to server: ";
        if (error != null && error.StartsWith(initialRequest, StringComparison.Ordinal))
        {
            return "파일 서버에 처음 연결하지 못했습니다: " + error.Substring(initialRequest.Length);
        }

        if (error == "Could not determine file list to download")
        {
            return "다운로드할 파일 목록을 확인하지 못했습니다.";
        }

        if (error == "Download directory does not contain UO files such as anim.mul or animationFrame1.uop")
        {
            return "다운로드 위치에 anim.mul 또는 animationFrame1.uop 같은 필수 UO 파일이 없습니다.";
        }

        return error;
    }

    public void UpdateView(int numberOfFilesDownloaded, int numberOfFilesToDownload)
    {
        if (counterText != null)
        {
            counterText.text = $"다운로드 파일: {numberOfFilesDownloaded}/{numberOfFilesToDownload}";
        }
    }

    public void SetFileDownloaded(string file)
    {
        var fileNameView = fileNameToFileNameView[file];
        if (fileNameView != null)
        {
            fileNameView.SetDownloaded();
        }
    }

    public void SetFileList(List<string> filesList)
    {
        var filenameTextInstanceGameObject = fileNameViewInstance.gameObject;
        var filenameTextInstanceTransformParent = fileNameViewInstance.transform.parent;
        filesList.ForEach(file =>
        {
            var newFileNameText = Instantiate(filenameTextInstanceGameObject, filenameTextInstanceTransformParent).GetComponent<FileNameView>();
            KoreanUiFont.ApplyToHierarchy(newFileNameText.gameObject);
            newFileNameText.SetText(file);
            fileNameToFileNameView.Add(file, newFileNameText);
            newFileNameText.gameObject.SetActive(true);
        });
        filesScrollView.SetActive(true);
        backOrCancelButton.gameObject.SetActive(true);
        backOrCancelButtonText.text = "취소";
    }

    public void ClearFileList()
    {
        foreach (var keyValuePair in fileNameToFileNameView)
        {
            if (keyValuePair.Value != null)
            {
                Destroy(keyValuePair.Value.gameObject);
            }
        }
        
        fileNameToFileNameView.Clear();
        filesScrollView.SetActive(false);
    }

    public void SetDownloadProgress(string file, float progress)
    {
        if (fileNameToFileNameView.TryGetValue(file, out var fileNameView))
        {
            fileNameView?.SetProgress(progress);
        }
    }

    public void ToggleCellularWarning(bool enabled)
    {
        cellularWarningParent.SetActive(enabled);
    }
}
