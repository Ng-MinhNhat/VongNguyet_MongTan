#if UNITY_EDITOR
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore;

/// <summary>
/// Công cụ Unity Editor kiểm tra (Audit) và sửa chữa chuẩn hóa toàn bộ TMP_FontAsset và TMP_Settings
/// thông qua Unity API nhằm phòng tránh triệt để lỗi IndexOutOfRangeException tại
/// TMP_MaterialManager.GetFallbackMaterial khi chạy Editor và khi đóng gói bản Build Windows.
/// </summary>
public static class AuditTMPFontsTool
{
    private const string MenuAuditOnly = "Tools/Vọng Nguyệt/Audit TMP Fonts (Report Only)";
    private const string MenuFixDynamic = "Tools/Vọng Nguyệt/Fix Dynamic TMP Fonts";

    private const int RecommendedMinAtlasSize = 1024;
    private const int UpgradedDynamicAtlasSize = 2048;

    [MenuItem(MenuAuditOnly, false, 210)]
    public static void AuditTmpFontsReportOnly()
    {
        RunAuditOrFix(applyFixes: false);
    }

    [MenuItem(MenuFixDynamic, false, 211)]
    public static void FixDynamicTmpFonts()
    {
        RunAuditOrFix(applyFixes: true);
    }

    private static void RunAuditOrFix(bool applyFixes)
    {
        StringBuilder report = new StringBuilder();
        string modeTitle = applyFixes ? "FIX DYNAMIC TMP FONTS" : "AUDIT TMP FONTS (REPORT ONLY)";
        report.AppendLine($"================ [{modeTitle}] ================");

        int issuesFound = 0;
        int issuesFixed = 0;
        int dynamicFontsCleared = 0;
        bool anyAssetDirty = false;

        // 1. Kiểm tra TMP_Settings (defaultFontAsset & fallbackFontAssets)
        TMP_Settings settings = TMP_Settings.instance;
        if (settings == null)
        {
            issuesFound++;
            report.AppendLine("[LỖI] Không tìm thấy TMP_Settings.instance trong dự án (Assets/TextMesh Pro/Resources/TMP Settings.asset).");
        }
        else
        {
            if (TMP_Settings.defaultFontAsset == null)
            {
                issuesFound++;
                report.AppendLine("[LỖI] TMP_Settings.defaultFontAsset đang bị null / Missing.");
            }
            else
            {
                report.AppendLine($"[OK] TMP_Settings.defaultFontAsset: '{TMP_Settings.defaultFontAsset.name}'.");
            }

            List<TMP_FontAsset> globalFallbacks = TMP_Settings.fallbackFontAssets;
            if (globalFallbacks != null)
            {
                int cleanedCount = AuditOrCleanFallbackList(
                    globalFallbacks,
                    ownerLabel: "TMP_Settings.fallbackFontAssets",
                    ownerFont: null,
                    applyFixes: applyFixes,
                    report: report,
                    ref issuesFound
                );

                if (cleanedCount > 0)
                {
                    issuesFixed += cleanedCount;
                    EditorUtility.SetDirty(settings);
                    anyAssetDirty = true;
                }
            }
        }

        // 2. Quét toàn bộ TMP_FontAsset trong thư mục Assets/
        string[] guids = AssetDatabase.FindAssets("t:TMP_FontAsset", new[] { "Assets" });
        int totalFontsChecked = 0;
        report.AppendLine($"--- Đang quét {guids.Length} TMP_FontAsset trong Assets/ ---");

        for (int i = 0; i < guids.Length; i++)
        {
            string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (string.IsNullOrEmpty(assetPath))
            {
                continue;
            }

            TMP_FontAsset fontAsset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(assetPath);
            if (fontAsset == null)
            {
                continue;
            }

            totalFontsChecked++;
            bool fontModified = false;

            // 2a. Kiểm tra Source Font File trên TMP_FontAsset
            if (fontAsset.atlasPopulationMode == AtlasPopulationMode.Dynamic && fontAsset.sourceFontFile == null)
            {
                issuesFound++;
                report.AppendLine($"[LỖI] {assetPath} (Dynamic): sourceFontFile đang bị null / Missing (không thể sinh glyph tiếng Việt).");
            }

            // 2b. Kiểm tra atlasTextures rỗng hoặc chứa phần tử null
            Texture2D[] atlases = fontAsset.atlasTextures;
            int atlasCount = atlases != null ? atlases.Length : 0;
            int nullAtlasSlots = 0;

            if (atlasCount == 0)
            {
                issuesFound++;
                report.AppendLine($"[LỖI] {assetPath}: atlasTextures rỗng (Length = 0).");
            }
            else
            {
                for (int a = 0; a < atlasCount; a++)
                {
                    if (atlases[a] == null)
                    {
                        nullAtlasSlots++;
                    }
                }

                if (nullAtlasSlots > 0)
                {
                    issuesFound += nullAtlasSlots;
                    report.AppendLine($"[LỖI] {assetPath}: atlasTextures có {nullAtlasSlots}/{atlasCount} phần tử null.");
                }
            }

            // 2b. Quét glyphTable tìm glyph có atlasIndex vượt ngoài phạm vi [0 .. atlasCount - 1]
            int invalidGlyphCount = 0;
            List<Glyph> glyphTable = fontAsset.glyphTable;
            if (glyphTable != null && glyphTable.Count > 0)
            {
                for (int g = 0; g < glyphTable.Count; g++)
                {
                    Glyph glyph = glyphTable[g];
                    if (glyph == null)
                    {
                        continue;
                    }

                    if (glyph.atlasIndex < 0 || glyph.atlasIndex >= atlasCount)
                    {
                        invalidGlyphCount++;
                    }
                }

                if (invalidGlyphCount > 0)
                {
                    issuesFound += invalidGlyphCount;
                    report.AppendLine(
                        $"[LỖI NGHIÊM TRỌNG] {assetPath}: phát hiện {invalidGlyphCount} glyph có atlasIndex ngoài [0..{atlasCount - 1}] " +
                        "(nguyên nhân trực tiếp gây IndexOutOfRangeException)."
                    );
                }
            }

            // 2c. Kiểm tra danh sách fallbackFontAssetTable trên từng TMP_FontAsset
            if (fontAsset.fallbackFontAssetTable != null && fontAsset.fallbackFontAssetTable.Count > 0)
            {
                int cleanedLocal = AuditOrCleanFallbackList(
                    fontAsset.fallbackFontAssetTable,
                    ownerLabel: $"{fontAsset.name}.fallbackFontAssetTable",
                    ownerFont: fontAsset,
                    applyFixes: applyFixes,
                    report: report,
                    ref issuesFound
                );

                if (cleanedLocal > 0)
                {
                    issuesFixed += cleanedLocal;
                    fontModified = true;
                }
            }

            // 2d. Kiểm tra các font ở chế độ Dynamic (m_ClearDynamicDataOnBuild & kích thước atlas qua SerializedObject)
            if (fontAsset.atlasPopulationMode == AtlasPopulationMode.Dynamic)
            {
                SerializedObject fontSo = new SerializedObject(fontAsset);
                SerializedProperty clearOnBuildProp = fontSo.FindProperty("m_ClearDynamicDataOnBuild");
                SerializedProperty atlasWidthProp = fontSo.FindProperty("m_AtlasWidth");
                SerializedProperty atlasHeightProp = fontSo.FindProperty("m_AtlasHeight");

                if (clearOnBuildProp != null && !clearOnBuildProp.boolValue)
                {
                    issuesFound++;
                    report.AppendLine($"[CẢNH BÁO] {assetPath} (Dynamic): m_ClearDynamicDataOnBuild đang tắt (false).");
                }

                int curW = atlasWidthProp != null ? atlasWidthProp.intValue : fontAsset.atlasWidth;
                int curH = atlasHeightProp != null ? atlasHeightProp.intValue : fontAsset.atlasHeight;
                bool atlasTooSmall = curW < RecommendedMinAtlasSize || curH < RecommendedMinAtlasSize;
                if (atlasTooSmall)
                {
                    issuesFound++;
                    report.AppendLine(
                        $"[CẢNH BÁO] {assetPath} (Dynamic): kích thước atlas ({curW}x{curH}) " +
                        $"nhỏ hơn {RecommendedMinAtlasSize}x{RecommendedMinAtlasSize}, dễ tràn trang dấu tiếng Việt."
                    );
                }

                if (applyFixes)
                {
                    bool soChanged = false;
                    if (clearOnBuildProp != null && !clearOnBuildProp.boolValue)
                    {
                        clearOnBuildProp.boolValue = true;
                        soChanged = true;
                        issuesFixed++;
                    }

                    if (atlasTooSmall && atlasWidthProp != null && atlasHeightProp != null)
                    {
                        atlasWidthProp.intValue = UpgradedDynamicAtlasSize;
                        atlasHeightProp.intValue = UpgradedDynamicAtlasSize;
                        soChanged = true;
                        issuesFixed++;
                        report.AppendLine(
                            $"[ĐÃ SỬA] {assetPath} (Dynamic): nâng kích thước atlas từ {curW}x{curH} lên {UpgradedDynamicAtlasSize}x{UpgradedDynamicAtlasSize}."
                        );
                    }

                    if (soChanged)
                    {
                        fontSo.ApplyModifiedPropertiesWithoutUndo();
                    }

                    // QUAN TRỌNG: giữ setAtlasSizeToZero = false để không làm lệch UV ký tự tiếng Việt trong Editor
                    fontAsset.ClearFontAssetData(setAtlasSizeToZero: false);

                    if (invalidGlyphCount > 0)
                    {
                        issuesFixed += invalidGlyphCount;
                    }

                    dynamicFontsCleared++;
                    fontModified = true;
                    report.AppendLine(
                        $"[ĐÃ SỬA] {assetPath} (Dynamic): ClearFontAssetData(setAtlasSizeToZero: false) & m_ClearDynamicDataOnBuild = true."
                    );
                }
            }

            if (fontModified)
            {
                EditorUtility.SetDirty(fontAsset);
                anyAssetDirty = true;
            }
        }

        if (applyFixes && anyAssetDirty)
        {
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
        }

        report.AppendLine("---------------- TÓM TẮT ----------------");
        report.AppendLine($"Tổng số TMP_FontAsset đã kiểm tra: {totalFontsChecked}");
        report.AppendLine($"Tổng số vấn đề / cảnh báo phát hiện: {issuesFound}");
        if (applyFixes)
        {
            report.AppendLine($"Số font Dynamic đã làm sạch dữ liệu động: {dynamicFontsCleared}");
            report.AppendLine($"Số lỗi / cảnh báo đã xử lý tự động: {issuesFixed}");
        }
        report.AppendLine("=========================================");

        if (issuesFound > 0 && !applyFixes)
        {
            Debug.LogWarning(report.ToString());
        }
        else
        {
            Debug.Log(report.ToString());
        }
    }

