using System;
using System.Collections;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

// Optional, fail-open update gate before the existing resource downloader/login.
public sealed class ApkUpdateGate : MonoBehaviour
{
    private const string Package = "com.yycrrsh11.ultimastyleonline";
    private const string ReleaseRoot = "https://github.com/yycrrsh11-code/ultima-style-online/releases/";
    private const string Asset = "UltimaStyleOnline.apk";
    private const long MaxApk = 1073741824L;
    private const int ApkChunkBytes = 4 * 1024 * 1024;
    private string PartialPath => apkPath + ".resume-" + release.sha256.ToLowerInvariant() + ".part";
    private string ChunkPath => apkPath + ".resume.chunk";
    private static bool checkedThisLaunch;
    private Action continuation;
    private Manifest release;
    private string stage = "checking", message = "새 버전을 확인하고 있습니다.";
    private string apkPath;
    private UnityWebRequest active;
    private Font font;
    private bool finished;
    private float progress;
    private long installedCode;

    [Serializable]
    private sealed class Manifest
    {
        public int schema;
        public string packageName;
        public long versionCode;
        public string versionName;
        public string tag;
        public long sizeBytes;
        public string sha256;
    }

    public static bool Begin(Action next)
    {
#if UNITY_ANDROID && !UNITY_EDITOR
        if (checkedThisLaunch || Application.identifier != Package) return false;
        checkedThisLaunch = true;
        var gate = new GameObject("UltimaApkUpdateGate").AddComponent<ApkUpdateGate>();
        gate.continuation = next;
        gate.font = Resources.Load<Font>("Fonts/UltimaKoreanUI-Regular");
        gate.StartCoroutine(gate.Check());
        return true;
#else
        return false;
#endif
    }

