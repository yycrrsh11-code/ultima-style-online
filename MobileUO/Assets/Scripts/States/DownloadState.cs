using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using ClassicUO.Utility;
using UnityEngine;
using UnityEngine.Networking;

public class DownloadState : IState
{
    public List<string> FilesToDownload;
    public string ResourcePathForFilesToDownload;
    
    public static readonly List<string> NeededUoFileExtensions = new() {".def", ".mul", ".idx", ".uop", ".enu", ".kor", ".rle", ".txt"};
    public const string DefaultFileDownloadPort = "80";
    // The renderer probes the original Unicode font slots 0 through 19. The
    // confirmed file server contains slots 0 through 12; ask for only those
    // localization assets and let the listing filter out anything unavailable.
    private static readonly string[] KoreanLocalizationFiles = new[] {"Cliloc.kor", "Cliloc.enu"}
        .Concat(Enumerable.Range(0, 13).Select(index => "unifont" + (index == 0 ? "" : index.ToString()) + ".mul"))
        .ToArray();
    
    private readonly DownloadPresenter downloadPresenter;
    
    private ServerConfiguration serverConfiguration;
    private DownloaderBase downloader;
    private UnityWebRequest listingRequest;
    private bool isActive;
    private bool resumeOnButton;
    private const string H_REF_PATTERN = @"<a\shref=[^>]*>([^<]*)<\/a>";

    public DownloadState(DownloadPresenter downloadPresenter)
    {
        this.downloadPresenter = downloadPresenter;
        downloadPresenter.BackButtonPressed += OnBackButtonPressed;
        downloadPresenter.CellularWarningYesButtonPressed += OnCellularWarningYesButtonPressed;
        downloadPresenter.CellularWarningNoButtonPressed += OnCellularWarningNoButtonPressed;
    }

    private void OnCellularWarningYesButtonPressed()
    {
        downloadPresenter.ToggleCellularWarning(false);
        StartDirectoryDownloader();
    }
    
    private void OnCellularWarningNoButtonPressed()
    {
        downloadPresenter.ToggleCellularWarning(false);
        StateManager.GoToState<ServerConfigurationState>();
    }

    private void OnBackButtonPressed()
    {
        if (resumeOnButton && isActive)
        {
            resumeOnButton = false;
            downloader?.Dispose();
            downloader = null;
            downloadPresenter.ClearFileList();
            StartDirectoryDownloader();
            return;
        }
        StateManager.GoToState<ServerConfigurationState>();
    }

