#if UNITY_EDITOR
using System;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Công cụ Unity Editor nạp SFX_DialogueBlip.wav vào AudioLibrary / AudioManager, cấu hình
/// hiệu ứng gõ chữ Typewriter chuẩn Detention và dựng chỉ dẫn phím tiếp tục (ContinueHintText)
/// ở góc dưới-phải DialoguePanel trên Scene hiện tại.
/// Hỗ trợ Undo, FindObjectsInactive.Include và chạy lặp lại nhiều lần an toàn.
/// </summary>
public static class WireDialogueTypewriterAudioUtility
{
    private const string BlipClipAssetPath = "Assets/Audio/SFX/SFX_DialogueBlip.wav";
    private const string PrimaryLibraryPath = "Assets/Data/AudioLibrary_Chapter1.asset";
    private const string FallbackLibraryPath = "Assets/Data/Audio/AudioLibrary_Ch1.asset";
    private const string ThemeAssetPath = "Assets/Data/UI/UITheme_Detention.asset";
    private const string ContinueHintObjectName = "ContinueHintText";

    private const float DefaultCharactersPerSecond = 42f;
    private const int DefaultBlipEveryNCharacters = 3;
    private const float DefaultBlipVolumeScale = 0.35f;
    private const float MinDialogueBottomMargin = 28f;
    private static readonly Color FallbackHintColor = new Color(0.78431374f, 0.72156864f, 0.59607846f, 1f); // #C8B898

    [MenuItem("Vong Nguyet/Audio/38. Wire Dialogue Typewriter & Blip SFX", false, 38)]
    public static void WireDialogueTypewriterAndBlipSfx()
    {
        // Quét lại AssetDatabase để nhận diện ngay file Assets/Audio/SFX/SFX_DialogueBlip.wav vừa tạo
        AssetDatabase.Refresh();

        AudioClip blipClip = AssetDatabase.LoadAssetAtPath<AudioClip>(BlipClipAssetPath);
        if (blipClip == null)
        {
            Debug.LogWarning(
                $"[WireDialogueTypewriterAudioUtility] Không tìm thấy AudioClip tại '{BlipClipAssetPath}'. " +
                "Hãy kiểm tra lại tệp .wav rồi chạy lại Menu 38."
            );
            return;
        }

        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            Debug.LogWarning("[WireDialogueTypewriterAudioUtility] Không có Scene hợp lệ nào đang mở.");
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Wire Dialogue Typewriter & Blip SFX");
        int undoGroup = Undo.GetCurrentGroup();

        StringBuilder report = new StringBuilder(512);
        report.AppendLine($"[WireDialogueTypewriterAudioUtility] Tổng kết cấu hình Typewriter & Blip SFX trên Scene '{activeScene.name}':");

        // 1. Nạp SFX_DialogueBlip.wav vào AudioLibrary đang dùng (ưu tiên AudioLibrary gắn trên AudioManager trong Scene)
        AudioLibrary targetLibrary = ResolveTargetAudioLibrary(activeScene, out string libraryPath);
        if (targetLibrary != null)
        {
            UpsertDialogueBlipEntry(targetLibrary, blipClip);
            report.AppendLine($"- AudioLibrary ('{libraryPath}'): Đã gắn {AudioKeys.SFX_DialogueBlip} <- {BlipClipAssetPath} (pitch 0.94..1.06).");
        }
        else
        {
            report.AppendLine("- Cảnh báo: Không tìm thấy AudioLibrary nào để gắn SFX_DialogueBlip. Hãy chạy Menu 30 trước.");
        }

        // 2. Bật enableTypewriter, dựng/cập nhật ContinueHintText góc dưới-phải DialoguePanel & nối tham chiếu
        DialogueManager dialogueManager = FindInScene<DialogueManager>(activeScene);
        if (dialogueManager != null)
        {
            Undo.RecordObject(dialogueManager, "Configure DialogueManager Typewriter & Continue Hint");
            SerializedObject dmSO = new SerializedObject(dialogueManager);
            dmSO.Update();

            SetBoolProp(dmSO, "enableTypewriter", true);
            SetFloatProp(dmSO, "charactersPerSecond", DefaultCharactersPerSecond);
            SetIntProp(dmSO, "blipEveryNCharacters", DefaultBlipEveryNCharacters);
            SetFloatProp(dmSO, "blipVolumeScale", DefaultBlipVolumeScale);

            GameObject dialoguePanel = dmSO.FindProperty("dialoguePanel")?.objectReferenceValue as GameObject;
            TMP_Text dialogueText = dmSO.FindProperty("dialogueText")?.objectReferenceValue as TMP_Text;

            if (dialoguePanel != null)
            {
                UIThemeSO theme = AssetDatabase.LoadAssetAtPath<UIThemeSO>(ThemeAssetPath);
                Color hintColor = theme != null ? theme.accentColor : FallbackHintColor;

                EnsureContinueHintInDialoguePanel(
                    dialoguePanel.transform,
                    dialogueText,
                    hintColor,
                    out TMP_Text hintTmp,
                    out CanvasGroup hintCg,
                    out string resolvedParentName,
                    out bool createdHint
                );

                SerializedProperty hintTextProp = dmSO.FindProperty("continueHintText");
                if (hintTextProp != null) hintTextProp.objectReferenceValue = hintTmp;
                SerializedProperty hintCgProp = dmSO.FindProperty("continueHintCanvasGroup");
                if (hintCgProp != null) hintCgProp.objectReferenceValue = hintCg;

                report.AppendLine(
                    $"- {resolvedParentName}/{ContinueHintObjectName} ({(createdHint ? "tạo mới" : "cập nhật/di chuyển")}): " +
                    $"cha mới='{resolvedParentName}', góc dưới-phải (-20, 12), cỡ 16, màu #{ColorUtility.ToHtmlStringRGB(hintColor)}, " +
                    $"SetAsLastSibling(), Raycast=false, lề dưới dialogueText >= {MinDialogueBottomMargin:0}px."
                );
            }
            else
            {
                report.AppendLine("- Cảnh báo: Chưa gán dialoguePanel trên DialogueManager nên chưa thể tạo ContinueHintText.");
            }

            dmSO.ApplyModifiedProperties();
            EditorUtility.SetDirty(dialogueManager);

            report.AppendLine(
                $"- DialogueManager ('{dialogueManager.name}'): enableTypewriter=true, " +
                $"charactersPerSecond={DefaultCharactersPerSecond:0}, blipEveryNCharacters={DefaultBlipEveryNCharacters}, " +
                $"blipVolumeScale={DefaultBlipVolumeScale:0.00}."
            );
        }
        else
        {
            report.AppendLine($"- Cảnh báo: Không tìm thấy DialogueManager trong Scene '{activeScene.name}'.");
        }

        Undo.CollapseUndoOperations(undoGroup);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(activeScene);

        report.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(report.ToString());
    }

