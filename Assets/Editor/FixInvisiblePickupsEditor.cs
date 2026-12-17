#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Tiện ích Unity Editor quét toàn bộ vật phẩm Pickup_* / WorldItemPickup trong Scene đang mở
/// để khôi phục hiển thị (color.a = 1f, tắt cờ hidePlaceholderVisual) cho các vật phẩm đã gắn Sprite thật
/// nhưng bị ẩn trong suốt do công cụ ẩn placeholder cũ.
/// </summary>
public static class FixInvisiblePickupsEditor
{
    private const string MenuPath = "Tools/Vọng Nguyệt/Fix Invisible Pickups In Open Scene";

    [MenuItem(MenuPath, false, 212)]
    public static void FixInvisiblePickupsInOpenScene()
    {
        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[FixInvisiblePickupsEditor] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Fix Invisible Pickups In Open Scene");
        int undoGroup = Undo.GetCurrentGroup();

        List<GameObject> candidates = CollectPickupObjectsInScene(activeScene);
        StringBuilder report = new StringBuilder();
        report.AppendLine($"[FixInvisiblePickupsEditor] Quét {candidates.Count} đối tượng Pickup trên Scene '{activeScene.name}':");

        int restoredCount = 0;
        for (int i = 0; i < candidates.Count; i++)
        {
            GameObject go = candidates[i];
            if (go == null) continue;

            SpriteRenderer sr = go.GetComponent<SpriteRenderer>();
            if (sr == null || IsPlaceholderSprite(sr.sprite))
            {
                continue;
            }

            bool changedThis = false;
            List<string> changes = new List<string>(3);

            // 1. Khôi phục color.a = 1f (giữ nguyên R, G, B) nếu đang trong suốt
            if (sr.color.a < 0.99f)
            {
                Undo.RecordObject(sr, $"Restore Alpha on {go.name}");
                Color c = sr.color;
                c.a = 1f;
                sr.color = c;
                EditorUtility.SetDirty(sr);
                changedThis = true;
                changes.Add("color.a -> 1");
            }

            if (!sr.enabled)
            {
                Undo.RecordObject(sr, $"Enable SpriteRenderer on {go.name}");
                sr.enabled = true;
                EditorUtility.SetDirty(sr);
                changedThis = true;
                changes.Add("SpriteRenderer.enabled -> true");
            }

            // 2. Tắt cờ hidePlaceholderVisual trên WorldItemPickup để Awake() lúc Play không hạ alpha về 0 nữa
            WorldItemPickup pickup = go.GetComponent<WorldItemPickup>();
            if (pickup != null)
            {
                SerializedObject so = new SerializedObject(pickup);
                SerializedProperty hideProp = so.FindProperty("hidePlaceholderVisual");
                if (hideProp != null && hideProp.propertyType == SerializedPropertyType.Boolean && hideProp.boolValue)
                {
                    Undo.RecordObject(pickup, $"Disable hidePlaceholderVisual on {go.name}");
                    hideProp.boolValue = false;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(pickup);
                    changedThis = true;
                    changes.Add("hidePlaceholderVisual -> false");
                }
            }

            if (changedThis)
            {
                restoredCount++;
                report.AppendLine($"- Đã khôi phục '{go.name}' (Sprite='{sr.sprite.name}'): {string.Join(", ", changes)}.");
            }
        }

        Undo.CollapseUndoOperations(undoGroup);

        if (restoredCount > 0)
        {
            EditorSceneManager.MarkSceneDirty(activeScene);
            report.AppendLine($"Tổng cộng đã khôi phục {restoredCount} vật phẩm. Hãy nhấn Ctrl + S để lưu Scene.");
        }
        else
        {
            report.AppendLine("Không phát hiện vật phẩm Pickup nào có Sprite thật bị ẩn trong suốt.");
        }

        Debug.Log(report.ToString());
    }

    private static List<GameObject> CollectPickupObjectsInScene(Scene activeScene)
    {
        HashSet<GameObject> unique = new HashSet<GameObject>();
        List<GameObject> results = new List<GameObject>(16);

        GameObject[] roots = activeScene.GetRootGameObjects();
        for (int i = 0; i < roots.Length; i++)
        {
            Transform[] allTransforms = roots[i].GetComponentsInChildren<Transform>(true);
            for (int t = 0; t < allTransforms.Length; t++)
            {
                GameObject go = allTransforms[t].gameObject;
                if (go == null) continue;

                bool isPickup = go.name.StartsWith("Pickup_", StringComparison.OrdinalIgnoreCase)
                                || go.GetComponent<WorldItemPickup>() != null;
                if (isPickup && unique.Add(go))
                {
                    results.Add(go);
                }
            }
        }

        return results;
    }

    private static bool IsPlaceholderSprite(Sprite sprite)
    {
        if (sprite == null) return true;
        string n = sprite.name;
        return string.Equals(n, "Square", StringComparison.OrdinalIgnoreCase)
               || string.Equals(n, "Background", StringComparison.OrdinalIgnoreCase)
               || string.Equals(n, "UISprite", StringComparison.OrdinalIgnoreCase)
               || string.Equals(n, "Knob", StringComparison.OrdinalIgnoreCase);
    }
}
#endif
