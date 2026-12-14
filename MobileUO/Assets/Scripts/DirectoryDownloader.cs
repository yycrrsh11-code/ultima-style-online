using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using UnityEngine;
using UnityEngine.Networking;

public class DirectoryDownloader : DownloaderBase
{
    private List<string> filesToDownload;
    private string resourcePathForFilesToDownload;
    private int concurrentDownloadCounter;
    private int numberOfFilesDownloaded;
    private int numberOfFilesToDownload;
    private Dictionary<string, int> downloadAttemptsPerFile = new Dictionary<string, int>();
    private List<Tuple<UnityWebRequest, string>> activeRequestAndFileNameTupleList = new List<Tuple<UnityWebRequest, string>>();
    private Coroutine downloadCoroutine;
    private string pathToSaveFiles;
    private int port;
    
    private const int MAX_CONCURRENT_DOWNLOADS = 2;
    private const int MAX_DOWNLOAD_ATTEMPTS = 3;

    public override void Initialize(DownloadState downloadState, ServerConfiguration serverConfiguration, DownloadPresenter downloadPresenter)
    {
        base.Initialize(downloadState, serverConfiguration, downloadPresenter);

        pathToSaveFiles = serverConfiguration.GetPathToSaveFiles();
        port = int.Parse(serverConfiguration.FileDownloadServerPort);
        filesToDownload = downloadState.FilesToDownload;
        resourcePathForFilesToDownload = downloadState.ResourcePathForFilesToDownload ?? "";
        numberOfFilesToDownload = filesToDownload.Count;
        downloadPresenter.SetFileList(filesToDownload);
        downloadCoroutine = downloadPresenter.StartCoroutine(DownloadFiles());
    }
    
    private IEnumerator DownloadFiles()
    {
        var directoryInfo = new DirectoryInfo(pathToSaveFiles);
        if (directoryInfo.Exists == false)
        {
            directoryInfo.Create();
        }

        while (filesToDownload.Count > 0)
        {
            while (concurrentDownloadCounter < MAX_CONCURRENT_DOWNLOADS && filesToDownload.Count > 0)
            {
                var fileName = filesToDownload[0];
                filesToDownload.RemoveAt(0);
                if (downloadAttemptsPerFile.TryGetValue(fileName, out _) == false)
                {
                    downloadAttemptsPerFile[fileName] = 1;
                }

                DownloadFile(fileName);
            }

            UpdateDownloadProgress();

            yield return null;
        }

        //Wait until final downloads finish
        while (concurrentDownloadCounter > 0)
        {
            UpdateDownloadProgress();
            yield return null;
        }

        serverConfiguration.AllFilesDownloaded = true;
        ServerConfigurationModel.SaveServerConfigurations();
        
        StateManager.GoToState<GameState>();
    }

    private void UpdateDownloadProgress()
    {
        foreach (var tuple in activeRequestAndFileNameTupleList)
        {
            downloadPresenter.SetDownloadProgress(tuple.Item2, tuple.Item1.downloadProgress);
        }
    }

    private void DownloadFile(string fileName)
    {
        if (DownloadState.IsKoreanLocalizationFile(fileName))
        {
            var existingPath = Path.Combine(pathToSaveFiles, fileName);
            try
            {
                RestoreInterruptedLocalizationInstall(existingPath);
            }
            catch (Exception exception)
            {
                RetryOrStop(fileName, fileName, $"localization backup recovery failed: {exception.Message}");
                return;
            }
            if (File.Exists(existingPath) && downloadState.ValidateInstalledLocalizationFile(fileName, existingPath))
            {
                ++numberOfFilesDownloaded;
                downloadPresenter.SetFileDownloaded(fileName);
                downloadPresenter.UpdateView(numberOfFilesDownloaded, numberOfFilesToDownload);
                return;
            }
        }

        var uri = DownloadState.GetUri(serverConfiguration.FileDownloadServerUrl, port, resourcePathForFilesToDownload + fileName);
        var request = UnityWebRequest.Get(uri);
        var filePath = Path.Combine(pathToSaveFiles, fileName);
        var temporaryPath = DownloadState.IsKoreanLocalizationFile(fileName) ? filePath + ".localization-download" : filePath;
        if (temporaryPath != filePath && File.Exists(temporaryPath))
        {
            File.Delete(temporaryPath);
        }

        var fileDownloadHandler = new DownloadHandlerFile(temporaryPath) {removeFileOnAbort = true};
        request.downloadHandler = fileDownloadHandler;
        request.SendWebRequest().completed += operation => SingleFileDownloadFinished(request, fileName);
        activeRequestAndFileNameTupleList.Add(new Tuple<UnityWebRequest, string>(request, fileName));
        ++concurrentDownloadCounter;
    }

    private void SingleFileDownloadFinished(UnityWebRequest request, string fileName)
    {
        //If download coroutine was stopped, do nothing
        if (downloadCoroutine == null)
        {
            return;
        }
        
        --concurrentDownloadCounter;
        activeRequestAndFileNameTupleList.RemoveAll(x => x.Item1 == request);
        if (request.result == UnityWebRequest.Result.Success)
        {
            if (DownloadState.IsKoreanLocalizationFile(fileName))
            {
                CompleteLocalizationDownload(request, fileName);
                return;
            }

            Debug.Log($"Download finished - {fileName}");
            ++numberOfFilesDownloaded;
            downloadPresenter.SetFileDownloaded(fileName);
            downloadPresenter.UpdateView(numberOfFilesDownloaded, numberOfFilesToDownload);
            request.Dispose();
        }
        else
        {
            RetryOrStop(request, fileName, request.error);
        }

    }