    private string Native(string method, params object[] args)
    {
        using (var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
        using (var activity = unity.GetStatic<AndroidJavaObject>("currentActivity"))
        using (var bridge = new AndroidJavaClass("com.yycrrsh11.ultima.updates.UpdateBridge"))
        {
            var full = new object[args.Length + 1];
            full[0] = activity;
            Array.Copy(args, 0, full, 1, args.Length);
            return bridge.CallStatic<string>(method, full);
        }
    }

    private IEnumerator Check()
    {
        // Yield once so BootState.Enter has returned before we advance it.
        yield return null;
        try
        {
            installedCode = long.Parse(Native("installedVersion"));
            apkPath = Native("cachePath");
            if (string.IsNullOrEmpty(apkPath)) throw new IOException("No cache path");
            DeleteFile();
        }
        catch (Exception ex)
        {
            Debug.LogWarning("APK update unavailable: " + ex.Message);
            Finish();
            yield break;
        }
        using (var req = UnityWebRequest.Get(ReleaseRoot + "latest/download/update.json"))
        {
            active = req;
            req.timeout = 8;
            req.redirectLimit = 5;
            var operation = req.SendWebRequest();
            float deadline = Time.realtimeSinceStartup + 10f;
            while (!operation.isDone)
            {
                if (finished || Time.realtimeSinceStartup > deadline || req.downloadedBytes > 65536)
                {
                    req.Abort();
                    break;
                }
                yield return null;
            }
            active = null;
            if (finished) yield break;
            if (req.result != UnityWebRequest.Result.Success || req.downloadedBytes > 65536)
            {
                Debug.Log("APK update manifest not available; continuing normal startup.");
                Finish();
                yield break;
            }
            try { release = JsonUtility.FromJson<Manifest>(req.downloadHandler.text); }
            catch (Exception ex) { Debug.LogWarning("Invalid update manifest: " + ex.Message); }
        }
        if (!Valid(release) || release.versionCode <= installedCode)
        {
            Finish();
            yield break;
        }
        stage = "offer";
        message = "새 버전 " + release.versionName + " / " + (release.sizeBytes / 1048576.0).ToString("0.0") + " MB";
    }

    private static bool Valid(Manifest m)
    {
        return m != null && m.schema == 1 && m.packageName == Package &&
            m.versionCode > 0 && m.versionCode <= 2100000000 &&
            m.sizeBytes > 0 && m.sizeBytes <= MaxApk &&
            !string.IsNullOrEmpty(m.versionName) && m.versionName.Length <= 40 &&
            Regex.IsMatch(m.versionName, @"^[A-Za-z0-9.+_-]+$") &&
            !string.IsNullOrEmpty(m.tag) && Regex.IsMatch(m.tag, @"^apk-[0-9]+$") &&
            m.tag == "apk-" + m.versionCode.ToString(System.Globalization.CultureInfo.InvariantCulture) &&
            !string.IsNullOrEmpty(m.sha256) && Regex.IsMatch(m.sha256, @"\A[0-9a-fA-F]{64}\z");
    }

    private void StartDownload()
    {
        try
        {
            // Keep only the partial file for this manifest's exact content identity.
            string partial = PartialPath;
            foreach (string old in Directory.GetFiles(Path.GetDirectoryName(apkPath), Path.GetFileName(apkPath) + ".resume-*.part"))
                if (!string.Equals(old, partial, StringComparison.Ordinal)) File.Delete(old);
            if (File.Exists(ChunkPath)) File.Delete(ChunkPath);
            long offset = 0;
            if (File.Exists(partial))
            {
                // An interrupted append can leave an incomplete chunk. Retain
                // only fully committed chunks, except a completed APK awaiting verification.
                long length = new FileInfo(partial).Length;
                offset = length > release.sizeBytes ? 0 : length == release.sizeBytes ? length : length / ApkChunkBytes * ApkChunkBytes;
                if (length != offset)
                    using (var output = new FileStream(partial, FileMode.Open, FileAccess.Write))
                        output.SetLength(offset);
            }
            long remaining = release.sizeBytes - offset;
            if (long.Parse(Native("freeBytes")) < remaining + Math.Min(remaining, ApkChunkBytes) + 64L * 1024 * 1024)
            {
                stage = "offer";
                message = "저장 공간이 부족합니다. 공간을 확보한 후 다시 시도해 주세요.";
                return;
            }
            DeleteFile();
        }
        catch (Exception ex) { Fail("다운로드 준비 실패", ex); return; }
        stage = "download";
        progress = File.Exists(PartialPath) ? Mathf.Clamp01((float)((double)new FileInfo(PartialPath).Length / release.sizeBytes)) : 0;
        StartCoroutine(Download());
    }

    private IEnumerator Download()
    {
        string partial = PartialPath;
        string chunk = ChunkPath;
        string url = ReleaseRoot + "download/" + release.tag + "/" + Asset;
        while (!finished)
        {
            long offset = File.Exists(partial) ? new FileInfo(partial).Length : 0;
            if (offset == release.sizeBytes) break;
            long end = Math.Min(release.sizeBytes - 1, offset + ApkChunkBytes - 1);
            long count = end - offset + 1;
            UnityWebRequest req;
            try
            {
                if (File.Exists(chunk)) File.Delete(chunk);
                req = new UnityWebRequest(url, "GET");
                req.downloadHandler = new DownloadHandlerFile(chunk) { removeFileOnAbort = true };
                req.SetRequestHeader("Range", "bytes=" + offset + "-" + end);
                req.timeout = 1200;
                req.redirectLimit = 5;
            }
            catch (Exception ex) { Fail("다운로드 준비 실패", ex); yield break; }

            bool validChunk = false;
            bool completeResponse = false;
            using (req)
            {
                active = req;
                var operation = req.SendWebRequest();
                while (!operation.isDone)
                {
                    if (finished || req.downloadedBytes > (ulong)release.sizeBytes)
                    {
                        req.Abort();
                        break;
                    }
                    long baseOffset = req.responseCode == 200 ? 0 : offset;
                    progress = Mathf.Clamp01((float)((baseOffset + (double)req.downloadedBytes) / release.sizeBytes));
                    message = "업데이트 다운로드 중 " + (progress * 100).ToString("0") + "%";
                    yield return null;
                }
                active = null;
                if (finished) yield break;
                if (req.result == UnityWebRequest.Result.Success && File.Exists(chunk))
                {
                    long length = new FileInfo(chunk).Length;
                    string expectedRange = "bytes " + offset + "-" + end + "/" + release.sizeBytes;
                    validChunk = req.responseCode == 206 && length == count
                        && string.Equals(req.GetResponseHeader("Content-Range"), expectedRange, StringComparison.Ordinal);
                    // Some release/CDN servers ignore Range. A complete 200
                    // response can still be verified, but must never be appended.
                    completeResponse = req.responseCode == 200 && length == release.sizeBytes;
                }
            }

            if (!validChunk && !completeResponse)
            {
                Fail("다운로드가 중단되었습니다. 다시 누르면 받은 부분부터 이어받습니다.");
                yield break;
            }
            try
            {
                if (completeResponse)
                {
                    if (File.Exists(partial)) File.Delete(partial);
                    File.Move(chunk, partial);
                }
                else
                {
                    using (var input = File.OpenRead(chunk))
                    using (var output = new FileStream(partial, FileMode.OpenOrCreate, FileAccess.Write))
                    {
                        if (output.Length != offset) throw new IOException("Partial size changed");
                        output.Position = offset;
                        input.CopyTo(output);
                        output.Flush();
                    }
                    File.Delete(chunk);
                }
            }
            catch (Exception ex) { Fail("다운로드 저장 실패. 다시 시도해 주세요.", ex); yield break; }
            progress = Mathf.Clamp01((float)((double)new FileInfo(partial).Length / release.sizeBytes));
        }
        if (finished) yield break;

        stage = "verify";
        message = "다운로드 파일 및 서명을 확인하고 있습니다.";
        string file = partial;
        long expected = release.sizeBytes;
        string hash = release.sha256;
        Task<bool> verify = Task.Run(() =>
        {
            try
            {
                if (new FileInfo(file).Length != expected) return false;
                using (var input = File.OpenRead(file))
                using (var sha = SHA256.Create())
                {
                    string actual = BitConverter.ToString(sha.ComputeHash(input)).Replace("-", "");
                    return string.Equals(actual, hash, StringComparison.OrdinalIgnoreCase);
                }
            }
            catch { return false; }
        });
        while (!verify.IsCompleted) yield return null;
        if (finished) yield break;
        if (verify.IsFaulted || !verify.Result)
        {
            try { if (File.Exists(partial)) File.Delete(partial); }
            catch (Exception ex) { Debug.LogWarning("Invalid APK partial cleanup: " + ex.Message); }
            Fail("파일 검증 실패. 설치하지 않았습니다.");
            yield break;
        }
        try
        {
            DeleteFile();
            File.Move(partial, apkPath);
            string result = Native("verifyArchive", release.versionCode);
            if (result != "ok") { Fail("패키지 또는 서명이 일치하지 않습니다. 설치하지 않았습니다."); yield break; }
        }
        catch (Exception ex) { Fail("APK 확인 실패", ex); yield break; }
        stage = "ready";
        message = "파일 검증 완료. 설치를 누르면 Android 설치 화면으로 이동합니다.";
    }

    private void Install()
    {
        try
        {
            string result = Native("requestInstall", release.versionCode);
            if (result == "permission") message = "이 앱의 출처 허용을 켠 뒤 돌아와 설치를 다시 누르세요.";
            else if (result == "started")
            {
                stage = "installer";
                message = "Android 설치 화면에서 확인하세요. 취소했다면 다시 설치할 수 있습니다.";
            }
            else Fail("설치 요청이 거부되었습니다.");
        }
        catch (Exception ex) { Fail("설치 요청 실패", ex); }
    }

    private void Fail(string reason, Exception ex = null)
    {
        if (ex != null) Debug.LogWarning("APK update: " + ex.Message);
        DeleteFile();
        stage = "offer";
        message = reason;
    }

    private void DeleteFile()
    {
        if (string.IsNullOrEmpty(apkPath)) return;
        try { if (File.Exists(apkPath)) File.Delete(apkPath); }
        catch (Exception ex) { Debug.LogWarning("APK cache cleanup: " + ex.Message); }
    }

    private void Finish()
    {
        if (finished) return;
        finished = true;
        if (active != null) active.Abort();
        // The installer may still be reading this file. Clean it at the next launch instead.
        if (stage != "installer" && stage != "ready") DeleteFile();
        var next = continuation;
        continuation = null;
        Destroy(gameObject);
        next?.Invoke();
    }

    private void OnDestroy()
    {
        if (active != null) active.Abort();
    }

    private void OnGUI()
    {
        if (finished) return;
        GUI.depth = -10000;
        float scale = Mathf.Min(Screen.width / 440f, Screen.height / 300f);
        var oldMatrix = GUI.matrix;
        GUI.matrix = Matrix4x4.TRS(new Vector3((Screen.width - 440 * scale) / 2, (Screen.height - 300 * scale) / 2, 0),
            Quaternion.identity, new Vector3(scale, scale, 1));
        var oldColor = GUI.color;
        GUI.color = new Color(0.16f, 0.13f, 0.10f, 1);
        GUI.DrawTexture(new Rect(0, 0, 440, 300), Texture2D.whiteTexture);
        GUI.color = Color.white;
        var title = new GUIStyle(GUI.skin.label) { font = font, fontSize = 23, alignment = TextAnchor.MiddleCenter };
        var label = new GUIStyle(GUI.skin.label) { font = font, fontSize = 16, wordWrap = true, alignment = TextAnchor.MiddleCenter };
        var button = new GUIStyle(GUI.skin.button) { font = font, fontSize = 17 };
        GUI.Label(new Rect(12, 12, 416, 44), "Ultima Style Online", title);
        GUI.Label(new Rect(18, 58, 404, 104), message, label);
        if (stage == "download")
        {
            GUI.Box(new Rect(24, 170, 392, 12), "");
            GUI.color = new Color(0.36f, 0.7f, 0.4f, 1);
            GUI.DrawTexture(new Rect(24, 170, 392 * progress, 12), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }
        if (stage == "offer" && GUI.Button(new Rect(24, 194, 392, 44), "업데이트 다운로드 / 이어받기", button)) StartDownload();
        if ((stage == "ready" || stage == "installer") && GUI.Button(new Rect(24, 194, 392, 44), "설치", button)) Install();
        if (stage != "verify" && GUI.Button(new Rect(24, 244, 392, 42), stage == "download" ? "취소하고 게임 시작" : "지금은 게임 시작", button)) Finish();
        GUI.color = oldColor;
        GUI.matrix = oldMatrix;
    }
}