    // ================= NẠP ENTRY VÀO AUDIOLIBRARY =================

    private static AudioLibrary ResolveTargetAudioLibrary(Scene activeScene, out string assetPath)
    {
        assetPath = string.Empty;

        AudioManager manager = FindInScene<AudioManager>(activeScene);
        if (manager != null)
        {
            SerializedObject mgrSO = new SerializedObject(manager);
            SerializedProperty libsProp = mgrSO.FindProperty("audioLibraries");
            if (libsProp != null && libsProp.isArray)
            {
                for (int i = 0; i < libsProp.arraySize; i++)
                {
                    AudioLibrary candidate = libsProp.GetArrayElementAtIndex(i).objectReferenceValue as AudioLibrary;
                    if (candidate != null)
                    {
                        assetPath = AssetDatabase.GetAssetPath(candidate);
                        return candidate;
                    }
                }
            }

            AudioLibrary fallbackRef = mgrSO.FindProperty("audioLibrary")?.objectReferenceValue as AudioLibrary;
            if (fallbackRef != null)
            {
                assetPath = AssetDatabase.GetAssetPath(fallbackRef);
                return fallbackRef;
            }
        }

        AudioLibrary primary = AssetDatabase.LoadAssetAtPath<AudioLibrary>(PrimaryLibraryPath);
        if (primary != null)
        {
            assetPath = PrimaryLibraryPath;
            return primary;
        }

        AudioLibrary fallback = AssetDatabase.LoadAssetAtPath<AudioLibrary>(FallbackLibraryPath);
        if (fallback != null)
        {
            assetPath = FallbackLibraryPath;
            return fallback;
        }

        return null;
    }

