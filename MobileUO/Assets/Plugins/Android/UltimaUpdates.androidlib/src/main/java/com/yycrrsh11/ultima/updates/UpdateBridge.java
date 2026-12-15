package com.yycrrsh11.ultima.updates;

import android.app.Activity;
import android.content.ClipData;
import android.content.Intent;
import android.content.pm.PackageInfo;
import android.content.pm.PackageManager;
import android.content.pm.Signature;
import android.net.Uri;
import android.os.Build;
import android.provider.Settings;
import java.io.File;
import java.util.Arrays;
import java.util.HashSet;

public final class UpdateBridge {
    private static final String PACKAGE = "com.yycrrsh11.ultimastyleonline";
    static final String FILE = "ultima-verified-update.apk";
    static File file(android.content.Context context) {
        // App-private files survive normal Android cache eviction.
        File directory = new File(context.getFilesDir(), "apk-updates");
        if (!directory.isDirectory() && !directory.mkdirs() && !directory.isDirectory())
            throw new IllegalStateException("Cannot create update directory");
        return new File(directory, FILE);
    }
    private static long code(PackageInfo p) {
        return Build.VERSION.SDK_INT >= 28 ? p.getLongVersionCode() : p.versionCode;
    }
    private static int flags() {
        return Build.VERSION.SDK_INT >= 28 ? PackageManager.GET_SIGNING_CERTIFICATES : PackageManager.GET_SIGNATURES;
    }
    private static Signature[] signers(PackageInfo p) {
        if (Build.VERSION.SDK_INT >= 28) return p.signingInfo == null ? null : p.signingInfo.getApkContentsSigners();
        return p.signatures;
    }
    public static String installedVersion(Activity activity) throws Exception {
        return Long.toString(code(activity.getPackageManager().getPackageInfo(activity.getPackageName(), 0)));
    }
    public static String cachePath(Activity activity) { return file(activity).getAbsolutePath(); }
    public static String freeBytes(Activity activity) { return Long.toString(file(activity).getParentFile().getUsableSpace()); }
    public static String verifyArchive(Activity activity, long expectedCode) {
        try {
            if (!PACKAGE.equals(activity.getPackageName())) return "package";
            PackageManager pm = activity.getPackageManager();
            PackageInfo current = pm.getPackageInfo(PACKAGE, flags());
            PackageInfo next = pm.getPackageArchiveInfo(file(activity).getAbsolutePath(), flags());
            if (next == null || !PACKAGE.equals(next.packageName) || code(next) != expectedCode || code(next) <= code(current)) return "version";
            Signature[] a = signers(current), b = signers(next);
            if (a == null || b == null || a.length == 0 || b.length == 0 ||
                !new HashSet<Signature>(Arrays.asList(a)).equals(new HashSet<Signature>(Arrays.asList(b)))) return "signature";
            return "ok";
        } catch (Exception e) { return "error"; }
    }
    public static String requestInstall(Activity activity, long expectedCode) {
        if (!"ok".equals(verifyArchive(activity, expectedCode))) return "invalid";
        try {
            if (Build.VERSION.SDK_INT >= 26 && !activity.getPackageManager().canRequestPackageInstalls()) {
                activity.startActivity(new Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES,
                    Uri.parse("package:" + activity.getPackageName())));
                return "permission";
            }
            Uri uri = Uri.parse("content://" + activity.getPackageName() + ".updates/apk");
            Intent intent = new Intent(Intent.ACTION_VIEW);
            intent.setDataAndType(uri, "application/vnd.android.package-archive");
            intent.setClipData(ClipData.newRawUri("Ultima update", uri));
            intent.addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
            activity.startActivity(intent);
            return "started";
        } catch (Exception e) { return "error"; }
    }
}