    public void Enter()
    {
        isActive = true;
        resumeOnButton = false;
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
        serverConfiguration = ServerConfigurationModel.ActiveConfiguration;
        if (serverConfiguration == null ||
            !int.TryParse(serverConfiguration.FileDownloadServerPort, out var port) ||
            port < 1 || port > 65535 ||
            string.IsNullOrWhiteSpace(serverConfiguration.FileDownloadServerUrl))
        {
            downloadPresenter.gameObject.SetActive(true);
            StopAndShowError("파일 다운로드 서버 설정이 올바르지 않습니다.");
            return;
        }
        Debug.Log($"Downloading files to {serverConfiguration.GetPathToSaveFiles()}");
        
        if (Application.isEditor && string.IsNullOrEmpty(serverConfiguration.ClientPathForUnityEditor) == false)
        {
            StateManager.GoToState<GameState>();
        }
        else if (IsUltimaStyleOnlineFileServer(serverConfiguration.FileDownloadServerUrl, port))
        {
            downloadPresenter.gameObject.SetActive(true);
            // Always compare the manifest, including after a completed installation.
            if (!serverConfiguration.AllFilesDownloaded && Application.internetReachability == NetworkReachability.ReachableViaCarrierDataNetwork)
                ShowCellularWarning();
            else
                StartDirectoryDownloader();
        }
        else if (serverConfiguration.AllFilesDownloaded)
        {
            CheckForMissingKoreanFiles(port);
        }
        else
        {
            downloadPresenter.gameObject.SetActive(true);

            //Figure out what kind of downloader we should use
            if (serverConfiguration.FileDownloadServerUrl.ToLowerInvariant().Contains(".zip"))
            {
                downloader = new ZipDownloader();
                downloader.Initialize(this, serverConfiguration, downloadPresenter);
            }
            else if (serverConfiguration.FileDownloadServerUrl.ToLowerInvariant().Contains("uooutlands.com"))
            {
                downloader = new OutlandsDownloader();
                downloader.Initialize(this, serverConfiguration, downloadPresenter);
            }
            else if (serverConfiguration.FileDownloadServerUrl.ToLowerInvariant().Contains("uorenaissance.com"))
            {
                downloader = new OldRenaissanceDownloader();
                downloader.Initialize(this, serverConfiguration, downloadPresenter);
            }
            else if (serverConfiguration.FileDownloadServerUrl.ToLowerInvariant().Contains("uorenn.com"))
            {
                downloader = new RenaissanceDownloader();
                downloader.Initialize(this, serverConfiguration, downloadPresenter);
            }
            else
            {
                //Get list of files to download from server
                var uri = GetUri(serverConfiguration.FileDownloadServerUrl, port);
                var request = UnityWebRequest.Get(uri);
                listingRequest = request;
                // Allow mobile network transitions and slow initial connections.
                request.timeout = 30;
                request.SendWebRequest().completed += operation =>
                {
                    if (!isActive || listingRequest != request)
                        return;

                    listingRequest = null;
                    try
                    {
                        if (request.result != UnityWebRequest.Result.Success)
                        {
                            StopAndShowError($"Error while making initial request to server: {request.error}");
                            return;
                        }

                        FilesToDownload = ParseFileList(request);
                        FilesToDownload.RemoveAll(file => string.IsNullOrEmpty(file) ||
                            NeededUoFileExtensions.Any(file.Contains) == false ||
                            file != Path.GetFileName(file) || file.Contains("/") || file.Contains("\\"));
                        SetFileListAndDownload(FilesToDownload);
                    }
                    catch (Exception exception)
                    {
                        StopAndShowError($"Could not read file list: {exception.Message}");
                    }
                    finally
                    {
                        request.Dispose();
                    }
                };
            }
        }
    }

    public void SetFileListAndDownload(List<string> filesList, string resourcePathForFilesToDownload = null)
    {
        FilesToDownload = filesList;
        ResourcePathForFilesToDownload = resourcePathForFilesToDownload;

        //Check that some of the essential UO files exist
        var hasAnimationFiles = UtilityMethods.EssentialUoFilesExist(FilesToDownload);
                    
        if (FilesToDownload.Count == 0 || hasAnimationFiles == false)
        {
            var error = "Download directory does not contain UO files such as anim.mul or animationFrame1.uop";
            StopAndShowError(error);
            return;
        }

        if (Application.internetReachability == NetworkReachability.ReachableViaCarrierDataNetwork)
        {
            ShowCellularWarning();
        }
        else
        {
            StartDirectoryDownloader();
        }
    }

    private void CheckForMissingKoreanFiles(int port)
    {
        var dataPath = serverConfiguration.GetPathToSaveFiles();
        var missing = new List<string>();
        var invalidInstalledFiles = new List<string>();
        var hasInvalidInstalledFile = false;
        foreach (var file in KoreanLocalizationFiles)
        {
            var path = Path.Combine(dataPath, file);
            try
            {
                DirectoryDownloader.RestoreInterruptedLocalizationInstall(path);
            }
            catch (Exception exception)
            {
                downloadPresenter.gameObject.SetActive(true);
                StopAndShowError($"한국어 파일 복구에 실패했습니다: {exception.Message}");
                return;
            }
            if (!File.Exists(path))
            {
                missing.Add(file);
            }
            else if (!ValidateInstalledLocalizationFile(file, path))
            {
                Debug.LogWarning($"Installed localization file failed integrity checks; requesting a verified replacement: {file}");
                hasInvalidInstalledFile = true;
                invalidInstalledFiles.Add(file);
                missing.Add(file);
            }
        }

        if (missing.Count == 0 || !IsUltimaStyleOnlineFileServer(serverConfiguration.FileDownloadServerUrl, port))
        {
            StateManager.GoToState<GameState>();
            return;
        }

        var request = UnityWebRequest.Get(GetUri(serverConfiguration.FileDownloadServerUrl, port));
        listingRequest = request;
        request.timeout = 30;
        request.SendWebRequest().completed += operation =>
        {
            if (!isActive || listingRequest != request)
                return;

            listingRequest = null;
            try
            {
                if (request.result != UnityWebRequest.Result.Success)
                {
                    if (hasInvalidInstalledFile)
                        StopAndShowError($"손상된 한국어 파일을 다시 받을 수 없습니다: {request.error}");
                    else
                        StateManager.GoToState<GameState>();
                    return;
                }

                var available = ParseFileList(request);
                var filesToFetch = missing
                    .Where(file => available.Any(remote => string.Equals(Path.GetFileName(remote), file, StringComparison.OrdinalIgnoreCase)))
                    .ToList();

                if (invalidInstalledFiles.Any(file => !filesToFetch.Contains(file)))
                {
                    StopAndShowError("손상된 한국어 파일을 서버에서 찾을 수 없습니다.");
                    return;
                }

                if (filesToFetch.Count == 0)
                {
                    Debug.LogWarning("File server listing did not advertise the missing Korean Cliloc or Unicode font files.");
                    if (hasInvalidInstalledFile)
                        StopAndShowError("손상된 한국어 파일이 서버 목록에 없습니다.");
                    else
                        StateManager.GoToState<GameState>();
                    return;
                }

                SetLocalizationFilesAndDownload(filesToFetch);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Could not read Korean file list: {exception.Message}");
                if (hasInvalidInstalledFile)
                    StopAndShowError($"손상된 한국어 파일 목록을 읽을 수 없습니다: {exception.Message}");
                else
                    StateManager.GoToState<GameState>();
            }
            finally
            {
                request.Dispose();
            }
        };
    }

