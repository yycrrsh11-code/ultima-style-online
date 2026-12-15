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
        if (DownloadState.IsUltimaStyleOnlineFileServer(serverConfiguration.FileDownloadServerUrl, port))
        {
            downloadCoroutine = downloadPresenter.StartCoroutine(DownloadResumableResources());
            return;
        }
        filesToDownload = downloadState.FilesToDownload;
        resourcePathForFilesToDownload = downloadState.ResourcePathForFilesToDownload ?? "";
        numberOfFilesToDownload = filesToDownload.Count;
        downloadPresenter.SetFileList(filesToDownload);
        downloadCoroutine = downloadPresenter.StartCoroutine(DownloadFiles());
    }
    

    // The production resource server advertises content identities and byte ranges.
    // Each completed chunk is committed to a persistent partial file. No unfinished
    // resource is ever exposed to the game engine as a completed file.
    private const int ResumeChunkBytes = 4 * 1024 * 1024;
    private const int ResumeAttempts = 10;
    private UnityWebRequest resumeRequest;
    private bool resumeCanceled;
    private sealed class ResourceEntry
    {
        public string name;
        public long size;
        public string sha256;
    }

    private static string HashFile(string path)
    {
        using (var stream = File.OpenRead(path))
        using (var sha = System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    private static bool SafeResourceEntry(ResourceEntry entry)
    {
        return entry != null && !string.IsNullOrEmpty(entry.name) && entry.name == Path.GetFileName(entry.name)
            && entry.name.IndexOfAny(new[] {'/', '\\', ':'}) < 0 && entry.size >= 0
            && DownloadState.NeededUoFileExtensions.Exists(ext => string.Equals(ext, Path.GetExtension(entry.name), StringComparison.OrdinalIgnoreCase))
            && entry.sha256 != null && System.Text.RegularExpressions.Regex.IsMatch(entry.sha256, "^[0-9a-f]{64}$");
    }

    private static string VerificationStamp(string path, ResourceEntry entry)
    {
        var file = new FileInfo(path);
        return entry.sha256 + "|" + file.Length.ToString(CultureInfo.InvariantCulture) + "|" +
            file.LastWriteTimeUtc.Ticks.ToString(CultureInfo.InvariantCulture);
    }

    private static bool VerifyExistingResource(string path, ResourceEntry entry)
    {
        if (!File.Exists(path) || new FileInfo(path).Length != entry.size) return false;
        var marker = path + ".resource-verified";
        string stamp = VerificationStamp(path, entry);
        if (File.Exists(marker) && File.ReadAllText(marker) == stamp) return true;
        if (HashFile(path) != entry.sha256) return false;
        File.WriteAllText(marker, stamp);
        return true;
    }

    private static void InstallResource(string part, string final, ResourceEntry entry)
    {
        string backup = final + ".resource-backup";
        if (File.Exists(backup) && !File.Exists(final)) File.Move(backup, final);
        if (File.Exists(backup)) File.Delete(backup);
        if (File.Exists(final)) File.Move(final, backup);
        try
        {
            File.Move(part, final);
            File.WriteAllText(final + ".resource-verified", VerificationStamp(final, entry));
        }
        catch
        {
            if (File.Exists(final)) File.Delete(final);
            if (File.Exists(backup)) File.Move(backup, final);
            throw;
        }
        if (File.Exists(backup)) File.Delete(backup);
        // A previous localization checksum may describe the old version.
        if (File.Exists(final + ".sha256")) File.Delete(final + ".sha256");
    }

    private IEnumerator DownloadResumableResources()
    {
        Directory.CreateDirectory(pathToSaveFiles);
        List<ResourceEntry> manifest = null;
        string error = "리소스 목록을 가져오지 못했습니다.";
        for (int attempt = 1; attempt <= ResumeAttempts && !resumeCanceled; attempt++)
        {
            var request = UnityWebRequest.Get(DownloadState.GetUri(serverConfiguration.FileDownloadServerUrl, port, "manifest.json"));
            resumeRequest = request;
            request.timeout = 180;
            yield return request.SendWebRequest();
            if (resumeCanceled) yield break;
            try
            {
                if (request.result == UnityWebRequest.Result.Success)
                {
                    var entries = Newtonsoft.Json.JsonConvert.DeserializeObject<List<ResourceEntry>>(request.downloadHandler.text);
                    if (entries == null || entries.Count == 0 || entries.Exists(entry => !SafeResourceEntry(entry)))
                        throw new IOException("잘못된 리소스 목록");
                    var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var entry in entries)
                        if (!names.Add(entry.name)) throw new IOException("중복 리소스 이름");
                    if (!UtilityMethods.EssentialUoFilesExist(entries.ConvertAll(entry => entry.name)))
                        throw new IOException("필수 게임 파일 누락");
                    manifest = entries;
                }
                else error = request.error;
            }
            catch (Exception ex) { error = ex.Message; }
            finally { resumeRequest = null; request.Dispose(); }
            if (manifest != null) break;
            if (attempt < ResumeAttempts) yield return new WaitForSecondsRealtime(Math.Min(10, attempt));
        }
        if (manifest == null)
        {
            downloadState.StopAndShowError("리소스 서버 연결 실패: " + error + "\n다시 접속하면 저장된 파일부터 이어받습니다.");
            yield break;
        }

        numberOfFilesToDownload = manifest.Count;
        downloadPresenter.SetFileList(manifest.ConvertAll(entry => entry.name));
        downloadPresenter.UpdateView(0, numberOfFilesToDownload);
        foreach (var entry in manifest)
        {
            if (resumeCanceled) yield break;
            string final = Path.Combine(pathToSaveFiles, entry.name);
            string part = final + "." + entry.sha256 + ".part";
            bool complete = false;
            error = null;
            try
            {
                if (!File.Exists(final) && File.Exists(final + ".resource-backup"))
                    File.Move(final + ".resource-backup", final);
                complete = VerifyExistingResource(final, entry);
                // Recover an old complete localization install before validating its version.
                if (!complete && DownloadState.IsKoreanLocalizationFile(entry.name))
                {
                    RestoreInterruptedLocalizationInstall(final);
                    complete = VerifyExistingResource(final, entry);
                }
                if (!complete && File.Exists(part) && new FileInfo(part).Length > entry.size)
                    File.Delete(part);
                // Only the current content identity may resume; old versions are not appended.
                foreach (string old in Directory.GetFiles(pathToSaveFiles, entry.name + ".*.part"))
                    if (old != part && System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(old),
                        "^" + System.Text.RegularExpressions.Regex.Escape(entry.name) + "\\.[0-9a-f]{64}\\.part$"))
                        File.Delete(old);
            }
            catch (Exception ex) { error = ex.Message; }
            if (error != null)
            {
                downloadState.StopAndShowError(entry.name + ": " + error);
                yield break;
            }

            if (!complete)
            {
                long offset = File.Exists(part) ? new FileInfo(part).Length : 0;
                if (entry.size == 0 && !File.Exists(part)) File.WriteAllBytes(part, new byte[0]);
                int failures = 0;
                int integrityRestarts = 0;
                while (!complete && !resumeCanceled)
                {
                    if (offset == entry.size)
                    {
                        error = null;
                        try
                        {
                            if (HashFile(part) == entry.sha256)
                            {
                                InstallResource(part, final, entry);
                                complete = true;
                            }
                            else
                            {
                                File.Delete(part);
                                offset = 0;
                                if (++integrityRestarts > 1) error = "SHA-256 검증 실패";
                            }
                        }
                        catch (Exception ex) { error = ex.Message; }
                        if (error != null) { downloadState.StopAndShowError(entry.name + ": " + error); yield break; }
                        if (complete) break;
                    }

                    long end = Math.Min(entry.size - 1, offset + ResumeChunkBytes - 1);
                    string expectedRange = "bytes " + offset + "-" + end + "/" + entry.size;
                    string expectedTag = "\"" + entry.sha256 + "\"";
                    var request = UnityWebRequest.Get(DownloadState.GetUri(serverConfiguration.FileDownloadServerUrl, port, entry.name));
                    request.SetRequestHeader("Range", "bytes=" + offset + "-" + end);
                    request.SetRequestHeader("If-Match", expectedTag);
                    request.timeout = 90;
                    resumeRequest = request;
                    var operation = request.SendWebRequest();
                    while (!operation.isDone)
                    {
                        downloadPresenter.SetDownloadProgress(entry.name, (float)Math.Min(1.0, (offset + (double)request.downloadedBytes) / entry.size));
                        yield return null;
                    }
                    if (resumeCanceled) yield break;
                    bool success = false;
                    bool versionChanged = request.responseCode == 412;
                    error = request.error;
                    try
                    {
                        if (request.result == UnityWebRequest.Result.Success && request.responseCode == 206
                            && request.GetResponseHeader("Content-Range") == expectedRange
                            && request.GetResponseHeader("ETag") == expectedTag)
                        {
                            byte[] bytes = request.downloadHandler.data;
                            if (bytes == null || bytes.LongLength != end - offset + 1)
                                throw new IOException("다운로드 길이 불일치");
                            using (var output = new FileStream(part, FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
                            {
                                // Roll back an incomplete local write before retrying this chunk.
                                output.SetLength(offset);
                                output.Position = offset;
                                try { output.Write(bytes, 0, bytes.Length); output.Flush(true); }
                                catch { output.SetLength(offset); throw; }
                            }
                            offset += bytes.LongLength;
                            success = true;
                        }
                        else if (request.result == UnityWebRequest.Result.Success)
                            error = "서버가 올바른 HTTP Range 응답을 제공하지 않았습니다.";
                    }
                    catch (Exception ex) { error = ex.Message; }
                    finally { resumeRequest = null; request.Dispose(); }
                    if (success)
                    {
                        failures = 0;
                        downloadPresenter.SetDownloadProgress(entry.name, (float)((double)offset / entry.size));
                        continue;
                    }
                    if (versionChanged || ++failures >= ResumeAttempts)
                    {
                        downloadState.StopAndShowError(entry.name + ": " + (versionChanged ? "서버 파일이 변경되었습니다." : error)
                            + "\n저장된 용량은 유지됩니다. 다시 접속하면 이어받습니다.");
                        yield break;
                    }
                    downloadPresenter.SetDownloadProgress(entry.name, (float)((double)offset / entry.size));
                    yield return new WaitForSecondsRealtime(Math.Min(10, failures));
                }
            }
            if (resumeCanceled) yield break;
            ++numberOfFilesDownloaded;
            downloadPresenter.SetFileDownloaded(entry.name);
            downloadPresenter.UpdateView(numberOfFilesDownloaded, numberOfFilesToDownload);
            yield return null;
        }
        serverConfiguration.AllFilesDownloaded = true;
        ServerConfigurationModel.SaveServerConfigurations();
        StateManager.GoToState<GameState>();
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
        resumeCanceled = true;
        if (resumeRequest != null)
        {
            resumeRequest.Abort();
            resumeRequest.Dispose();
            resumeRequest = null;
        }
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
