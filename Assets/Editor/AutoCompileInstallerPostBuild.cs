#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
#if UNITY_EDITOR_WIN
using Microsoft.Win32;
#endif
using Debug = UnityEngine.Debug;

/// <summary>
/// Tự động gọi Inno Setup Compiler (ISCC.exe) để biên dịch bộ cài Builds/VongNguyet_Installer.iss
/// ngay sau khi Unity Build Windows hoàn tất thành công.
/// Hỗ trợ bật/tắt qua menu có dấu tick (EditorPrefs), biên dịch thủ công (Compile Installer Now)
/// và tự dò đường dẫn ISCC.exe (EditorPrefs -> thư mục chuẩn -> Windows Registry).
/// </summary>
public sealed class AutoCompileInstallerPostBuild : IPostprocessBuildWithReport
{
    private const string MenuToggleAutoCompile = "Tools/Vọng Nguyệt/Auto Compile Installer On Build";
    private const string MenuCompileNow = "Tools/Vọng Nguyệt/Compile Installer Now";
    private const string MenuSetIsccPath = "Tools/Vọng Nguyệt/Set ISCC.exe Path...";

    private const string PrefKeyAutoCompile = "VongNguyet_AutoCompileInstallerOnBuild";
    private const string PrefKeyIsccPath = "VongNguyet_InnoSetup_IsccPath";

    private const string RelativeIssPath = "Builds/VongNguyet_Installer.iss";
    private const string RelativeInstallersDir = "Builds/Installers";

    private static readonly string[] CommonIsccPaths =
    {
        @"C:\Program Files (x86)\Inno Setup 6\ISCC.exe",
        @"C:\Program Files\Inno Setup 6\ISCC.exe",
        @"C:\Program Files (x86)\Inno Setup 5\ISCC.exe",
        @"C:\Program Files\Inno Setup 5\ISCC.exe"
    };

    private static readonly string[] RegistryUninstallSubKeys =
    {
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1",
        @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1",
        @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 5_is1",
        @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 5_is1"
    };

    public int callbackOrder => 100;

    private static bool IsAutoCompileEnabled
    {
        get => EditorPrefs.GetBool(PrefKeyAutoCompile, true);
        set => EditorPrefs.SetBool(PrefKeyAutoCompile, value);
    }

    // ================= MENU TIỆN ÍCH TRÊN THANH CÔNG CỤ UNITY =================

    [MenuItem(MenuToggleAutoCompile, false, 200)]
    private static void ToggleAutoCompileMenu()
    {
        bool nextState = !IsAutoCompileEnabled;
        IsAutoCompileEnabled = nextState;
        Menu.SetChecked(MenuToggleAutoCompile, nextState);
        Debug.Log($"[AutoCompileInstaller] Tự động biên dịch bộ cài sau khi Build Windows: {(nextState ? "BẬT" : "TẮT")}.");
    }

    [MenuItem(MenuToggleAutoCompile, true)]
    private static bool ValidateToggleAutoCompileMenu()
    {
        Menu.SetChecked(MenuToggleAutoCompile, IsAutoCompileEnabled);
        return true;
    }

    [MenuItem(MenuCompileNow, false, 201)]
    public static void CompileInstallerNowMenu()
    {
        CompileInstaller(revealOnSuccess: true);
    }

    [MenuItem(MenuSetIsccPath, false, 202)]
    private static void SetIsccPathMenu()
    {
        string current = EditorPrefs.GetString(PrefKeyIsccPath, string.Empty);
        string initialDir = !string.IsNullOrEmpty(current) && File.Exists(current)
            ? Path.GetDirectoryName(current)
            : @"C:\Program Files (x86)";

        string selected = EditorUtility.OpenFilePanel("Chọn tệp Inno Setup Compiler (ISCC.exe)", initialDir, "exe");
        if (string.IsNullOrEmpty(selected))
        {
            return;
        }

        if (!File.Exists(selected))
        {
            Debug.LogWarning($"[AutoCompileInstaller] Đường dẫn không tồn tại: {selected}");
            return;
        }

        EditorPrefs.SetString(PrefKeyIsccPath, selected);
        Debug.Log($"[AutoCompileInstaller] Đã lưu đường dẫn ISCC.exe: {selected}");
    }

    // ================= HOOK SAU KHI UNITY BUILD HOÀN TẤT =================

    public void OnPostprocessBuild(BuildReport report)
    {
        if (report == null)
        {
            return;
        }

        if (!IsAutoCompileEnabled)
        {
            return;
        }

        BuildTarget platform = report.summary.platform;
        if (platform != BuildTarget.StandaloneWindows && platform != BuildTarget.StandaloneWindows64)
        {
            return;
        }

        if (report.summary.result != BuildResult.Succeeded)
        {
            return;
        }

        CompileInstaller(revealOnSuccess: true);
    }

    // ================= LÕI BIÊN DỊCH INNO SETUP (DRY) =================

