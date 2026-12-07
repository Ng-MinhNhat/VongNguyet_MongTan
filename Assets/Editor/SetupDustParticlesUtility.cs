#if UNITY_EDITOR
using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ Unity Editor dựng trọn bộ Hệ thống Hạt bụi 2D lơ lửng (AtmosphericDustVFX) chuẩn URP 2D:
/// - Sinh TEX_SoftDustDot.png (64x64 radial soft alpha gradient) nếu chưa có và tạo MAT_DustParticle.mat dùng
///   shader Universal Render Pipeline/Particles/Unlit (Transparent Alpha Blending, chống lỗi hồng shader).
/// - Dựng object AtmosphericDustVFX làm con Main Camera tại local (0, 0, 5), cấu hình ParticleSystem (Max 60 hạt,
///   World space, Prewarm, Fade-in/Fade-out, Low-quality Noise nhẹ GPU Mobile, Box phủ trọn khung 16:9 + 20% biên).
/// - Gắn AtmosphericDustController và nối tham chiếu vào RoomTransitionManager &amp; Chapter1Director.
/// Hỗ trợ Undo, FindObjectsInactive.Include và chạy lặp nhiều lần an toàn không nhân đôi object hay asset (Idempotent).
/// </summary>
public static class SetupDustParticlesUtility
{
    private const string VfxFolder = "Assets/Art/VFX";
    private const string DustTexturePath = "Assets/Art/VFX/TEX_SoftDustDot.png";
    private const string DustMaterialPath = "Assets/Art/VFX/MAT_DustParticle.mat";
    private const string DustObjectName = "AtmosphericDustVFX";

    private const string UrpParticlesUnlitShaderName = "Universal Render Pipeline/Particles/Unlit";
    private const string PreferredSortingLayerName = "Atmosphere_FX";
    private const string FallbackSortingLayerName = "Characters";
    private const int PreferredSortingOrder = 10;

    private const int TextureSize = 64;
    private const float ReferenceAspect16By9 = 16f / 9f;

    [MenuItem("Vong Nguyet/Art/43. Setup 2D Dust Particles", false, 43)]
    public static void Setup2DDustParticles()
    {
        StringBuilder report = new StringBuilder(1024);
        report.AppendLine("[SetupDustParticlesUtility] Tổng kết thiết lập Hệ thống Hạt bụi 2D (URP 2D):");

        // 1. Tạo hoặc nạp texture chấm bụi mềm 64x64 (TEX_SoftDustDot.png)
        EnsureFolderExists(VfxFolder);
        Texture2D dustTexture = EnsureSoftDustTexture(report);

        // 2. Tạo hoặc cập nhật Material chuẩn URP 2D (MAT_DustParticle.mat)
        Material dustMaterial = EnsureDustMaterial(dustTexture, out string usedShaderName, report);

        Scene activeScene = EditorSceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            report.AppendLine("- Lưu ý: Không có Scene hợp lệ đang mở, chỉ hoàn tất tạo Texture & Material.");
            Debug.Log(report.ToString());
            return;
        }

        Camera mainCam = FindMainCameraInScene(activeScene);
        if (mainCam == null)
        {
            Debug.LogError(
                $"[SetupDustParticlesUtility] Không tìm thấy Main Camera trong Scene '{activeScene.name}'. " +
                "Hãy mở SampleScene rồi chạy lại Menu 43."
            );
            return;
        }

        Undo.IncrementCurrentGroup();
        Undo.SetCurrentGroupName("Setup 2D Dust Particles");
        int undoGroup = Undo.GetCurrentGroup();

        // 3. Tạo hoặc cập nhật AtmosphericDustVFX làm con Main Camera tại local (0, 0, 5)
        AtmosphericDustController dustController = BuildOrUpdateDustVfxObject(
            activeScene,
            mainCam,
            dustMaterial,
            out string sortingLayerUsed,
            out int sortingOrderUsed,
            report
        );

        // 4. Nối AtmosphericDustController vào RoomTransitionManager và Chapter1Director trong Scene
        bool wiredRtm = WireSerializedController<RoomTransitionManager>(activeScene, "atmosphericDust", dustController);
        bool wiredDirector = WireSerializedController<Chapter1Director>(activeScene, "atmosphericDust", dustController);

