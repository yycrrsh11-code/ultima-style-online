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
        cellularWarningYesButton.onClick.RemoveAllListeners();
        cellularWarningNoButton.onClick.RemoveAllListeners();
        if (counterText != null) counterText.text = "다운로드할 파일 목록을 가져오는 중...";
    }

    public void ShowError(string error, bool canResume = false)
    {
        backOrCancelButton.gameObject.SetActive(true);
        backOrCancelButtonText.text = canResume ? "이어받기" : "뒤로";
        errorText.text = LocalizeDownloadError(error);
        errorText.gameObject.SetActive(true);
        ShowResourceStatus(errorText.text);
    }

    public void PrepareResourceDownload()
    {
        errorText.gameObject.SetActive(false);
        backOrCancelButton.gameObject.SetActive(true);
        backOrCancelButtonText.text = "취소";
        ShowResourceStatus("저장된 리소스 확인 중...");
    }

    public void ShowResourceStatus(string message)
    {
        if (counterText != null)
        {
            counterText.gameObject.SetActive(true);
            counterText.enabled = true;
            counterText.color = Color.white;
            counterText.resizeTextForBestFit = true;
            counterText.resizeTextMinSize = 14;
            counterText.resizeTextMaxSize = 24;
            counterText.horizontalOverflow = HorizontalWrapMode.Wrap;
            counterText.verticalOverflow = VerticalWrapMode.Overflow;
            // The original 30-pixel top text can clip the bundled Korean
            // font. Center status before the list exists; retain a top line
            // during transfer.
            RectTransform rect = counterText.rectTransform;
            bool listVisible = filesScrollView != null && filesScrollView.activeSelf;
            rect.anchorMin = new Vector2(0.12f, listVisible ? 1f : 0.5f);
            rect.anchorMax = new Vector2(0.88f, listVisible ? 1f : 0.5f);
            rect.pivot = new Vector2(0.5f, listVisible ? 1f : 0.5f);
            rect.anchoredPosition = new Vector2(0, listVisible ? -2f : 0f);
            rect.sizeDelta = new Vector2(0, listVisible ? 30f : 100f);
            counterText.transform.SetAsLastSibling();
            if (counterText.text != message) counterText.text = message;
        }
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

        if (error == null)
            return "알 수 없는 다운로드 오류가 발생했습니다.";

        // Translate only recognized technical errors for display. File names,
        // server responses and diagnostic details are preserved.
        return error
            .Replace("Could not read file list:", "파일 목록을 읽지 못했습니다:")
            .Replace("localization backup recovery failed:", "한글화 파일 백업 복구 실패:")
            .Replace("content length mismatch", "다운로드 파일 크기 불일치")
            .Replace("localization file format or checksum validation failed", "한글화 파일 형식 또는 무결성 검사 실패")
            .Replace("Cannot connect to destination host", "파일 서버에 연결할 수 없습니다")
            .Replace("Request timeout", "요청 시간이 초과되었습니다");
    }

    public void UpdateView(int numberOfFilesDownloaded, int numberOfFilesToDownload)
    {
        if (counterText != null)
        {
            ShowResourceStatus($"다운로드 파일: {numberOfFilesDownloaded}/{numberOfFilesToDownload}");
        }
    }

    public void SetFileDownloaded(string file)
    {
        if (fileNameToFileNameView.TryGetValue(file, out var fileNameView) && fileNameView != null)
        {
            fileNameView.SetDownloaded();
        }
    }

    public void SetFileList(List<string> filesList)
    {
        ClearFileList();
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
                keyValuePair.Value.gameObject.SetActive(false);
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