    internal static bool IsUltimaStyleOnlineFileServer(string serverUrl, int port)
    {
        var address = serverUrl.IndexOf("://", StringComparison.Ordinal) >= 0 ? serverUrl : "http://" + serverUrl;
        return Uri.TryCreate(address, UriKind.Absolute, out var uri)
            && string.Equals(uri.Host, "210.204.157.145", StringComparison.OrdinalIgnoreCase)
            && port == 8080;
    }

    private static List<string> ParseFileList(UnityWebRequest request)
    {
        var headers = request.GetResponseHeaders();
        if (headers != null && headers.TryGetValue("Content-Type", out var contentType)
            && contentType.IndexOf("application/json", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            try
            {
                return Newtonsoft.Json.JsonConvert.DeserializeObject<List<string>>(request.downloadHandler.text) ?? new List<string>();
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"Could not parse file server JSON listing: {exception.Message}");
                return new List<string>();
            }
        }

        return Regex.Matches(request.downloadHandler.text ?? string.Empty, H_REF_PATTERN, RegexOptions.IgnoreCase)
            .Cast<Match>()
            .Select(match => match.Groups[1].Value)
            .ToList();
    }

    private void SetLocalizationFilesAndDownload(List<string> files)
    {
        FilesToDownload = files;
        ResourcePathForFilesToDownload = null;
        downloadPresenter.gameObject.SetActive(true);
        if (Application.internetReachability == NetworkReachability.ReachableViaCarrierDataNetwork)
        {
            ShowCellularWarning();
        }
        else
        {
            StartDirectoryDownloader();
        }
    }

    public static bool IsKoreanLocalizationFile(string fileName)
    {
        return KoreanLocalizationFiles.Any(file => string.Equals(file, Path.GetFileName(fileName), StringComparison.OrdinalIgnoreCase));
    }