        Undo.CollapseUndoOperations(undoGroup);
        EditorSceneManager.MarkSceneDirty(activeScene);

        report.AppendLine($"- Shader Material: '{usedShaderName}' | Sorting Layer: '{sortingLayerUsed}' | Order in Layer: {sortingOrderUsed}.");
        report.AppendLine($"- Đấu nối Scene '{activeScene.name}': RoomTransitionManager={(wiredRtm ? "OK" : "Không tìm thấy")} | Chapter1Director={(wiredDirector ? "OK" : "Không tìm thấy")}.");
        report.Append("=> Hãy bấm Ctrl + S để lưu Scene!");
        Debug.Log(report.ToString());
    }

    // ================= 1. TẠO TEXTURE & MATERIAL CHUẨN URP 2D =================

    private static Texture2D EnsureSoftDustTexture(StringBuilder report)
    {
        bool createdNew = false;
        if (!File.Exists(DustTexturePath))
        {
            Texture2D generated = new Texture2D(TextureSize, TextureSize, TextureFormat.RGBA32, mipChain: false);
            Color[] pixels = new Color[TextureSize * TextureSize];
            float center = (TextureSize - 1) * 0.5f;
            float maxRadius = TextureSize * 0.5f - 1f;

            for (int y = 0; y < TextureSize; y++)
            {
                for (int x = 0; x < TextureSize; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float normalizedDist = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) / maxRadius);

                    // Radial soft alpha gradient: tâm trắng mờ dịu, viền ngoài cùng trong suốt 0%
                    float inv = 1f - normalizedDist;
                    float alpha = inv * inv * (3f - 2f * inv) * inv;
                    pixels[y * TextureSize + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            generated.SetPixels(pixels);
            generated.Apply();

            byte[] pngBytes = generated.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(generated);

            File.WriteAllBytes(DustTexturePath, pngBytes);
            createdNew = true;
        }

        AssetDatabase.ImportAsset(DustTexturePath, ImportAssetOptions.ForceSynchronousImport);
        TextureImporter importer = AssetImporter.GetAtPath(DustTexturePath) as TextureImporter;
        if (importer != null)
        {
            importer.textureType = TextureImporterType.Default;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.filterMode = FilterMode.Bilinear;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }

        Texture2D loaded = AssetDatabase.LoadAssetAtPath<Texture2D>(DustTexturePath);
        report.AppendLine($"- Texture '{DustTexturePath}' ({(createdNew ? "tạo mới 64x64" : "đã có sẵn")}): alphaIsTransparency=true.");
        return loaded;
    }

    private static Material EnsureDustMaterial(Texture2D dustTexture, out string usedShaderName, StringBuilder report)
    {
        Shader shader = Shader.Find(UrpParticlesUnlitShaderName);
        if (shader == null)
        {
            shader = Shader.Find("Sprites/Default");
        }
        usedShaderName = shader != null ? shader.name : "MISSING";

        Material mat = AssetDatabase.LoadAssetAtPath<Material>(DustMaterialPath);
        bool createdNew = false;

        if (mat == null)
        {
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, DustMaterialPath);
            createdNew = true;
        }
        else if (shader != null && mat.shader != shader)
        {
            mat.shader = shader;
        }

        // Cấu hình URP Particles/Unlit: Surface = Transparent, Blending = Alpha, giữ màu vertex của ParticleSystem
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", dustTexture);
        mat.mainTexture = dustTexture;
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
        if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);     // 1 = Transparent
        if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);         // 0 = Alpha
        if (mat.HasProperty("_BlendOp")) mat.SetFloat("_BlendOp", 0f);
        if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 0f);
        if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 0f);
        if (mat.HasProperty("_ColorMode")) mat.SetFloat("_ColorMode", 0f); // 0 = Multiply

        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.renderQueue = (int)RenderQueue.Transparent;

        EditorUtility.SetDirty(mat);
        AssetDatabase.SaveAssets();

        report.AppendLine($"- Material '{DustMaterialPath}' ({(createdNew ? "tạo mới" : "cập nhật")}): Surface=Transparent, Blending=Alpha.");
        return mat;
    }

    // ================= 2. DỰNG ATMOSPHERICDUSTVFX TRÊN MAIN CAMERA =================

    private static AtmosphericDustController BuildOrUpdateDustVfxObject(
        Scene activeScene,
        Camera mainCam,
        Material dustMaterial,
        out string sortingLayerUsed,
        out int sortingOrderUsed,
        StringBuilder report)
    {
        GameObject dustGO = FindExistingDustObject(activeScene, mainCam.transform, out bool createdNew);
        if (dustGO == null)
        {
            dustGO = new GameObject(DustObjectName);
            Undo.RegisterCreatedObjectUndo(dustGO, $"Create {DustObjectName}");
            dustGO.transform.SetParent(mainCam.transform, false);
            createdNew = true;
        }
        else
        {
            if (dustGO.transform.parent != mainCam.transform)
            {
                Undo.SetTransformParent(dustGO.transform, mainCam.transform, $"Reparent {DustObjectName} under Main Camera");
            }
            if (dustGO.name != DustObjectName)
            {
                Undo.RecordObject(dustGO, $"Rename {DustObjectName}");
                dustGO.name = DustObjectName;
            }
        }

        Undo.RecordObject(dustGO.transform, $"Position {DustObjectName}");
        dustGO.transform.localPosition = new Vector3(0f, 0f, 5f);
        dustGO.transform.localRotation = Quaternion.identity;
        dustGO.transform.localScale = Vector3.one;
        EditorUtility.SetDirty(dustGO.transform);

        ParticleSystem ps = GetOrAddComponentWithUndo<ParticleSystem>(dustGO);
        Undo.RecordObject(ps, $"Configure {DustObjectName} ParticleSystem");

        // Main Module: World Space, Prewarm, Max 60 hạt, sắc trầm ấm phong cách Detention
        ParticleSystem.MainModule main = ps.main;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.prewarm = true;
        main.maxParticles = 60;
        main.playOnAwake = true;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 10f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.06f, 0.18f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.11f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(216f / 255f, 208f / 255f, 192f / 255f, 0.18f), // #D8D0C0 (alpha 0.18)
            new Color(184f / 255f, 192f / 255f, 200f / 255f, 0.32f)  // #B8C0C8 (alpha 0.32)
        );

        // Emission Module: mặc định mật độ trong nhà 14 hạt/giây
        ParticleSystem.EmissionModule emission = ps.emission;
        emission.enabled = true;
        emission.rateOverTime = 14f;

        // Shape Module: Box bao phủ trọn camera 16:9 cộng dư biên 20% để không bị hụt mép khi di chuyển
        float orthoSize = mainCam.orthographic && mainCam.orthographicSize > 0.1f ? mainCam.orthographicSize : 5f;
        float boxHeight = orthoSize * 2f * 1.2f;
        float boxWidth = orthoSize * 2f * ReferenceAspect16By9 * 1.2f;

        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(boxWidth, boxHeight, 0.2f);

        // Color over Lifetime: fade-in mượt 15% đầu và fade-out mượt 20% cuối
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient fadeGradient = new Gradient();
        fadeGradient.SetKeys(
            new[]
            {
                new GradientColorKey(Color.white, 0f),
                new GradientColorKey(Color.white, 1f)
            },
            new[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(1f, 0.15f),
                new GradientAlphaKey(1f, 0.80f),
                new GradientAlphaKey(0f, 1f)
            }
        );
        col.color = new ParticleSystem.MinMaxGradient(fadeGradient);

        // Noise Module: bay lững lờ nhẹ GPU Mobile (Quality = Low)
        ParticleSystem.NoiseModule noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.22f;
        noise.frequency = 0.35f;
        noise.scrollSpeed = 0.1f;
        noise.quality = ParticleSystemNoiseQuality.Low;

        EditorUtility.SetDirty(ps);

        // Renderer Module: gán Material URP 2D & Sorting Layer nằm trên nền phòng và nhân vật (không đè uGUI Overlay)
        ParticleSystemRenderer psRenderer = dustGO.GetComponent<ParticleSystemRenderer>();
        sortingLayerUsed = PreferredSortingLayerName;
        sortingOrderUsed = PreferredSortingOrder;

        if (psRenderer != null)
        {
            Undo.RecordObject(psRenderer, $"Configure {DustObjectName} Renderer");
            psRenderer.sharedMaterial = dustMaterial;

            int preferredLayerId = SortingLayer.NameToID(PreferredSortingLayerName);
            if (SortingLayer.IsValid(preferredLayerId))
            {
                psRenderer.sortingLayerID = preferredLayerId;
                sortingLayerUsed = PreferredSortingLayerName;
                sortingOrderUsed = PreferredSortingOrder;
            }
            else
            {
                int fallbackLayerId = SortingLayer.NameToID(FallbackSortingLayerName);
                psRenderer.sortingLayerID = SortingLayer.IsValid(fallbackLayerId) ? fallbackLayerId : 0;
                sortingLayerUsed = SortingLayer.IsValid(fallbackLayerId) ? FallbackSortingLayerName : "Default";
                sortingOrderUsed = 50;
            }

            psRenderer.sortingOrder = sortingOrderUsed;
            EditorUtility.SetDirty(psRenderer);
        }

        // Gắn AtmosphericDustController và nối tham chiếu dustParticleSystem
        AtmosphericDustController controller = GetOrAddComponentWithUndo<AtmosphericDustController>(dustGO);
        Undo.RecordObject(controller, $"Wire {DustObjectName} AtmosphericDustController");
        SerializedObject ctrlSO = new SerializedObject(controller);
        ctrlSO.Update();

        SerializedProperty psProp = ctrlSO.FindProperty("dustParticleSystem");
        if (psProp != null) psProp.objectReferenceValue = ps;

        ctrlSO.ApplyModifiedProperties();
        EditorUtility.SetDirty(controller);
        EditorUtility.SetDirty(dustGO);

        report.AppendLine(
            $"- Đối tượng '{mainCam.name}/{DustObjectName}' ({(createdNew ? "tạo mới" : "cập nhật")}): " +
            $"localPos=(0,0,5), MaxParticles=60, Box=({boxWidth:0.##} x {boxHeight:0.##}), Noise=Low."
        );
        return controller;
    }

    // ================= TIỆN ÍCH TRA CỨU SCENE =================

    private static Camera FindMainCameraInScene(Scene activeScene)
    {
        Camera[] cameras = UnityEngine.Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Camera fallback = null;
        for (int i = 0; i < cameras.Length; i++)
        {
            Camera cam = cameras[i];
            if (cam == null || cam.gameObject.scene != activeScene) continue;

            if (cam.CompareTag("MainCamera") || string.Equals(cam.name, "Main Camera", StringComparison.OrdinalIgnoreCase))
            {
                return cam;
            }

            if (fallback == null) fallback = cam;
        }

        return fallback;
    }

    private static GameObject FindExistingDustObject(Scene activeScene, Transform cameraTransform, out bool createdNew)
    {
        createdNew = false;

        AtmosphericDustController[] existing = UnityEngine.Object.FindObjectsByType<AtmosphericDustController>(
            FindObjectsInactive.Include,
            FindObjectsSortMode.None
        );
        for (int i = 0; i < existing.Length; i++)
        {
            if (existing[i] != null && existing[i].gameObject.scene == activeScene)
            {
                return existing[i].gameObject;
            }
        }

        Transform child = cameraTransform.Find(DustObjectName);
        if (child != null)
        {
            return child.gameObject;
        }

        return null;
    }

    private static bool WireSerializedController<T>(Scene activeScene, string propertyName, AtmosphericDustController dustController) where T : Component
    {
        T[] found = UnityEngine.Object.FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < found.Length; i++)
        {
            if (found[i] == null || found[i].gameObject.scene != activeScene) continue;

            Undo.RecordObject(found[i], $"Bind AtmosphericDustController to {typeof(T).Name}");
            SerializedObject so = new SerializedObject(found[i]);
            so.Update();

            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop != null)
            {
                prop.objectReferenceValue = dustController;
                so.ApplyModifiedProperties();
                EditorUtility.SetDirty(found[i]);
                return true;
            }
        }

        return false;
    }

    private static T GetOrAddComponentWithUndo<T>(GameObject target) where T : Component
    {
        T existing = target.GetComponent<T>();
        return existing != null ? existing : Undo.AddComponent<T>(target);
    }

    private static void EnsureFolderExists(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath)) return;

        string[] parts = folderPath.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = $"{current}/{parts[i]}";
            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(current, parts[i]);
            }
            current = next;
        }
    }
}
#endif
