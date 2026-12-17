#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace VongNguyet.EditorTools
{
    /// <summary>
    /// Kiểm tra toàn bộ ScriptableObject <see cref="ItemData"/> trong dự án,
    /// tự động chuẩn hóa TextureImporter (.png -> Sprite/Single) và gán trường <c>icon</c>
    /// cho các vật phẩm bị thiếu thông qua Unity API (không sửa YAML thủ công).
    /// </summary>
    public static class AuditItemIconsTool
    {
        private const string MenuPath = "Tools/Vọng Nguyệt/Audit & Fix Item Icons";
        private static readonly Regex ChapterPrefixRegex = new Regex(@"^Ch\d+_", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        [MenuItem(MenuPath, false, 213)]
        public static void AuditAndFixItemIcons()
        {
            string[] itemGuids = AssetDatabase.FindAssets("t:ItemData", new[] { "Assets" });
            if (itemGuids == null || itemGuids.Length == 0)
            {
                Debug.LogWarning("[AuditItemIcons] Không tìm thấy asset ItemData nào trong thư mục Assets/.");
                return;
            }

            Dictionary<string, List<string>> pngByStem = BuildPngLookup();

            int totalItems = 0;
            int alreadyValidCount = 0;
            int fixedCount = 0;
            int reimportedTextureCount = 0;
            int unmatchedCount = 0;

            var report = new StringBuilder();
            report.AppendLine("[AuditItemIcons] === BÁO CÁO KIỂM TRA & GÁN ICON VẬT PHẨM ===");

            for (int i = 0; i < itemGuids.Length; i++)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(itemGuids[i]);
                if (string.IsNullOrEmpty(assetPath))
                {
                    continue;
                }

                ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(assetPath);
                if (item == null)
                {
                    continue;
                }

                totalItems++;

                if (item.icon != null)
                {
                    alreadyValidCount++;
                    continue;
                }

                string matchedPngPath = FindBestMatchingPng(item, pngByStem);
                if (string.IsNullOrEmpty(matchedPngPath))
                {
                    unmatchedCount++;
                    string warnMsg = $"[AuditItemIcons] THIẾU ẢNH .PNG: '{item.name}' (itemId='{item.itemId}') tại '{assetPath}' chưa có icon và không tìm thấy tệp .png khớp.";
                    Debug.LogWarning(warnMsg, item);
                    report.AppendLine($"  - [UNMATCHED] {item.name} (itemId='{item.itemId}') -> không tìm thấy .png khớp");
                    continue;
                }

                if (EnsureSpriteImportSettings(matchedPngPath))
                {
                    reimportedTextureCount++;
                }

                Sprite sprite = LoadSpriteFromPath(matchedPngPath);
                if (sprite == null)
                {
                    unmatchedCount++;
                    string warnMsg = $"[AuditItemIcons] KHÔNG NẠP ĐƯỢC SPRITE: '{matchedPngPath}' cho vật phẩm '{item.name}' (itemId='{item.itemId}').";
                    Debug.LogWarning(warnMsg, item);
                    report.AppendLine($"  - [LOAD FAILED] {item.name} -> {matchedPngPath}");
                    continue;
                }

                item.icon = sprite;
                EditorUtility.SetDirty(item);
                fixedCount++;

                report.AppendLine($"  - [FIXED] {item.name} (itemId='{item.itemId}') <= {matchedPngPath}");
            }

            if (fixedCount > 0 || reimportedTextureCount > 0)
            {
                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();
            }

            report.AppendLine($"[AuditItemIcons] Tổng kết: {totalItems} ItemData | Hợp lệ sẵn: {alreadyValidCount} | Đã gán mới: {fixedCount} | Reimport Sprite: {reimportedTextureCount} | Còn thiếu: {unmatchedCount}.");

            if (unmatchedCount > 0)
            {
                Debug.LogWarning(report.ToString());
            }
            else
            {
                Debug.Log(report.ToString());
            }
        }

        private static Dictionary<string, List<string>> BuildPngLookup()
        {
            var map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            string[] textureGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets" });

            for (int i = 0; i < textureGuids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(textureGuids[i]);
                if (string.IsNullOrEmpty(path) || !path.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string stem = Path.GetFileNameWithoutExtension(path);
                if (string.IsNullOrEmpty(stem))
                {
                    continue;
                }

                if (!map.TryGetValue(stem, out List<string> paths))
                {
                    paths = new List<string>();
                    map[stem] = paths;
                }

                paths.Add(path);
            }

            return map;
        }

        private static string FindBestMatchingPng(ItemData item, Dictionary<string, List<string>> pngByStem)
        {
            string itemId = string.IsNullOrWhiteSpace(item.itemId) ? string.Empty : item.itemId.Trim();
            string assetName = string.IsNullOrWhiteSpace(item.name) ? string.Empty : item.name.Trim();
            string shortId = StripChapterPrefix(itemId);
            string shortAssetName = StripChapterPrefix(assetName);

            var candidateStems = new List<string>(10);
            AddCandidate(candidateStems, !string.IsNullOrEmpty(itemId) ? "Icon_" + itemId : null);
            AddCandidate(candidateStems, !string.IsNullOrEmpty(assetName) ? "Icon_" + assetName : null);
            AddCandidate(candidateStems, !string.IsNullOrEmpty(shortId) ? "Icon_" + shortId : null);
            AddCandidate(candidateStems, !string.IsNullOrEmpty(shortAssetName) ? "Icon_" + shortAssetName : null);
            AddCandidate(candidateStems, !string.IsNullOrEmpty(shortId) ? "Prop_" + shortId : null);
            AddCandidate(candidateStems, !string.IsNullOrEmpty(shortAssetName) ? "Prop_" + shortAssetName : null);
            AddCandidate(candidateStems, !string.IsNullOrEmpty(itemId) ? "Prop_" + itemId : null);
            AddCandidate(candidateStems, !string.IsNullOrEmpty(assetName) ? "Prop_" + assetName : null);
            AddCandidate(candidateStems, itemId);
            AddCandidate(candidateStems, assetName);
            AddCandidate(candidateStems, shortId);
            AddCandidate(candidateStems, shortAssetName);

            for (int i = 0; i < candidateStems.Count; i++)
            {
                if (pngByStem.TryGetValue(candidateStems[i], out List<string> matches) && matches.Count > 0)
                {
                    return SelectPreferredPath(matches);
                }
            }

            return null;
        }

        private static string StripChapterPrefix(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            return ChapterPrefixRegex.Replace(value, string.Empty);
        }

        private static void AddCandidate(List<string> list, string candidate)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                return;
            }

            for (int i = 0; i < list.Count; i++)
            {
                if (string.Equals(list[i], candidate, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }

            list.Add(candidate);
        }

        private static string SelectPreferredPath(List<string> paths)
        {
            if (paths.Count == 1)
            {
                return paths[0];
            }

            string best = paths[0];
            int bestScore = GetPathPriority(best);

            for (int i = 1; i < paths.Count; i++)
            {
                int score = GetPathPriority(paths[i]);
                if (score > bestScore || (score == bestScore && paths[i].Length < best.Length))
                {
                    best = paths[i];
                    bestScore = score;
                }
            }

            return best;
        }

        private static int GetPathPriority(string path)
        {
            string normalized = path.Replace('\\', '/');
            if (normalized.IndexOf("/Icons/Items/", StringComparison.OrdinalIgnoreCase) >= 0) return 50;
            if (normalized.IndexOf("/Icons/", StringComparison.OrdinalIgnoreCase) >= 0) return 40;
            if (normalized.IndexOf("/Props/", StringComparison.OrdinalIgnoreCase) >= 0) return 30;
            if (normalized.IndexOf("/Sprites/", StringComparison.OrdinalIgnoreCase) >= 0) return 20;
            if (normalized.IndexOf("/Resources/", StringComparison.OrdinalIgnoreCase) >= 0) return 10;
            return 0;
        }

        private static bool EnsureSpriteImportSettings(string pngPath)
        {
            TextureImporter importer = AssetImporter.GetAtPath(pngPath) as TextureImporter;
            if (importer == null)
            {
                return false;
            }

            bool dirty = false;

            if (importer.textureType != TextureImporterType.Sprite)
            {
                importer.textureType = TextureImporterType.Sprite;
                dirty = true;
            }

            if (importer.spriteImportMode != SpriteImportMode.Single)
            {
                importer.spriteImportMode = SpriteImportMode.Single;
                dirty = true;
            }

            if (!importer.alphaIsTransparency)
            {
                importer.alphaIsTransparency = true;
                dirty = true;
            }

            if (dirty)
            {
                importer.SaveAndReimport();
            }

            return dirty;
        }

        private static Sprite LoadSpriteFromPath(string pngPath)
        {
            Sprite direct = AssetDatabase.LoadAssetAtPath<Sprite>(pngPath);
            if (direct != null)
            {
                return direct;
            }

            UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(pngPath);
            if (subAssets != null)
            {
                for (int i = 0; i < subAssets.Length; i++)
                {
                    if (subAssets[i] is Sprite sprite)
                    {
                        return sprite;
                    }
                }
            }

            return null;
        }
    }
}
#endif