    public bool ValidateLocalizationFile(string fileName, string path)
    {
        try
        {
            if (fileName.EndsWith(".kor", StringComparison.OrdinalIgnoreCase)
                || fileName.EndsWith(".enu", StringComparison.OrdinalIgnoreCase))
            {
                return ValidateCliloc(path);
            }

            return ValidateUnicodeFont(path);
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"Localization data failed validation ({fileName}): {exception.Message}");
            return false;
        }
    }

    public bool ValidateInstalledLocalizationFile(string fileName, string path)
    {
        var checksumPath = path + ".sha256";
        if (File.Exists(checksumPath))
        {
            return ValidateLocalizationFile(fileName, path) &&
                string.Equals(ComputeSha256(path), File.ReadAllText(checksumPath, Encoding.ASCII).Trim(), StringComparison.OrdinalIgnoreCase);
        }

        if (!ValidateLocalizationFile(fileName, path))
        {
            return false;
        }

        RecordLocalizationChecksum(path);
        return true;
    }

    public static string ComputeSha256(string path)
    {
        using (var sha256 = System.Security.Cryptography.SHA256.Create())
        {
            return BitConverter.ToString(sha256.ComputeHash(File.ReadAllBytes(path)))
                .Replace("-", string.Empty).ToLowerInvariant();
        }
    }

    public static void RecordLocalizationChecksum(string path)
    {
        File.WriteAllText(path + ".sha256", ComputeSha256(path), Encoding.ASCII);
    }

    private static bool ValidateCliloc(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length < 6)
        {
            return false;
        }

        if (bytes[3] == 0x8E)
        {
            bytes = BwtDecompress.Decompress(bytes);
        }

        int offset = 6;
        int records = 0;
        var strictUtf8 = new UTF8Encoding(false, true);
        while (offset < bytes.Length)
        {
            if (offset + 7 > bytes.Length)
            {
                return false;
            }

            int length = BitConverter.ToUInt16(bytes, offset + 5);
            offset += 7;
            if (offset + length > bytes.Length)
            {
                return false;
            }

            strictUtf8.GetString(bytes, offset, length);
            offset += length;
            records++;
        }

        return records > 0 && offset == bytes.Length;
    }

    private static bool ValidateUnicodeFont(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        const int tableLength = 0x10000 * 4;
        if (bytes.Length <= tableLength)
        {
            return false;
        }

        bool foundGlyph = false;
        for (int index = 0; index < 0x10000; index++)
        {
            int lookup = BitConverter.ToInt32(bytes, index * 4);
            if (lookup == 0)
            {
                continue;
            }

            if (lookup < tableLength || lookup + 4 > bytes.Length)
            {
                return false;
            }

            int width = (sbyte)bytes[lookup + 2];
            int height = (sbyte)bytes[lookup + 3];
            if (width <= 0 || height <= 0)
            {
                return false;
            }

            int bitmapLength = ((width + 7) / 8) * height;
            if (lookup + 4L + bitmapLength > bytes.Length)
            {
                return false;
            }

            foundGlyph = true;
        }

        return foundGlyph;
    }

    private void StartDirectoryDownloader()
    {
        resumeOnButton = false;
        if (int.TryParse(serverConfiguration.FileDownloadServerPort, out int port) && IsUltimaStyleOnlineFileServer(serverConfiguration.FileDownloadServerUrl, port))
            downloadPresenter.PrepareResourceDownload();
        downloader = new DirectoryDownloader();
        try
        {
            downloader.Initialize(this, serverConfiguration, downloadPresenter);
        }
        catch (Exception ex)
        {
            Debug.LogException(ex);
            StopAndShowError("다운로드 시작 실패: " + ex.Message);
        }
    }

    private void ShowCellularWarning()
    {
        downloadPresenter.ToggleCellularWarning(true);
    }

    public static Uri GetUri(string serverUrl, int port, string fileName = null)
    {
        var httpPort = port == 80;
        var httpsPort = port == 443;
        var defaultPort = httpPort || httpsPort;
        var scheme = httpsPort ? "https" : "http";
        var serverUrlWithoutHttp = serverUrl.Replace("http://", "");
        serverUrlWithoutHttp = serverUrlWithoutHttp.Replace("https://", "");
        var uriBuilder = new UriBuilder(scheme, serverUrlWithoutHttp, defaultPort ? - 1 : port, fileName);
        return uriBuilder.Uri;
    }

    public void StopAndShowError(string error)
    {
        Debug.LogError(error);
        //Stop downloads
        resumeOnButton = serverConfiguration != null && downloader is DirectoryDownloader &&
            int.TryParse(serverConfiguration.FileDownloadServerPort, out int port) &&
            IsUltimaStyleOnlineFileServer(serverConfiguration.FileDownloadServerUrl, port);
        downloadPresenter.ClearFileList();
        downloadPresenter.ShowError(error, resumeOnButton);
    }

    public void Exit()
    {
        isActive = false;
        resumeOnButton = false;
        listingRequest?.Abort();
        listingRequest?.Dispose();
        listingRequest = null;
        Screen.sleepTimeout = SleepTimeout.SystemSetting;
        
        downloader?.Dispose();
        downloader = null;
        downloadPresenter.ClearFileList();
        downloadPresenter.gameObject.SetActive(false);
        
        FilesToDownload = null;
        serverConfiguration = null;
    }
}
