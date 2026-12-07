#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;

/// <summary>
/// Công cụ Unity Editor cấu hình chuẩn Import & cắt khung hình tự động cho bộ Sprite MainCharacter (kiểu Detention):
/// - MainChar_Idle.png: Single Sprite, Pivot Bottom Center (0.5, 0), PPU = textureHeight / 3.2f (chiều cao đúng 3.2 unit).
/// - MainChar_WalkSheet.png: Multiple Sprite, cắt đều 4 khung ngang MainChar_Walk_0..3 bằng ISpriteEditorDataProvider (Unity 6),
///   Pivot Bottom Center (0.5, 0) và PPU = frameHeight / 3.2f đồng bộ tuyệt đối với Idle.
/// </summary>
public static class SetupMainCharSpritesUtility
{
    private const string IdleSpritePath = "Assets/Art/Characters/MainCharacter/MainChar_Idle.png";
    private const string WalkSheetPath = "Assets/Art/Characters/MainCharacter/MainChar_WalkSheet.png";

    private const float TargetWorldHeightUnits = 3.2f;
    private const int WalkFrameCount = 4;
    private static readonly Vector2 BottomCenterPivot = new Vector2(0.5f, 0f);

    [MenuItem("Vong Nguyet/Art/15. Configure MainCharacter Sprites (Idle & Walk)", false, 15)]
    public static void ConfigureMainCharacterSprites()
    {
        AssetDatabase.Refresh();

        bool idleOk = ConfigureIdleSprite(out int idleW, out int idleH, out float idlePpu);
        bool walkOk = ConfigureWalkSheetSprites(out int sheetW, out int sheetH, out float frameW, out float walkPpu);

        if (!idleOk && !walkOk)
        {
            Debug.LogError(
                "[SetupMainCharSpritesUtility] Không tìm thấy cả 2 tệp Sprite trong 'Assets/Art/Characters/MainCharacter/'. " +
                "Hãy kiểm tra lại đường dẫn MainChar_Idle.png và MainChar_WalkSheet.png."
            );
            return;
        }

        string idleReport = idleOk
            ? $"- MainChar_Idle.png: {idleW}x{idleH}px | Single | Pivot Bottom Center (0.5, 0) | PPU = {idlePpu:0.##} (cao {TargetWorldHeightUnits:0.0} unit)"
            : $"- MainChar_Idle.png: THẤT BẠI (không tìm thấy tại '{IdleSpritePath}')";

        string walkReport = walkOk
            ? $"- MainChar_WalkSheet.png: {sheetW}x{sheetH}px | Multiple ({WalkFrameCount} khung {frameW:0.#}x{sheetH}px: MainChar_Walk_0..3) | Pivot Bottom Center (0.5, 0) | PPU = {walkPpu:0.##} (cao {TargetWorldHeightUnits:0.0} unit)"
            : $"- MainChar_WalkSheet.png: THẤT BẠI (không tìm thấy tại '{WalkSheetPath}')";

        Debug.Log(
            "[SetupMainCharSpritesUtility] Hoàn tất chuẩn hóa Sprite MainCharacter!\n" +
            idleReport + "\n" +
            walkReport
        );
    }

    // ================= 1. CẤU HÌNH MAINCHAR_IDLE.PNG (SINGLE) =================

    private static bool ConfigureIdleSprite(out int texWidth, out int texHeight, out float appliedPpu)
    {
        texWidth = 0;
        texHeight = 0;
        appliedPpu = 100f;

        TextureImporter importer = AssetImporter.GetAtPath(IdleSpritePath) as TextureImporter;
        if (importer == null)
        {
            return false;
        }

        // Lấy kích thước gốc của ảnh nguồn để tính PPU chuẩn xác (độc lập với maxTextureSize)
        importer.GetSourceTextureWidthAndHeight(out texWidth, out texHeight);
        if (texHeight <= 0)
        {
            texHeight = 1024;
        }

        appliedPpu = texHeight / TargetWorldHeightUnits;

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Bilinear;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.maxTextureSize = Mathf.Max(2048, Mathf.NextPowerOfTwo(Mathf.Max(texWidth, texHeight)));
        importer.spritePixelsPerUnit = appliedPpu;

        // Đặt Pivot Bottom Center (0.5, 0) qua TextureImporterSettings để chân nhân vật chạm chính xác đường sàn floorLocalY
        TextureImporterSettings settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteAlignment = (int)SpriteAlignment.BottomCenter;
        settings.spritePivot = BottomCenterPivot;
        settings.spritePixelsPerUnit = appliedPpu;
        importer.SetTextureSettings(settings);

        importer.SaveAndReimport();
        return true;
    }