    private static void UpsertDialogueBlipEntry(AudioLibrary library, AudioClip blipClip)
    {
        Undo.RecordObject(library, "Upsert SFX_DialogueBlip in AudioLibrary");
        SerializedObject libSO = new SerializedObject(library);
        libSO.Update();

        SerializedProperty sfxList = libSO.FindProperty("sfxEntries");
        if (sfxList == null || !sfxList.isArray)
        {
            return;
        }

        SerializedProperty targetElem = null;
        for (int i = 0; i < sfxList.arraySize; i++)
        {
            SerializedProperty elem = sfxList.GetArrayElementAtIndex(i);
            SerializedProperty keyProp = elem != null ? elem.FindPropertyRelative("key") : null;
            if (keyProp != null && string.Equals(keyProp.stringValue, AudioKeys.SFX_DialogueBlip, StringComparison.OrdinalIgnoreCase))
            {
                targetElem = elem;
                break;
            }
        }

        if (targetElem == null)
        {
            int newIdx = sfxList.arraySize;
            sfxList.InsertArrayElementAtIndex(newIdx);
            targetElem = sfxList.GetArrayElementAtIndex(newIdx);
        }

        if (targetElem != null)
        {
            SetRelString(targetElem, "key", AudioKeys.SFX_DialogueBlip);
            SetRelObject(targetElem, "clip", blipClip);
            SetRelFloat(targetElem, "defaultVolume", 0.85f);
            SetRelBool(targetElem, "loop", false);
            SetRelFloat(targetElem, "pitchVariance", 0f);
            SetRelFloat(targetElem, "pitchMin", 0.94f);
            SetRelFloat(targetElem, "pitchMax", 1.06f);
        }

        libSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(library);
    }

    // ================= DỰNG CHỈ DẪN SPACE GÓC DƯỚI-PHẢI DIALOGUEPANEL =================

    private static void EnsureContinueHintInDialoguePanel(
        Transform dialoguePanelTr,
        TMP_Text dialogueText,
        Color hintColor,
        out TMP_Text hintTmp,
        out CanvasGroup hintCg,
        out string resolvedParentName,
        out bool createdNew)
    {
        createdNew = false;

        // Tìm đúng RectTransform của khung hộp thoại nâu (object chứa dialogueText và có Image nền, không phải container full-screen)
        Transform targetBoxParent = ResolveDialogueBoxParent(dialoguePanelTr, dialogueText);
        resolvedParentName = targetBoxParent != null ? targetBoxParent.name : dialoguePanelTr.name;

        // Tìm ContinueHintText hiện có trong toàn cây con của dialoguePanelTr (kể cả ở parent cũ) để di chuyển, tránh nhân đôi
        Transform hintTr = FindDescendantByName(dialoguePanelTr, ContinueHintObjectName);
        if (hintTr == null)
        {
            GameObject hintGO = new GameObject(ContinueHintObjectName, typeof(RectTransform));
            hintGO.layer = targetBoxParent.gameObject.layer;
            Undo.RegisterCreatedObjectUndo(hintGO, $"Create {ContinueHintObjectName}");
            hintTr = hintGO.transform;
            hintTr.SetParent(targetBoxParent, false);
            createdNew = true;
        }
        else if (hintTr.parent != targetBoxParent)
        {
            Undo.SetTransformParent(hintTr, targetBoxParent, false, $"Reparent {ContinueHintObjectName} to {resolvedParentName}");
        }

        // Đặt cuối danh sách con để luôn vẽ trên nền khung thoại nâu và không bị che khuất
        hintTr.SetAsLastSibling();

        // Neo sát góc dưới-phải bên trong khung thoại (-20, 12), kích thước 140x28
        RectTransform rt = hintTr as RectTransform;
        if (rt != null)
        {
            Undo.RecordObject(rt, $"Position {ContinueHintObjectName}");
            rt.anchorMin = new Vector2(1f, 0f);
            rt.anchorMax = new Vector2(1f, 0f);
            rt.pivot = new Vector2(1f, 0f);
            rt.anchoredPosition = new Vector2(-20f, 12f);
            rt.sizeDelta = new Vector2(140f, 28f);
            rt.localScale = Vector3.one;
            EditorUtility.SetDirty(rt);
        }

        TextMeshProUGUI tmp = hintTr.GetComponent<TextMeshProUGUI>();
        if (tmp == null) tmp = Undo.AddComponent<TextMeshProUGUI>(hintTr.gameObject);
        Undo.RecordObject(tmp, $"Style {ContinueHintObjectName}");
        if (dialogueText != null && dialogueText.font != null)
        {
            tmp.font = dialogueText.font;
        }
        tmp.text = "Space ▼";
        tmp.fontSize = 16f;
        tmp.fontStyle = FontStyles.Bold;
        tmp.alignment = TextAlignmentOptions.BottomRight;
        tmp.color = hintColor;
        tmp.raycastTarget = false; // Tắt Raycast Target để không cản thao tác bấm vào khung thoại
        EditorUtility.SetDirty(tmp);

        CanvasGroup cg = hintTr.GetComponent<CanvasGroup>();
        if (cg == null) cg = Undo.AddComponent<CanvasGroup>(hintTr.gameObject);
        Undo.RecordObject(cg, $"Configure {ContinueHintObjectName} CanvasGroup");
        cg.alpha = 1f;
        cg.interactable = false;
        cg.blocksRaycasts = false;
        EditorUtility.SetDirty(cg);

        // Chừa khoảng trống phía dưới cho dialogueText (margin.w >= 28f) để câu dài không đè lên chữ Space ▼
        if (dialogueText != null)
        {
            Vector4 margin = dialogueText.margin;
            if (margin.w < MinDialogueBottomMargin)
            {
                Undo.RecordObject(dialogueText, "Add Bottom Margin on dialogueText for ContinueHintText");
                margin.w = MinDialogueBottomMargin;
                dialogueText.margin = margin;
                EditorUtility.SetDirty(dialogueText);
            }
        }

        hintTmp = tmp;
        hintCg = cg;
    }