    public static bool CompileInstaller(bool revealOnSuccess)
    {
        string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string issFullPath = Path.Combine(projectRoot, RelativeIssPath);

        if (!File.Exists(issFullPath))
        {
            Debug.LogWarning($"[AutoCompileInstaller] Không tìm thấy tệp kịch bản Inno Setup tại '{issFullPath}'. Bỏ qua bước đóng gói bộ cài.");
            return false;
        }

        string isccPath = ResolveIsccExecutablePath();
        if (string.IsNullOrEmpty(isccPath))
        {
            Debug.LogWarning(
                "[AutoCompileInstaller] Không tìm thấy Inno Setup Compiler (ISCC.exe) trên máy. " +
                "Hãy cài Inno Setup 6 hoặc chọn đường dẫn thủ công qua menu 'Tools/Vọng Nguyệt/Set ISCC.exe Path...'."
            );
            return false;
        }

        Debug.Log($"[AutoCompileInstaller] Đang biên dịch bộ cài bằng ISCC.exe: '{issFullPath}'...");

        StringBuilder stdErrBuilder = new StringBuilder();
        string stdOut = string.Empty;
        int exitCode = -1;

        try
        {
            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = isccPath,
                Arguments = $"\"{issFullPath}\"",
                WorkingDirectory = Path.GetDirectoryName(issFullPath) ?? projectRoot,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };

            using (Process proc = new Process { StartInfo = startInfo })
            {
                proc.ErrorDataReceived += (_, e) =>
                {
                    if (!string.IsNullOrEmpty(e.Data))
                    {
                        stdErrBuilder.AppendLine(e.Data);
                    }
                };

                proc.Start();
                proc.BeginErrorReadLine();
                stdOut = proc.StandardOutput.ReadToEnd();
                proc.WaitForExit();
                exitCode = proc.ExitCode;
            }
        }
        catch (Exception ex)
        {
            Debug.LogError($"[AutoCompileInstaller] Lỗi khi khởi chạy ISCC.exe ('{isccPath}'): {ex.Message}");
            return false;
        }

        string stdErr = stdErrBuilder.ToString().Trim();
        if (exitCode == 0)
        {
            string installersDir = Path.Combine(projectRoot, RelativeInstallersDir);
            string newestExe = FindNewestInstallerExe(installersDir);
            string revealTarget = !string.IsNullOrEmpty(newestExe) ? newestExe : installersDir;

            Debug.Log(
                $"[AutoCompileInstaller] Biên dịch bộ cài Windows thành công! " +
                $"Đầu ra: '{revealTarget}'."
            );

            if (revealOnSuccess && (File.Exists(revealTarget) || Directory.Exists(revealTarget)))
            {
                EditorUtility.RevealInFinder(revealTarget);
            }

            return true;
        }

        StringBuilder errorReport = new StringBuilder();
        errorReport.AppendLine($"[AutoCompileInstaller] ISCC.exe thất bại (ExitCode = {exitCode}).");
        if (!string.IsNullOrWhiteSpace(stdErr))
        {
            errorReport.AppendLine("--- StandardError ---");
            errorReport.AppendLine(stdErr);
        }
        if (!string.IsNullOrWhiteSpace(stdOut))
        {
            errorReport.AppendLine("--- StandardOutput ---");
            errorReport.AppendLine(stdOut.Trim());
        }

        Debug.LogError(errorReport.ToString());
        return false;
    }

    // ================= TỰ ĐỘNG DÒ ĐƯỜNG DẪN ISCC.EXE =================

    private static string ResolveIsccExecutablePath()
    {
        // 1. Ưu tiên đường dẫn đã lưu thủ công trong EditorPrefs
        string savedPath = EditorPrefs.GetString(PrefKeyIsccPath, string.Empty);
        if (!string.IsNullOrEmpty(savedPath) && File.Exists(savedPath))
        {
            return savedPath;
        }

        // 2. Kiểm tra các thư mục cài đặt phổ biến của Inno Setup 6 & 5
        for (int i = 0; i < CommonIsccPaths.Length; i++)
        {
            if (File.Exists(CommonIsccPaths[i]))
            {
                return CommonIsccPaths[i];
            }
        }

        // Kiểm tra thư mục cài không cần quyền Admin (%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe)
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrEmpty(localAppData))
        {
            string perUserIscc = Path.Combine(localAppData, "Programs", "Inno Setup 6", "ISCC.exe");
            if (File.Exists(perUserIscc))
            {
                return perUserIscc;
            }
        }

        // 3. Tra cứu Windows Registry (Uninstall\Inno Setup 6_is1 / 5_is1)
#if UNITY_EDITOR_WIN
        string fromRegistry = TryFindIsccFromWindowsRegistry();
        if (!string.IsNullOrEmpty(fromRegistry))
        {
            return fromRegistry;
        }
#endif

        return string.Empty;
    }

#if UNITY_EDITOR_WIN
    private static string TryFindIsccFromWindowsRegistry()
    {
        RegistryKey[] roots = { Registry.LocalMachine, Registry.CurrentUser };
        for (int r = 0; r < roots.Length; r++)
        {
            for (int k = 0; k < RegistryUninstallSubKeys.Length; k++)
            {
                try
                {
                    using (RegistryKey key = roots[r].OpenSubKey(RegistryUninstallSubKeys[k]))
                    {
                        if (key == null) continue;
                        string installDir = key.GetValue("InstallLocation") as string;
                        if (string.IsNullOrWhiteSpace(installDir)) continue;

                        string candidate = Path.Combine(installDir.Trim().Trim('"'), "ISCC.exe");
                        if (File.Exists(candidate))
                        {
                            return candidate;
                        }
                    }
                }
                catch
                {
                    // Bỏ qua an toàn nếu khóa Registry bị giới hạn quyền đọc
                }
            }
        }

        return string.Empty;
    }
#endif

    private static string FindNewestInstallerExe(string installersDir)
    {
        if (!Directory.Exists(installersDir))
        {
            return string.Empty;
        }

        try
        {
            string[] files = Directory.GetFiles(installersDir, "*.exe", SearchOption.TopDirectoryOnly);
            string newestPath = string.Empty;
            DateTime newestTime = DateTime.MinValue;

            for (int i = 0; i < files.Length; i++)
            {
                DateTime wt = File.GetLastWriteTimeUtc(files[i]);
                if (wt > newestTime)
                {
                    newestTime = wt;
                    newestPath = files[i];
                }
            }

            return newestPath;
        }
        catch
        {
            return string.Empty;
        }
    }
}
#endif