    private void CompleteLocalizationDownload(UnityWebRequest request, string fileName)
    {
        var requestUri = request.uri.AbsolutePath;
        var contentLengthHeader = request.GetResponseHeader("Content-Length");
        var downloadedBytes = request.downloadedBytes;
        request.Dispose();

        var finalPath = Path.Combine(pathToSaveFiles, fileName);
        var temporaryPath = finalPath + ".localization-download";
        if (!string.IsNullOrEmpty(contentLengthHeader)
            && long.TryParse(contentLengthHeader, NumberStyles.Integer, CultureInfo.InvariantCulture, out var contentLength)
            && contentLength != (long)downloadedBytes)
        {
            RetryOrStop(fileName, requestUri, $"content length mismatch ({downloadedBytes}/{contentLength})");
            return;
        }

        if (!File.Exists(temporaryPath) || !downloadState.ValidateLocalizationFile(fileName, temporaryPath))
        {
            RetryOrStop(fileName, requestUri, "localization file format or checksum validation failed");
            return;
        }

        try
        {
            // Keep the original until both the replacement and its checksum are installed.
            var backupPath = finalPath + ".localization-backup";
            var checksumPath = finalPath + ".sha256";
            var checksumBackupPath = checksumPath + ".localization-backup";
            RestoreInterruptedLocalizationInstall(finalPath);

            bool backedUpFile = false;
            bool backedUpChecksum = false;
            try
            {
                if (File.Exists(finalPath))
                {
                    File.Move(finalPath, backupPath);
                    backedUpFile = true;
                }
                if (File.Exists(checksumPath))
                {
                    File.Move(checksumPath, checksumBackupPath);
                    backedUpChecksum = true;
                }
                File.Move(temporaryPath, finalPath);
                DownloadState.RecordLocalizationChecksum(finalPath);
            }
            catch
            {
                if (File.Exists(finalPath))
                    File.Delete(finalPath);
                if (backedUpFile && File.Exists(backupPath))
                    File.Move(backupPath, finalPath);
                if (File.Exists(checksumPath))
                    File.Delete(checksumPath);
                if (backedUpChecksum && File.Exists(checksumBackupPath))
                    File.Move(checksumBackupPath, checksumPath);
                throw;
            }

            try
            {
                if (File.Exists(backupPath)) File.Delete(backupPath);
                if (File.Exists(checksumBackupPath)) File.Delete(checksumBackupPath);
            }
            catch (IOException exception)
            {
                Debug.LogWarning($"Old localization backup cleanup failed: {exception.Message}");
            }

            Debug.Log($"Downloaded and validated localization file {fileName} ({downloadedBytes} bytes).");
            ++numberOfFilesDownloaded;
            downloadPresenter.SetFileDownloaded(fileName);
            downloadPresenter.UpdateView(numberOfFilesDownloaded, numberOfFilesToDownload);
        }
        catch (Exception exception)
        {
            RetryOrStop(fileName, requestUri, exception.Message);
        }
    }

    internal static void RestoreInterruptedLocalizationInstall(string finalPath)
    {
        var backupPath = finalPath + ".localization-backup";
        var checksumPath = finalPath + ".sha256";
        var checksumBackupPath = checksumPath + ".localization-backup";
        if (File.Exists(backupPath))
        {
            // A previous install ended before backup cleanup. Prefer the
            // original file and its matching checksum until replacement is complete.
            if (File.Exists(finalPath)) File.Delete(finalPath);
            File.Move(backupPath, finalPath);
            if (File.Exists(checksumPath)) File.Delete(checksumPath);
        }
        if (File.Exists(checksumBackupPath))
        {
            if (File.Exists(checksumPath)) File.Delete(checksumBackupPath);
            else File.Move(checksumBackupPath, checksumPath);
        }
    }

    private void RetryOrStop(UnityWebRequest request, string fileName, string error)
    {
        var requestUri = request.uri.AbsolutePath;
        request.Dispose();
        RetryOrStop(fileName, requestUri, error);
    }

    private void RetryOrStop(string fileName, string requestUri, string error)
    {
        var temporaryPath = Path.Combine(pathToSaveFiles, fileName + ".localization-download");
        if (File.Exists(temporaryPath))
        {
            File.Delete(temporaryPath);
        }

        if (downloadAttemptsPerFile[fileName] >= MAX_DOWNLOAD_ATTEMPTS)
        {
            var message = $"{fileName} 다운로드에 실패했습니다: {error}";
            downloadPresenter.StopCoroutine(downloadCoroutine);
            downloadCoroutine = null;
            downloadState.StopAndShowError(message);
            return;
        }

        var attempt = downloadAttemptsPerFile[fileName] + 1;
        downloadAttemptsPerFile[fileName] = attempt;
        Debug.Log($"Retrying download of {fileName}, attempt:{attempt} ({error})");
        filesToDownload.Insert(0, fileName);
        downloadPresenter.SetDownloadProgress(requestUri, 0f);
    }

    public override void Dispose()
    {
        if (downloadCoroutine != null)
        {
            downloadPresenter.StopCoroutine(downloadCoroutine);
            downloadCoroutine = null;
        }
        filesToDownload = null;
        downloadAttemptsPerFile?.Clear();
        downloadAttemptsPerFile = null;
        activeRequestAndFileNameTupleList?.ForEach(tuple =>
        {
            var webRequest = tuple.Item1;
            webRequest?.Abort();
            webRequest?.Dispose();
        });
        activeRequestAndFileNameTupleList?.Clear();
        activeRequestAndFileNameTupleList = null;
        concurrentDownloadCounter = 0;
        numberOfFilesDownloaded = 0;
        numberOfFilesToDownload = 0;
        base.Dispose();
    }
}
