#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

namespace VongNguyet.EditorTools
{
    /// <summary>
    /// Công cụ chụp màn hình Game View sạch cho Chương 4 báo cáo, xuất thẳng vào thư mục Report/Images/.
    /// Đặt trong Assets/Editor và bọc #if UNITY_EDITOR để tự động loại trừ khỏi mọi bản Build.
    /// </summary>
    public static class ReportScreenshotTool
    {
        private const string MenuRoot = "Tools/Report Screenshots/";
        private const string MenuCaptureMainMenu = MenuRoot + "Capture Hinh 4-1 (MainMenu)";
        private const string MenuCaptureHudDialogue = MenuRoot + "Capture Hinh 4-2 (HUD & Dialogue)";
        private const string MenuCaptureRadioTuner = MenuRoot + "Capture Hinh 4-3 (RadioTunerUI)";

        private const string FileHinh41 = "Hinh_4_1_ThucTe_MainMenu.png";
        private const string FileHinh42 = "Hinh_4_2_ThucTe_HUD_HoiThoai.png";
        private const string FileHinh43 = "Hinh_4_3_ThucTe_RadioTuner.png";

        [MenuItem(MenuCaptureMainMenu, true)]
        private static bool ValidateCaptureMainMenu() => Application.isPlaying;

        [MenuItem(MenuCaptureMainMenu, false, 1)]
        public static void CaptureMainMenu()
        {
            CaptureToReportImages(FileHinh41);
        }

        [MenuItem(MenuCaptureHudDialogue, true)]
        private static bool ValidateCaptureHudDialogue() => Application.isPlaying;

        [MenuItem(MenuCaptureHudDialogue, false, 2)]
        public static void CaptureHudDialogue()
        {
            CaptureToReportImages(FileHinh42);
        }

        [MenuItem(MenuCaptureRadioTuner, true)]
        private static bool ValidateCaptureRadioTuner() => Application.isPlaying;

        [MenuItem(MenuCaptureRadioTuner, false, 3)]
        public static void CaptureRadioTuner()
        {
            CaptureToReportImages(FileHinh43);
        }

        private static void CaptureToReportImages(string fileName)
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("[ReportScreenshotTool] Chỉ có thể chụp màn hình Game View khi đang chạy Play Mode.");
                return;
            }

            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string outputDir = Path.Combine(projectRoot, "Report", "Images");
            if (!Directory.Exists(outputDir))
            {
                Directory.CreateDirectory(outputDir);
            }

            string fullPath = Path.Combine(outputDir, fileName);
            ScreenCapture.CaptureScreenshot(fullPath);

            Debug.Log($"[ReportScreenshotTool] Đã ghi yêu cầu chụp Game View (sẽ lưu xong vào cuối frame): {fullPath}");
        }
    }
}
#endif