    private static int AuditOrCleanFallbackList(
        List<TMP_FontAsset> list,
        string ownerLabel,
        TMP_FontAsset ownerFont,
        bool applyFixes,
        StringBuilder report,
        ref int issuesFound)
    {
        int nullCount = 0;
        int duplicateOrSelfCount = 0;
        HashSet<TMP_FontAsset> seen = new HashSet<TMP_FontAsset>();

        for (int i = 0; i < list.Count; i++)
        {
            TMP_FontAsset entry = list[i];
            if (entry == null)
            {
                nullCount++;
                continue;
            }

            if ((ownerFont != null && entry == ownerFont) || !seen.Add(entry))
            {
                duplicateOrSelfCount++;
            }
        }

        int totalBad = nullCount + duplicateOrSelfCount;
        if (totalBad == 0)
        {
            return 0;
        }

        issuesFound += totalBad;
        report.AppendLine(
            $"[LỖI] {ownerLabel}: có {nullCount} phần tử null/Missing và {duplicateOrSelfCount} phần tử trùng lặp/tự tham chiếu."
        );

        if (!applyFixes)
        {
            return 0;
        }

        seen.Clear();
        int removed = 0;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            TMP_FontAsset entry = list[i];
            bool isBad = entry == null
                         || (ownerFont != null && entry == ownerFont)
                         || !seen.Add(entry);
            if (isBad)
            {
                list.RemoveAt(i);
                removed++;
            }
        }

        report.AppendLine($"[ĐÃ SỬA] {ownerLabel}: đã dọn sạch {removed} phần tử null/trùng lặp.");
        return removed;
    }
}
#endif
