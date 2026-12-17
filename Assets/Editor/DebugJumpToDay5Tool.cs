#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace VongNguyet.EditorTools
{
    /// <summary>
    /// Công cụ Editor giúp nhảy nhanh sang đầu Ngày 5 (hoặc Ngày 5 đã có sẵn Pin + Ăng-ten để test Radio/Ending)
    /// khi đang chạy Play Mode trên SampleScene. Đặt trong Assets/Editor và bọc #if UNITY_EDITOR để không lọt vào bản Build.
    /// </summary>
    public static class DebugJumpToDay5Tool
    {
        private const string MenuJumpDay5Start = "Tools/Vọng Nguyệt/Debug/Jump To Day 5 (Đầu Ngày 5)";
        private const string MenuJumpDay5WithRadioParts = "Tools/Vọng Nguyệt/Debug/Jump To Day 5 (Đủ Pin + Ăng-ten để test Radio)";
        private const string MenuClearSaveData = "Tools/Vọng Nguyệt/Debug/Clear Save Data (Reset về Ngày 1)";

        private static readonly string[] SaveFileNamesToDelete =
        {
            "vongnguyet_save.json",
            "vongnguyet_save.json.tmp"
        };

        // Chỉ xóa khóa tiến độ / hồ sơ người chơi; giữ nguyên cài đặt âm lượng (VN_Audio_*) & hiển thị (VN_Display_*)
        private static readonly string[] ProgressPlayerPrefKeysToDelete =
        {
            "VN_Player_DisplayName"
        };

        private const int TargetDay5 = 5;
        private const string BedroomRoomId = "Ch1_PhongNgu";
        private const string MainHallRoomId = "Ch1_SanhChinh";
        private const string DefaultSpawnId = "Default";

        // Toàn bộ cờ cốt truyện bắt buộc từ Ngày 1 đến hết Ngày 4 (khớp 100% Chapter1Director / RoomDoor / MedicineCabinetUIController)
        private static readonly string[] Day1To4StoryFlags =
        {
            // Ngày 1 & Đêm 1
            "Da_Den_Homestay",
            "Nhan_Chia_Khoa_Kho",
            "Da_Mo_Phong_Kho",
            Chapter1Director.FlagEscortedVanNguyet,
            Chapter1Director.FlagDaSuaCauChi,
            FuseBoxUIController.SolvedFlagId,
            "Da_Doc_Bai_Bao_Cu",
            Chapter1Director.FlagDaNoiChuyenBaQuanGiaDem1,
            Chapter1Director.FlagDaNoiChuyenVanNguyetDem1,
            "San_Sang_Ngu_Dem_1",
            Chapter1Director.FlagDaHoanThanhDem1,

            // Ngày 2 & Ngày 3
            "Kham_Pha_Biet_Thu",
            "Da_Doc_Nhat_Ky_Co_Chu",
            "Da_Xem_Anh_Be_Gai",
            Chapter1Director.FlagBatDauNgay3,
            Chapter1Director.FlagDaKiemTraTiengDongNgay3,

            // Ngày 4
            "Bat_Dau_Tim_Thuoc",
            Chapter1Director.FlagFoundMedicineClue,
            MedicineCabinetUIController.CollectedFlagId,
            "Vuot_Qua_Ngay_4"
        };

        // Các cờ từ giữa Ngày 5 trở đi hoặc cờ tạm cần dọn sạch để trạng thái đầu Ngày 5 luôn sạch
        private static readonly string[] FlagsToClearBeforeDay5 =
        {
            Chapter1Director.FlagEscortingVanNguyet,
            Chapter1Director.FlagDaLapPinRadio,
            Chapter1Director.FlagDaLapAngTenRadio,
            Chapter1Director.FlagDaSuaRadioNgay5,
            Chapter1Director.FlagDaTroChuyenVanNguyetNgay5,
            "Main_Bi_Ngat",
            Chapter1Director.FlagBranchReality,
            Chapter1Director.FlagBranchDream,
            "Thuc_Tinh_Benh_Vien",
            "Hoan_Thanh_Game",
            "Kich_Hoat_Credit",
            "_Ch1_BadEnding_Retry",
            "_Ch1_BadEnding_MainMenu",
            "Nhanh_A_Bo_Mac_Co_Be",
            "Nhanh_B_Giup_Do_Co_Be"
        };

        // Vật phẩm người chơi có trong Kho đồ tính đến hết Ngày 4 (chưa gồm Pin và Ăng-ten Ngày 5)
        private static readonly string[] Day1To4InventoryItemIds =
        {
            "Ch1_ChiaKhoaKho",
            "Ch1_MauBao_ChayXem",
            "Ch1_NhatKyCoChu",
            "Ch1_AnhBeGai",
            "Ch1_LaThu_CoChu"
        };

        // Vật phẩm nhiệm vụ Ngày 5
        private static readonly string[] Day5RadioItemIds =
        {
            Chapter1ObjectiveResolver.ItemIdPinRadio,
            Chapter1ObjectiveResolver.ItemIdAngTenRadio
        };

        // WorldObjectId của các vật phẩm Ngày 1-4 trên SampleScene cần ẩn để tránh trùng lặp
        private static readonly string[] Day1To4WorldObjectIds =
        {
            "ch1_world_chia_khoa_kho",
            "ch1_world_manhthu_trai",
            "ch1_world_manhthu_phai"
        };

        // WorldObjectId của Pin và Ăng-ten Ngày 5 trên SampleScene
        private static readonly string[] Day5RadioWorldObjectIds =
        {
            "ch1_world_pin_radio",
            "ch1_world_angten_radio"
        };

        [MenuItem(MenuJumpDay5Start, true)]
        private static bool ValidateJumpToDay5Start() => Application.isPlaying;

        [MenuItem(MenuJumpDay5Start, false, 300)]
        public static void JumpToDay5Start()
        {
            ExecuteJumpToDay5(includeRadioParts: false);
        }

        [MenuItem(MenuJumpDay5WithRadioParts, true)]
        private static bool ValidateJumpToDay5WithRadioParts() => Application.isPlaying;

        [MenuItem(MenuJumpDay5WithRadioParts, false, 301)]
        public static void JumpToDay5WithRadioParts()
        {
            ExecuteJumpToDay5(includeRadioParts: true);
        }

        [MenuItem(MenuClearSaveData, true)]
        private static bool ValidateClearSaveData() => !Application.isPlaying;

        [MenuItem(MenuClearSaveData, false, 320)]
        public static void ClearSaveData()
        {
            if (Application.isPlaying)
            {
                Debug.LogWarning("[DebugClearSave] Hãy thoát Play Mode trước khi xóa Save Data để tránh xung đột dữ liệu trên RAM.");
                return;
            }

            bool confirmed = EditorUtility.DisplayDialog(
                "Xóa Save Data",
                "Bạn có chắc chắn muốn xóa dữ liệu lưu tiến độ (vongnguyet_save.json) để reset về Ngày 1?\n\nCác thiết lập âm lượng và độ phân giải sẽ được giữ nguyên.",
                "Xóa Save Data",
                "Hủy"
            );

            if (!confirmed)
            {
                return;
            }

            var deletedFiles = new List<string>();
            var deletedPrefKeys = new List<string>();
            string persistentDir = Application.persistentDataPath;

            for (int i = 0; i < SaveFileNamesToDelete.Length; i++)
            {
                string fileName = SaveFileNamesToDelete[i];
                string fullPath = Path.Combine(persistentDir, fileName);
                if (File.Exists(fullPath))
                {
                    File.Delete(fullPath);
                    deletedFiles.Add(fullPath);
                }
            }

            bool prefChanged = false;
            for (int i = 0; i < ProgressPlayerPrefKeysToDelete.Length; i++)
            {
                string key = ProgressPlayerPrefKeysToDelete[i];
                if (PlayerPrefs.HasKey(key))
                {
                    PlayerPrefs.DeleteKey(key);
                    deletedPrefKeys.Add(key);
                    prefChanged = true;
                }
            }

            if (prefChanged)
            {
                PlayerPrefs.Save();
            }

            if (deletedFiles.Count == 0 && deletedPrefKeys.Count == 0)
            {
                Debug.Log($"[DebugClearSave] Không tìm thấy tệp save nào để xóa tại '{persistentDir}'.");
                return;
            }

            var sb = new StringBuilder();
            sb.AppendLine("[DebugClearSave] Đã xóa sạch dữ liệu lưu tiến độ (giữ nguyên cấu hình âm lượng & hiển thị):");
            sb.AppendLine($"  • Tệp đã xóa ({deletedFiles.Count}): {(deletedFiles.Count > 0 ? string.Join(", ", deletedFiles) : "(không có)")}");
            sb.AppendLine($"  • Khóa PlayerPrefs đã xóa ({deletedPrefKeys.Count}): {(deletedPrefKeys.Count > 0 ? string.Join(", ", deletedPrefKeys) : "(không có)")}");
            Debug.Log(sb.ToString());
        }

        private static void ExecuteJumpToDay5(bool includeRadioParts)
        {
            if (!Application.isPlaying)
            {
                Debug.LogWarning("[DebugJumpToDay5] Chỉ có thể chạy lệnh này khi đang ở Play Mode.");
                return;
            }

            GameStateManager gsm = GameStateManager.Instance;
            if (gsm == null)
            {
                Debug.LogWarning("[DebugJumpToDay5] Không tìm thấy GameStateManager.Instance trong Scene hiện tại.");
                return;
            }

            // 1. Ngắt StoryCard / Hội thoại đang mở (nếu vừa bấm Play ở đầu game)
            SkipActiveCutsceneOrDialogue();

            // 2. Dọn các cờ hậu Ngày 5 / cờ tạm và nạp toàn bộ cờ cốt truyện Ngày 1-4
            for (int i = 0; i < FlagsToClearBeforeDay5.Length; i++)
            {
                gsm.RemoveFlag(FlagsToClearBeforeDay5[i]);
            }

            if (gsm.Data != null)
            {
                gsm.Data.currentDay = TargetDay5;
            }

            for (int i = 0; i < Day1To4StoryFlags.Length; i++)
            {
                gsm.SetPuzzleState(Day1To4StoryFlags[i], true);
            }

            // 3. Nạp vật phẩm Kho đồ Ngày 1-4 (và Pin + Ăng-ten nếu chọn chế độ test Radio)
            List<string> loadedItems = SyncInventoryForDay5(includeRadioParts);

            // 4. Đánh dấu đã nhặt và ẩn các WorldItemPickup tương ứng trên Scene để tránh trùng lặp
            List<string> hiddenPickups = SyncWorldPickups(gsm, includeRadioParts);

            // 5. Đồng bộ Chapter1Director (CurrentStage -> Day5_SoTan_Gameplay), dịch chuyển phòng và mở khóa FreeRoam
            if (Chapter1Director.Instance != null)
            {
                Chapter1Director.Instance.SyncEscortFollowerStateFromGameState();
            }

            string targetRoomId = includeRadioParts ? MainHallRoomId : BedroomRoomId;
            if (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.HasRoom(targetRoomId))
            {
                RoomTransitionManager.Instance.TeleportImmediate(targetRoomId, DefaultSpawnId);
            }

            EnsurePlayerVisibleAndFreeRoam(gsm);

            // 6. Làm mới ánh sáng, NPC và dòng Mục tiêu hiện tại trên HUD
            RefreshSceneVisualsAndHud();

            // 7. In báo cáo chi tiết ra Console
            LogJumpSummary(includeRadioParts, targetRoomId, loadedItems, hiddenPickups);
        }

        private static void SkipActiveCutsceneOrDialogue()
        {
            if (StoryCardUIController.Instance != null && StoryCardUIController.Instance.IsShowing)
            {
                StoryCardUIController.Instance.gameObject.SetActive(false);
                StoryCardUIController.Instance.gameObject.SetActive(true);
            }

            if (RoomTransitionManager.Instance != null && RoomTransitionManager.Instance.IsScreenBlack)
            {
                RoomTransitionManager.Instance.SetScreenBlackImmediate(false);
            }

            if (DialogueManager.Instance != null && DialogueManager.Instance.IsDialogueActive)
            {
                DialogueManager.Instance.EndDialogue();
            }
        }

        private static List<string> SyncInventoryForDay5(bool includeRadioParts)
        {
            var loadedItems = new List<string>();
            InventoryManager inventory = InventoryManager.Instance;
            if (inventory == null)
            {
                Debug.LogWarning("[DebugJumpToDay5] Không tìm thấy InventoryManager.Instance — bỏ qua bước nạp vật phẩm.");
                return loadedItems;
            }

            Dictionary<string, ItemData> itemAssetMap = BuildItemDataAssetLookup();

            // Nạp vật phẩm Ngày 1-4
            for (int i = 0; i < Day1To4InventoryItemIds.Length; i++)
            {
                EnsureItemInInventory(inventory, itemAssetMap, Day1To4InventoryItemIds[i], loadedItems);
            }

            // Gỡ thuốc hạ sốt (đã đưa cho Vân Nguyệt cuối Ngày 4) nếu còn sót
            if (inventory.HasItem(Chapter1ObjectiveResolver.ItemIdThuocHaSot))
            {
                inventory.RemoveItem(Chapter1ObjectiveResolver.ItemIdThuocHaSot, 1);
            }

            if (includeRadioParts)
            {
                for (int i = 0; i < Day5RadioItemIds.Length; i++)
                {
                    EnsureItemInInventory(inventory, itemAssetMap, Day5RadioItemIds[i], loadedItems);
                }
            }
            else
            {
                // Chế độ Đầu Ngày 5: đảm bảo Pin & Ăng-ten chưa có trong Kho đồ để test nhặt ngoài bản đồ
                for (int i = 0; i < Day5RadioItemIds.Length; i++)
                {
                    if (inventory.HasItem(Day5RadioItemIds[i]))
                    {
                        inventory.RemoveItem(Day5RadioItemIds[i], 1);
                    }
                }
            }

            return loadedItems;
        }

        private static void EnsureItemInInventory(
            InventoryManager inventory,
            Dictionary<string, ItemData> itemAssetMap,
            string itemId,
            List<string> loadedItems)
        {
            if (inventory.HasItem(itemId))
            {
                loadedItems.Add(itemId + " (đã có sẵn)");
                return;
            }

            ItemData data = inventory.GetItemData(itemId);
            if (data == null && itemAssetMap.TryGetValue(itemId, out ItemData fallbackAsset))
            {
                data = fallbackAsset;
            }

            if (data != null && inventory.AddItem(data))
            {
                loadedItems.Add(itemId);
            }
            else
            {
                Debug.LogWarning($"[DebugJumpToDay5] Không thể thêm vật phẩm '{itemId}' vào InventoryManager.");
            }
        }

        private static Dictionary<string, ItemData> BuildItemDataAssetLookup()
        {
            var map = new Dictionary<string, ItemData>(StringComparer.OrdinalIgnoreCase);
            string[] guids = AssetDatabase.FindAssets("t:ItemData", new[] { "Assets" });
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                ItemData item = AssetDatabase.LoadAssetAtPath<ItemData>(path);
                if (item != null && !string.IsNullOrWhiteSpace(item.itemId) && !map.ContainsKey(item.itemId))
                {
                    map[item.itemId] = item;
                }
            }

            return map;
        }

        private static List<string> SyncWorldPickups(GameStateManager gsm, bool includeRadioParts)
        {
            var hiddenPickups = new List<string>();
            var consumedIds = new HashSet<string>(Day1To4WorldObjectIds, StringComparer.OrdinalIgnoreCase);
            var consumedItemIds = new HashSet<string>(Day1To4InventoryItemIds, StringComparer.OrdinalIgnoreCase);
            consumedItemIds.Add("Ch1_ManhThu_NuaTrai");
            consumedItemIds.Add("Ch1_ManhThu_NuaPhai");

            if (includeRadioParts)
            {
                for (int i = 0; i < Day5RadioWorldObjectIds.Length; i++)
                {
                    consumedIds.Add(Day5RadioWorldObjectIds[i]);
                }

                for (int i = 0; i < Day5RadioItemIds.Length; i++)
                {
                    consumedItemIds.Add(Day5RadioItemIds[i]);
                }
            }

            foreach (string objectId in consumedIds)
            {
                gsm.MarkObjectConsumed(objectId);
            }

            WorldItemPickup[] pickups = UnityEngine.Object.FindObjectsByType<WorldItemPickup>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );

            for (int i = 0; i < pickups.Length; i++)
            {
                WorldItemPickup pickup = pickups[i];
                if (pickup == null) continue;

                SerializedObject so = new SerializedObject(pickup);
                string worldObjId = so.FindProperty("worldObjectId")?.stringValue ?? string.Empty;
                ItemData pickupItem = so.FindProperty("itemData")?.objectReferenceValue as ItemData;
                string pickupItemId = pickupItem != null ? (pickupItem.itemId ?? string.Empty) : string.Empty;

                bool shouldHide = (!string.IsNullOrEmpty(worldObjId) && consumedIds.Contains(worldObjId))
                                  || (!string.IsNullOrEmpty(pickupItemId) && consumedItemIds.Contains(pickupItemId));

                if (shouldHide)
                {
                    if (!string.IsNullOrEmpty(worldObjId))
                    {
                        gsm.MarkObjectConsumed(worldObjId);
                    }

                    if (pickup.gameObject.activeSelf)
                    {
                        pickup.gameObject.SetActive(false);
                    }

                    hiddenPickups.Add(pickup.gameObject.name);
                }
            }

            return hiddenPickups;
        }

        private static void EnsurePlayerVisibleAndFreeRoam(GameStateManager gsm)
        {
            PlayerController player = UnityEngine.Object.FindFirstObjectByType<PlayerController>(FindObjectsInactive.Include);
            if (player != null)
            {
                SpriteRenderer[] renderers = player.GetComponentsInChildren<SpriteRenderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    if (renderers[i] != null)
                    {
                        renderers[i].enabled = true;
                    }
                }
            }

            gsm.ChangeState(GameState.FreeRoam);
        }

        private static void RefreshSceneVisualsAndHud()
        {
            if (PowerOutageLightingController.Instance != null)
            {
                PowerOutageLightingController.Instance.SyncFromGameState(instant: true);
            }

            NpcStoryVisibility[] visibilities = UnityEngine.Object.FindObjectsByType<NpcStoryVisibility>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );
            for (int i = 0; i < visibilities.Length; i++)
            {
                if (visibilities[i] != null)
                {
                    visibilities[i].RefreshVisibility();
                }
            }

            NpcPoseStateController[] poseControllers = UnityEngine.Object.FindObjectsByType<NpcPoseStateController>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None
            );
            for (int i = 0; i < poseControllers.Length; i++)
            {
                if (poseControllers[i] != null)
                {
                    poseControllers[i].RefreshPose();
                }
            }

            if (CurrentObjectiveUIController.Instance != null)
            {
                CurrentObjectiveUIController.Instance.RefreshObjective(animateOnChange: true);
            }
        }

        private static void LogJumpSummary(
            bool includeRadioParts,
            string targetRoomId,
            List<string> loadedItems,
            List<string> hiddenPickups)
        {
            string modeLabel = includeRadioParts
                ? "Đủ Pin + Ăng-ten để test Radio"
                : "Đầu Ngày 5 (chưa nhặt Pin & Ăng-ten)";
            string stageLabel = Chapter1Director.Instance != null
                ? Chapter1Director.Instance.CurrentStage.ToString()
                : "(không có Chapter1Director)";
            string objectiveLabel = CurrentObjectiveUIController.Instance != null
                ? CurrentObjectiveUIController.Instance.CurrentObjective
                : Chapter1ObjectiveResolver.ResolveCurrentObjective(GameStateManager.Instance);

            var sb = new StringBuilder();
            sb.AppendLine($"[DebugJumpToDay5] === NHẢY NHANH THÀNH CÔNG: {modeLabel} ===");
            sb.AppendLine($"  • CurrentDay = {TargetDay5} | CurrentStage = {stageLabel} | Phòng = {targetRoomId}");
            sb.AppendLine($"  • Mục tiêu HUD: {objectiveLabel}");
            sb.AppendLine($"  • Cờ cốt truyện đã nạp ({Day1To4StoryFlags.Length}): {string.Join(", ", Day1To4StoryFlags)}");
            sb.AppendLine($"  • Vật phẩm Kho đồ ({loadedItems.Count}): {(loadedItems.Count > 0 ? string.Join(", ", loadedItems) : "(trống)")}");
            sb.AppendLine($"  • WorldItemPickup đã ẩn ({hiddenPickups.Count}): {(hiddenPickups.Count > 0 ? string.Join(", ", hiddenPickups) : "(không có)")}");
            Debug.Log(sb.ToString());
        }
    }
}
#endif