    // ================= 2. CẤU HÌNH & CẮT 4 KHUNG MAINCHAR_WALKSHEET.PNG (MULTIPLE) =================

    private static bool ConfigureWalkSheetSprites(out int sheetWidth, out int sheetHeight, out float frameWidth, out float appliedPpu)
    {
        sheetWidth = 0;
        sheetHeight = 0;
        frameWidth = 0f;
        appliedPpu = 100f;

        TextureImporter importer = AssetImporter.GetAtPath(WalkSheetPath) as TextureImporter;
        if (importer == null)
        {
            return false;
        }

        importer.GetSourceTextureWidthAndHeight(out sheetWidth, out sheetHeight);
        if (sheetWidth <= 0 || sheetHeight <= 0)
        {
            sheetWidth = 2048;
            sheetHeight = 1024;
        }

        frameWidth = (float)sheetWidth / WalkFrameCount;
        appliedPpu = sheetHeight / TargetWorldHeightUnits;

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.filterMode = FilterMode.Bilinear;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.maxTextureSize = Mathf.Max(2048, Mathf.NextPowerOfTwo(Mathf.Max(sheetWidth, sheetHeight)));
        importer.spritePixelsPerUnit = appliedPpu;

        // Dùng ISpriteEditorDataProvider (API chuẩn Unity 6) để cắt đều 4 khung ngang và bảo toàn GUID/spriteID khi chạy lại
        SpriteDataProviderFactories factories = new SpriteDataProviderFactories();
        factories.Init();

        ISpriteEditorDataProvider dataProvider = factories.GetSpriteEditorDataProviderFromObject(importer);
        if (dataProvider == null)
        {
            Debug.LogError("[SetupMainCharSpritesUtility] Không khởi tạo được ISpriteEditorDataProvider cho MainChar_WalkSheet.png.");
            return false;
        }

        dataProvider.InitSpriteEditorDataProvider();

        // Lưu lại spriteID cũ theo tên (nếu đã từng cắt trước đó) để không làm hỏng tham chiếu AnimationClip về sau
        Dictionary<string, GUID> existingIdsByName = new Dictionary<string, GUID>(StringComparer.Ordinal);
        SpriteRect[] existingRects = dataProvider.GetSpriteRects();
        if (existingRects != null)
        {
            for (int i = 0; i < existingRects.Length; i++)
            {
                if (existingRects[i] != null && !string.IsNullOrEmpty(existingRects[i].name))
                {
                    existingIdsByName[existingRects[i].name] = existingRects[i].spriteID;
                }
            }
        }

        SpriteRect[] slicedRects = new SpriteRect[WalkFrameCount];
        List<SpriteNameFileIdPair> nameFileIdPairs = new List<SpriteNameFileIdPair>(WalkFrameCount);

        for (int i = 0; i < WalkFrameCount; i++)
        {
            string frameName = $"MainChar_Walk_{i}";
            GUID spriteId = existingIdsByName.TryGetValue(frameName, out GUID existingId) && !existingId.Empty()
                ? existingId
                : GUID.Generate();

            slicedRects[i] = new SpriteRect
            {
                name = frameName,
                spriteID = spriteId,
                rect = new Rect(i * frameWidth, 0f, frameWidth, sheetHeight),
                alignment = SpriteAlignment.BottomCenter,
                pivot = BottomCenterPivot,
                border = Vector4.zero
            };

            nameFileIdPairs.Add(new SpriteNameFileIdPair(frameName, spriteId));
        }

        dataProvider.SetSpriteRects(slicedRects);

        ISpriteNameFileIdDataProvider nameIdProvider = dataProvider.GetDataProvider<ISpriteNameFileIdDataProvider>();
        if (nameIdProvider != null)
        {
            nameIdProvider.SetNameFileIdPairs(nameFileIdPairs);
        }

        dataProvider.Apply();

        // Ghi nhận dữ liệu cắt khung xuống AssetImporter rồi Reimport 1 lần duy nhất
        TextureImporter targetImporter = dataProvider.targetObject as TextureImporter ?? importer;
        targetImporter.SaveAndReimport();
        return true;
    }
}
#endif