    /// <summary>
    /// Tìm khung hộp thoại nâu trực tiếp chứa dialogueText (có Image nền hộp thoại), tránh gắn nhầm lên container toàn màn hình.
    /// </summary>
    private static Transform ResolveDialogueBoxParent(Transform dialoguePanelRoot, TMP_Text dialogueText)
    {
        if (dialogueText != null)
        {
            Transform current = dialogueText.transform.parent;
            while (current != null && current != dialoguePanelRoot)
            {
                if (current.GetComponent<Image>() != null)
                {
                    return current;
                }
                current = current.parent;
            }

            if (dialogueText.transform.parent != null)
            {
                return dialogueText.transform.parent;
            }
        }

        return dialoguePanelRoot;
    }

    private static Transform FindDescendantByName(Transform root, string targetName)
    {
        if (root == null) return null;

        Transform[] all = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && string.Equals(all[i].name, targetName, StringComparison.OrdinalIgnoreCase))
            {
                return all[i];
            }
        }
        return null;
    }

    // ================= HÀM TIỆN ÍCH NỘI BỘ =================

    private static T FindInScene<T>(Scene activeScene) where T : Component
    {
        T[] all = UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].gameObject.scene == activeScene)
            {
                return all[i];
            }
        }
        return null;
    }

    private static void SetBoolProp(SerializedObject so, string name, bool val)
    {
        SerializedProperty p = so.FindProperty(name);
        if (p != null) p.boolValue = val;
    }

    private static void SetFloatProp(SerializedObject so, string name, float val)
    {
        SerializedProperty p = so.FindProperty(name);
        if (p != null) p.floatValue = val;
    }

    private static void SetIntProp(SerializedObject so, string name, int val)
    {
        SerializedProperty p = so.FindProperty(name);
        if (p != null) p.intValue = val;
    }

    private static void SetRelString(SerializedProperty parent, string name, string val)
    {
        SerializedProperty p = parent.FindPropertyRelative(name);
        if (p != null) p.stringValue = val;
    }

    private static void SetRelObject(SerializedProperty parent, string name, UnityEngine.Object val)
    {
        SerializedProperty p = parent.FindPropertyRelative(name);
        if (p != null) p.objectReferenceValue = val;
    }

    private static void SetRelFloat(SerializedProperty parent, string name, float val)
    {
        SerializedProperty p = parent.FindPropertyRelative(name);
        if (p != null) p.floatValue = val;
    }

    private static void SetRelBool(SerializedProperty parent, string name, bool val)
    {
        SerializedProperty p = parent.FindPropertyRelative(name);
        if (p != null) p.boolValue = val;
    }
}
#endif
