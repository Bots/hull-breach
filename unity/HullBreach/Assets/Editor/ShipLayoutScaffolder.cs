using Fusion;
using HullBreach.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Editor
{
    /// <summary>
    /// MVP_PLAN Phase 2.1/2.2 + 4.2/4.3/4.4 + 7.2, collapsed into one
    /// scaffolder so there's an actually-playable MVP loop: Section A
    /// (spawn) -- Airlock 1 (plain button) -- Section B (Conflux Vents)
    /// -- Airlock 2 (gated) -- Section C (Cipher Lock) -- Airlock 3
    /// (gated) -- Section D (Dead Man's Switch) -- Airlock 4 (gated) --
    /// Section E (ExtractionZone). All 3 of MVP_PLAN's puzzle types are
    /// now on the loop, each gating the airlock to the next section.
    ///
    /// Primitives only, deliberately not pretty -- real level-layout
    /// design (hand-placed ProBuilder geometry) was always meant to be
    /// Editor-only work, not something this scaffolder replaces long
    /// term. This exists to prove the LOOP (walk, comms degrade, solve,
    /// gate opens, extract) actually works end to end; the user said
    /// "get an MVP working", so geometry correctness/taste took a back
    /// seat to the loop being real and testable right now.
    ///
    /// Corridors are 28m long -- comms clarity (DefaultClearRadius=8,
    /// DefaultSilentRadius=20) genuinely falls to zero crossing one of
    /// them, so the comms-degradation pitch is actually demonstrated by
    /// the layout, not just implemented in code nobody's distance ever
    /// triggers.
    ///
    /// Replaces DiveSceneScaffolder's old single-room Phase 1.6/2.3
    /// example entirely -- that was explicitly throwaway scaffolding
    /// ("purely so those scripts have something real to compile/wire
    /// against ahead of the actual hand-built layout").
    /// </summary>
    public static class ShipLayoutScaffolder
    {
        private const string GatedAirlockPrefabPath = "Assets/Prefabs/GatedAirlock.prefab";
        private const string PuzzleRoomPrefabPath = "Assets/Prefabs/ConfluxVentsRoom.prefab";
        private const string CipherLockAirlockPrefabPath = "Assets/Prefabs/CipherLockAirlock.prefab";
        private const string CipherLockRoomPrefabPath = "Assets/Prefabs/CipherLockRoom.prefab";
        private const string DeadMansSwitchAirlockPrefabPath = "Assets/Prefabs/DeadMansSwitchAirlock.prefab";
        private const string DeadMansSwitchRoomPrefabPath = "Assets/Prefabs/DeadMansSwitchRoom.prefab";

        // MVP_PLAN Phase 8.3 SFX (Kenney Sci-Fi Sounds / Interface Sounds, both CC0, see Assets/Audio/LICENSE_*.txt).
        private const string DoorOpenClipPath = "Assets/Audio/SFX/door_open.ogg";
        private const string DoorCloseClipPath = "Assets/Audio/SFX/door_close.ogg";
        private const string AlarmClipPath = "Assets/Audio/SFX/alarm_stinger.ogg";
        private const string PuzzleSolveClipPath = "Assets/Audio/SFX/puzzle_solve.ogg";
        private const string PuzzleFailClipPath = "Assets/Audio/SFX/puzzle_fail.ogg";
        private const string InteractClickClipPath = "Assets/Audio/SFX/interact_click.ogg";
        private const string ConfirmButtonClipPath = "Assets/Audio/SFX/confirm_button.ogg";
        private const string LeverPullClipPath = "Assets/Audio/SFX/lever_pull.ogg";
        private const string PlateStepClipPath = "Assets/Audio/SFX/plate_step.ogg";
        private const string ShipHumClipPath = "Assets/Audio/Ambient/ship_hum.ogg";

        // Section centers along Z. Corridor length is the gap between
        // a section's near wall and the next section's far wall.
        // Five sections now (Phase 4.3/4.4 added Cipher Lock and Dead
        // Man's Switch after Conflux Vents, pushing Extraction further
        // down the line): A spawn -> B Conflux Vents -> C Cipher Lock ->
        // D Dead Man's Switch -> E Extraction.
        private const float SectionHalfDepth = 6f;
        private const float SectionHalfWidth = 6f; // 12m square rooms now -- matches the Quaternius 4m grid cleanly (3x3 cells), see BuildSectionRoomVisuals.
        private const float CorridorLength = 28f;
        private const float SectionAZ = 0f;
        private const float SectionBZ = SectionAZ + SectionHalfDepth + CorridorLength + SectionHalfDepth;
        private const float SectionCZ = SectionBZ + SectionHalfDepth + CorridorLength + SectionHalfDepth;
        private const float SectionDZ = SectionCZ + SectionHalfDepth + CorridorLength + SectionHalfDepth;
        private const float SectionEZ = SectionDZ + SectionHalfDepth + CorridorLength + SectionHalfDepth;

        [MenuItem("Tools/Hull Breach/Create MVP Ship Layout")]
        public static void CreateMvpShipLayout()
        {
            _kit = ShipInteriorKit.Prepare();
            NetworkObject airlock1Prefab = CreateAirlockPrefab("Airlock", AirlockPrefabPath, allowDirectInteract: true);
            NetworkObject airlock2Prefab = CreateAirlockPrefab("GatedAirlock", GatedAirlockPrefabPath, allowDirectInteract: false);
            NetworkObject airlock3Prefab = CreateAirlockPrefab("CipherLockAirlock", CipherLockAirlockPrefabPath, allowDirectInteract: false);
            NetworkObject airlock4Prefab = CreateAirlockPrefab("DeadMansSwitchAirlock", DeadMansSwitchAirlockPrefabPath, allowDirectInteract: false);
            NetworkObject puzzleRoomPrefab = CreatePuzzleRoomPrefab();
            NetworkObject cipherLockRoomPrefab = CreateCipherLockRoomPrefab();
            NetworkObject deadMansSwitchRoomPrefab = CreateDeadMansSwitchRoomPrefab();
            NetworkObject buttonPrefab = CreateTestButtonPrefab();
            CreateShipConditionPrefab();

            WireDiveScene(buttonPrefab, airlock1Prefab, airlock2Prefab, airlock3Prefab, airlock4Prefab,
                puzzleRoomPrefab, cipherLockRoomPrefab, deadMansSwitchRoomPrefab);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("ShipLayoutScaffolder: MVP ship layout done.");
        }

        private const string ShipConditionPrefabPath = "Assets/Prefabs/ShipCondition.prefab";

        /// <summary>The networked coin flip for this run's ship condition (space or crashed).</summary>
        private static void CreateShipConditionPrefab()
        {
            if (AssetDatabase.LoadAssetAtPath<NetworkObject>(ShipConditionPrefabPath) != null)
            {
                return;
            }

            GameObject root = new("ShipCondition");
            root.AddComponent<NetworkObject>().MasterOwned();
            root.AddComponent<ShipCondition>();
            PrefabUtility.SaveAsPrefabAsset(root, ShipConditionPrefabPath);
            Object.DestroyImmediate(root);
        }

        // --- Reused from the old DiveSceneScaffolder (same prefab, same path -- this scaffolder supersedes it) ---
        private const string TestButtonPrefabPath = "Assets/Prefabs/TestButtonProp.prefab";

        // True when the procedural ship interior kit's textures are present (see ShipInteriorKit).
        private static bool _kit;
        private const string AirlockPrefabPath = "Assets/Prefabs/Airlock.prefab";

        private static NetworkObject CreateTestButtonPrefab()
        {
            NetworkObject existing = AssetDatabase.LoadAssetAtPath<NetworkObject>(TestButtonPrefabPath);
            if (existing != null && _kit)
            {
                // Its original material was never saved as an asset (renders magenta): give it
                // kit hardware -- a lit push button on a pedestal.
                GameObject contents = PrefabUtility.LoadPrefabContents(TestButtonPrefabPath);
                Renderer r = contents.GetComponent<Renderer>();
                r.sharedMaterial = ShipInteriorKit.Glow(new Color(0.9f, 0.15f, 0.1f), 4f);
                Transform old = contents.transform.Find("Pedestal");
                if (old != null)
                {
                    Object.DestroyImmediate(old.gameObject);
                }

                // The button is scaled (0.6, 0.6, 0.3) and spawns 1m up: a post down to the floor.
                AddPanelChild(contents.transform, "Pedestal", PrimitiveType.Cube, new Vector3(0f, -1.05f, 0.6f), new Vector3(0.5f, 2.2f, 1.6f), Quaternion.identity, ShipInteriorKit.Structural);
                PrefabUtility.SaveAsPrefabAsset(contents, TestButtonPrefabPath);
                PrefabUtility.UnloadPrefabContents(contents);
                return AssetDatabase.LoadAssetAtPath<NetworkObject>(TestButtonPrefabPath);
            }

            if (existing != null)
            {
                return existing; // DiveSceneScaffolder already built this one; DiveSmokeTestRunner still checks for it, so keep spawning it rather than remove.
            }

            GameObject root = GameObject.CreatePrimitive(PrimitiveType.Cube);
            root.name = "TestButtonProp";
            root.transform.localScale = new Vector3(0.6f, 0.6f, 0.3f);
            Renderer renderer = root.GetComponent<Renderer>();
            renderer.sharedMaterial = MakeMaterial(Color.red, emissiveIntensity: 4f);
            root.AddComponent<NetworkObject>().MasterOwned();
            TestButtonProp prop = root.AddComponent<TestButtonProp>();
            var so = new SerializedObject(prop);
            so.FindProperty("_renderer").objectReferenceValue = renderer;
            so.ApplyModifiedPropertiesWithoutUndo();

            System.IO.Directory.CreateDirectory("Assets/Prefabs");
            PrefabUtility.SaveAsPrefabAsset(root, TestButtonPrefabPath);
            Object.DestroyImmediate(root);
            return AssetDatabase.LoadAssetAtPath<NetworkObject>(TestButtonPrefabPath);
        }

        private static NetworkObject CreateAirlockPrefab(string name, string path, bool allowDirectInteract)
        {
            GameObject root = new(name);

            GameObject doorPanel = GameObject.CreatePrimitive(PrimitiveType.Cube);
            doorPanel.name = "DoorPanel";
            doorPanel.transform.SetParent(root.transform, false);
            doorPanel.transform.localScale = new Vector3(4f, 3f, 0.3f);
            Color doorAccent = allowDirectInteract ? new Color(0.9f, 0.6f, 0.1f) : new Color(0.6f, 0.1f, 0.6f);
            doorPanel.GetComponent<Renderer>().sharedMaterial = _kit ? ShipInteriorKit.HullDark : MakeMaterial(doorAccent, emissiveIntensity: 3f);
            BoxCollider blockingCollider = doorPanel.GetComponent<BoxCollider>();
            if (_kit)
            {
                DressDoorPanel(doorPanel.transform, doorAccent);
            }

            root.AddComponent<NetworkObject>().MasterOwned();
            Airlock airlock = root.AddComponent<Airlock>();

            var so = new SerializedObject(airlock);
            so.FindProperty("_doorPanel").objectReferenceValue = doorPanel.transform;
            so.FindProperty("_blockingCollider").objectReferenceValue = blockingCollider;
            so.FindProperty("_openLocalPosition").vector3Value = new Vector3(0f, 3f, 0f);
            so.FindProperty("_allowDirectInteract").boolValue = allowDirectInteract;
            so.FindProperty("_openClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(DoorOpenClipPath);
            so.FindProperty("_closeClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(DoorCloseClipPath);
            so.ApplyModifiedPropertiesWithoutUndo();

            System.IO.Directory.CreateDirectory("Assets/Prefabs");
            PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return AssetDatabase.LoadAssetAtPath<NetworkObject>(path);
        }

        /// <summary>
        /// A pressure door instead of a glowing slab: dark hull plate with a
        /// hazard-striped foot, a lit status bar and a heavy centre seam, on
        /// both faces. Children of the moving DoorPanel, so they lift with it.
        /// The panel is scaled (4, 3, 0.3); child transforms undo that scale.
        /// </summary>
        private static void DressDoorPanel(Transform panel, Color accent)
        {
            Material hazard = DoorHazardMaterial();
            Material glow = ShipInteriorKit.Glow(accent, 6f);
            foreach (float side in new[] { -1f, 1f })
            {
                Quaternion faceRot = Quaternion.Euler(0f, side < 0 ? 0f : 180f, 0f); // Quad faces -Z; flip for the +Z face.
                float z = side * 0.52f;
                AddPanelChild(panel, "HazardFoot", PrimitiveType.Quad, new Vector3(0f, -0.43f, z), new Vector3(1f, 0.12f, 1f), faceRot, hazard);
                AddPanelChild(panel, "StatusBar", PrimitiveType.Cube, new Vector3(0f, 0.02f, side * 0.55f), new Vector3(0.3f, 0.02f, 0.1f), Quaternion.identity, glow);
                AddPanelChild(panel, "Seam", PrimitiveType.Cube, new Vector3(0f, 0f, side * 0.53f), new Vector3(0.008f, 1f, 0.06f), Quaternion.identity, ShipInteriorKit.Rubber);
                AddPanelChild(panel, "Rib", PrimitiveType.Cube, new Vector3(0f, 0.3f, side * 0.6f), new Vector3(0.62f, 0.03f, 0.3f), Quaternion.identity, ShipInteriorKit.Structural);
                AddPanelChild(panel, "Rib", PrimitiveType.Cube, new Vector3(0f, -0.25f, side * 0.6f), new Vector3(0.62f, 0.03f, 0.3f), Quaternion.identity, ShipInteriorKit.Structural);
            }
        }

        private static void AddPanelChild(Transform panel, string name, PrimitiveType type, Vector3 localPos, Vector3 localScale, Quaternion rot, Material m)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(panel, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = rot;
            go.transform.localScale = localScale;
            go.GetComponent<Renderer>().sharedMaterial = m;
        }

        private static Material DoorHazardMaterial()
        {
            const string path = "Assets/Art/Generated/ShipKit/Materials/DoorHazard.mat";
            var m = new Material(Shader.Find("HDRP/Lit")) { name = "DoorHazard" };
            m.SetTexture("_BaseColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Generated/ShipKit/decal_hazard_band.png"));
            m.SetTextureScale("_BaseColorMap", new Vector2(1f, 1f));
            m.SetFloat("_Smoothness", 0.35f);
            HDMaterial.ValidateMaterial(m);
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                existing.CopyPropertiesFromMaterial(m);
                EditorUtility.SetDirty(existing);
                return existing;
            }

            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        private static NetworkObject CreatePuzzleRoomPrefab()
        {
            GameObject root = new("ConfluxVentsRoom");
            root.AddComponent<NetworkObject>().MasterOwned();
            ConfluxVentsPuzzle puzzle = root.AddComponent<ConfluxVentsPuzzle>();

            GameObject console = GameObject.CreatePrimitive(PrimitiveType.Cube);
            console.name = "Console";
            console.transform.SetParent(root.transform, false);
            console.transform.localPosition = new Vector3(0f, 0.5f, 2f);
            console.transform.localScale = new Vector3(1.2f, 1f, 0.6f);
            console.GetComponent<Renderer>().sharedMaterial = MakeMaterial(new Color(0.1f, 0.4f, 0.9f), emissiveIntensity: 3f);
            if (_kit)
            {
                ShipInteriorKit.Skin(console, "console", new Color(0.1f, 0.9f, 0.8f));
            }

            NetworkObject[] leverObjs = new NetworkObject[0]; // levers are plain children, not separate NetworkObjects -- see VentLever's own doc comment.
            for (int i = 0; i < 3; i++)
            {
                GameObject lever = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                lever.name = $"VentLever_{i}";
                lever.transform.SetParent(root.transform, false);
                lever.transform.localPosition = new Vector3(-2f + i * 2f, 0.75f, -2f);
                lever.transform.localScale = new Vector3(0.3f, 0.75f, 0.3f);
                Renderer leverRenderer = lever.GetComponent<Renderer>();
                leverRenderer.sharedMaterial = _kit ? ShipInteriorKit.Hull : MakeMaterial(Color.gray); // VentLever tints this per pull state
                if (_kit)
                {
                    AddPanelChild(lever.transform, "LeverBase", PrimitiveType.Cylinder, new Vector3(0f, -0.95f, 0f), new Vector3(1.9f, 0.06f, 1.9f), Quaternion.identity, ShipInteriorKit.Structural);
                    AddPanelChild(lever.transform, "LeverGrip", PrimitiveType.Cylinder, new Vector3(0f, 1.02f, 0f), new Vector3(1.2f, 0.06f, 1.2f), Quaternion.identity, ShipInteriorKit.Rubber);
                    // Handle arm toward the player side (-Z) with a lit knob, so it reads as a lever, not a pillar.
                    // (Lever is scaled (0.3, 0.75, 0.3); these local sizes undo that.)
                    AddPanelChild(lever.transform, "LeverArm", PrimitiveType.Cube, new Vector3(0f, 0.93f, -1f), new Vector3(0.25f, 0.09f, 2f), Quaternion.identity, ShipInteriorKit.Structural);
                    AddPanelChild(lever.transform, "LeverKnob", PrimitiveType.Sphere, new Vector3(0f, 0.93f, -2.05f), new Vector3(0.5f, 0.2f, 0.5f), Quaternion.identity, ShipInteriorKit.Glow(new Color(0.1f, 0.9f, 0.8f), 6f));
                }

                VentLever leverScript = lever.AddComponent<VentLever>();
                var leverSo = new SerializedObject(leverScript);
                leverSo.FindProperty("_leverIndex").intValue = i;
                leverSo.FindProperty("_renderer").objectReferenceValue = leverRenderer;
                leverSo.FindProperty("_pullClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(LeverPullClipPath);
                leverSo.ApplyModifiedPropertiesWithoutUndo();
            }

            var puzzleSo = new SerializedObject(puzzle);
            puzzleSo.FindProperty("_consoleAnchor").objectReferenceValue = console.transform;
            puzzleSo.FindProperty("_solveClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(PuzzleSolveClipPath);
            puzzleSo.FindProperty("_failClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(PuzzleFailClipPath);
            puzzleSo.ApplyModifiedPropertiesWithoutUndo();

            System.IO.Directory.CreateDirectory("Assets/Prefabs");
            PrefabUtility.SaveAsPrefabAsset(root, PuzzleRoomPrefabPath);
            Object.DestroyImmediate(root);
            return AssetDatabase.LoadAssetAtPath<NetworkObject>(PuzzleRoomPrefabPath);
        }

        private static NetworkObject CreateCipherLockRoomPrefab()
        {
            GameObject root = new("CipherLockRoom");
            root.AddComponent<NetworkObject>().MasterOwned();
            CipherLockPuzzle puzzle = root.AddComponent<CipherLockPuzzle>();

            GameObject display = GameObject.CreatePrimitive(PrimitiveType.Cube);
            display.name = "BulkheadDisplay";
            display.transform.SetParent(root.transform, false);
            display.transform.localPosition = new Vector3(0f, 1f, 2f);
            display.transform.localScale = new Vector3(2f, 1.2f, 0.3f);
            display.GetComponent<Renderer>().sharedMaterial = MakeMaterial(new Color(0.8f, 0.2f, 0.2f), emissiveIntensity: 3f);
            if (_kit)
            {
                ShipInteriorKit.Skin(display, "display", new Color(1f, 0.25f, 0.15f));
            }

            for (int i = 0; i < CipherLockPuzzle.GlyphCount; i++)
            {
                GameObject slot = GameObject.CreatePrimitive(PrimitiveType.Cube);
                slot.name = $"KeypadSlot_{i}";
                slot.transform.SetParent(root.transform, false);
                slot.transform.localPosition = new Vector3(-1.5f + i, 0.75f, -2f);
                slot.transform.localScale = new Vector3(0.6f, 0.6f, 0.3f);
                slot.GetComponent<Renderer>().sharedMaterial = MakeMaterial(Color.gray);
                if (_kit)
                {
                    ShipInteriorKit.Skin(slot, "keypad", new Color(0.2f, 0.45f, 1f));
                }

                KeypadSlot slotScript = slot.AddComponent<KeypadSlot>();
                var slotSo = new SerializedObject(slotScript);
                slotSo.FindProperty("_slotIndex").intValue = i;
                slotSo.FindProperty("_cycleClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(InteractClickClipPath);
                slotSo.ApplyModifiedPropertiesWithoutUndo();
            }

            GameObject confirmButton = GameObject.CreatePrimitive(PrimitiveType.Cube);
            confirmButton.name = "KeypadConfirmButton";
            confirmButton.transform.SetParent(root.transform, false);
            confirmButton.transform.localPosition = new Vector3(2.5f, 0.75f, -2f);
            confirmButton.transform.localScale = new Vector3(0.6f, 0.6f, 0.3f);
            confirmButton.GetComponent<Renderer>().sharedMaterial = MakeMaterial(new Color(0.2f, 0.8f, 0.2f), emissiveIntensity: 4f);
            if (_kit)
            {
                ShipInteriorKit.Skin(confirmButton, "button", new Color(0.2f, 1f, 0.3f));
            }
            KeypadConfirmButton confirmScript = confirmButton.AddComponent<KeypadConfirmButton>();
            var confirmSo = new SerializedObject(confirmScript);
            confirmSo.FindProperty("_confirmClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(ConfirmButtonClipPath);
            confirmSo.ApplyModifiedPropertiesWithoutUndo();

            var puzzleSo = new SerializedObject(puzzle);
            puzzleSo.FindProperty("_displayAnchor").objectReferenceValue = display.transform;
            puzzleSo.FindProperty("_solveClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(PuzzleSolveClipPath);
            puzzleSo.FindProperty("_failClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(PuzzleFailClipPath);
            puzzleSo.ApplyModifiedPropertiesWithoutUndo();

            System.IO.Directory.CreateDirectory("Assets/Prefabs");
            PrefabUtility.SaveAsPrefabAsset(root, CipherLockRoomPrefabPath);
            Object.DestroyImmediate(root);
            return AssetDatabase.LoadAssetAtPath<NetworkObject>(CipherLockRoomPrefabPath);
        }

        private static NetworkObject CreateDeadMansSwitchRoomPrefab()
        {
            GameObject root = new("DeadMansSwitchRoom");
            root.AddComponent<NetworkObject>().MasterOwned();
            DeadMansSwitchPuzzle puzzle = root.AddComponent<DeadMansSwitchPuzzle>();

            for (int i = 0; i < DeadMansSwitchPuzzle.PlateCount; i++)
            {
                GameObject plate = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                plate.name = $"PressurePlate_{i}";
                plate.transform.SetParent(root.transform, false);
                plate.transform.localPosition = new Vector3(-3f + i * 3f, 0.1f, 0f);
                plate.transform.localScale = new Vector3(1.4f, 0.1f, 1.4f);
                plate.GetComponent<Renderer>().sharedMaterial = _kit ? ShipInteriorKit.Glow(new Color(0.95f, 0.7f, 0.1f), 1.5f) : MakeMaterial(new Color(0.9f, 0.8f, 0.1f), emissiveIntensity: 3f);
                if (_kit)
                {
                    AddPanelChild(plate.transform, "PlateRim", PrimitiveType.Cylinder, new Vector3(0f, -0.3f, 0f), new Vector3(1.12f, 0.6f, 1.12f), Quaternion.identity, ShipInteriorKit.Structural);
                }

                BoxCollider trigger = plate.AddComponent<BoxCollider>();
                trigger.isTrigger = true;
                trigger.size = new Vector3(1.4f, 2f, 1.4f);
                trigger.center = new Vector3(0f, 1f, 0f);

                PressurePlate plateScript = plate.AddComponent<PressurePlate>();
                var plateSo = new SerializedObject(plateScript);
                plateSo.FindProperty("_plateIndex").intValue = i;
                plateSo.FindProperty("_stepClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(PlateStepClipPath);
                plateSo.ApplyModifiedPropertiesWithoutUndo();
            }

            var puzzleSo = new SerializedObject(puzzle);
            puzzleSo.FindProperty("_solveClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(PuzzleSolveClipPath);
            puzzleSo.FindProperty("_failClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(PuzzleFailClipPath);
            puzzleSo.ApplyModifiedPropertiesWithoutUndo();

            System.IO.Directory.CreateDirectory("Assets/Prefabs");
            PrefabUtility.SaveAsPrefabAsset(root, DeadMansSwitchRoomPrefabPath);
            Object.DestroyImmediate(root);
            return AssetDatabase.LoadAssetAtPath<NetworkObject>(DeadMansSwitchRoomPrefabPath);
        }

        /// <summary>
        /// Two sparse, flickering amber emergency lights per section
        /// instead of one bright even light -- sells "failing
        /// power on a derelict ship," not "well-lit game level."
        /// Short range + modest intensity on purpose: most of the
        /// 12x12 room should sit in the fog/ambient dark between the
        /// two pools of light, not be fully lit end to end.
        /// </summary>
        private static void BuildEmergencyLighting(Transform parent, float centerZ, SectionTheme theme)
        {
            if (_kit)
            {
                // Wall-mounted beacons: a visible housing and lens, light grazing down the wall.
                foreach ((float s, float dz) in new[] { (-1f, 3f), (1f, -3f) })
                {
                    float wallX = s * ShipInteriorKit.RoomInner;
                    BuildProp(parent, "EmergencyHousing", PrimitiveType.Cube, new Vector3(wallX - s * 0.07f, 2.4f, centerZ + dz), new Vector3(0.14f, 0.22f, 0.36f), ShipInteriorKit.Structural, solid: false);
                    BuildProp(parent, "EmergencyLens", PrimitiveType.Cube, new Vector3(wallX - s * 0.15f, 2.4f, centerZ + dz), new Vector3(0.03f, 0.12f, 0.26f), AccentMaterial(theme.LightColor, 12f), solid: false);
                    BuildFlickerLight(parent, new Vector3(wallX - s * 0.35f, 2.35f, centerZ + dz), theme.LightColor, theme.FlickerFraction);
                }

                return;
            }

            BuildFlickerLight(parent, new Vector3(-SectionHalfWidth + 1.5f, 2.6f, centerZ + SectionHalfDepth - 1.5f), theme.LightColor, theme.FlickerFraction);
            BuildFlickerLight(parent, new Vector3(SectionHalfWidth - 1.5f, 2.6f, centerZ - SectionHalfDepth + 1.5f), theme.LightColor, theme.FlickerFraction);
        }

        /// <summary>
        /// The scene's default "Directional Light" (left over from
        /// whenever this .unity file was first created, long before the
        /// HDRP migration) has no HDAdditionalLightData -- same gap as
        /// BuildFlickerLight had, see its comment. A ship corridor with
        /// no windows to space has no real reason for a bright outdoor-
        /// strength sun light either, so this both fixes the missing
        /// HDRP component AND dials it down to a faint cool fill rather
        /// than deleting it outright (keeps a hand-placed scene object
        /// instead of assuming it's safe to remove).
        /// </summary>
        private static void FixSceneDirectionalLight()
        {
            GameObject directionalLightGo = GameObject.Find("Directional Light");
            if (directionalLightGo == null)
            {
                return;
            }

            Light light = directionalLightGo.GetComponent<Light>();
            if (light == null || light.type != LightType.Directional)
            {
                return;
            }

            HDAdditionalLightData hdLight = directionalLightGo.GetComponent<HDAdditionalLightData>();
            if (hdLight == null)
            {
                hdLight = directionalLightGo.AddComponent<HDAdditionalLightData>();
                HDAdditionalLightData.InitDefaultHDAdditionalLightData(hdLight);
                Debug.Log("[SCAFFOLDER] Added missing HDAdditionalLightData to the scene's Directional Light.");
            }

            light.color = new Color(0.55f, 0.65f, 0.8f); // faint cool fill, not a sun -- there are no windows to space on this layout.
            light.intensity = 0.3f; // Lux by default for directional -- deliberately near-dark, just enough to keep pure-black shadow faces from going fully unlit.
            light.shadows = LightShadows.None;
        }

        private static void BuildFlickerLight(Transform parent, Vector3 position, Color color, float flickerFraction)
        {
            GameObject lightGo = new("EmergencyLight");
            lightGo.transform.SetParent(parent, false);
            lightGo.transform.localPosition = position;

            // HDRP needs the companion HDAdditionalLightData component to
            // treat this as a real HDRP light at all -- a bare
            // AddComponent<Light>() (what this used to do under Built-in
            // RP) has no HDAdditionalLightData, so HDRP's light loop
            // either ignores it or falls back to undefined defaults.
            // GameObjectExtension.AddHDLight is HDRP's own official
            // factory for this (Runtime/Scripting/GameObjectExtension.cs).
            HDAdditionalLightData hdLight = lightGo.AddHDLight(LightType.Point);
            Light light = lightGo.GetComponent<Light>(); // HDAdditionalLightData's own Light reference (legacyLight) is internal to the HDRP assembly; RequireComponent guarantees this sibling Light exists.
            light.color = color; // per-section theme colour (see SectionTheme).
            light.lightUnit = LightUnit.Lumen;
            light.intensity = 300f; // dimmer than HDRP's 600-lumen default point light -- this is meant to read as sparse/failing, not a fully-lit room.
            light.range = 7f;
            light.shadows = LightShadows.None; // real-time shadows from many small point lights would tank batchmode/low-end perf for a purely cosmetic effect.

            LightFlicker flicker = lightGo.AddComponent<LightFlicker>();
            var so = new SerializedObject(flicker);
            so.FindProperty("_light").objectReferenceValue = light;
            so.FindProperty("_baseIntensity").floatValue = light.intensity;
            // LightFlicker's default wobble is +/-0.5 in absolute intensity units -- invisible on a
            // 300-lumen light. Scale it to the light instead.
            so.FindProperty("_flickerAmount").floatValue = light.intensity * flickerFraction;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// Slow-drifting dust/debris particles filling each section --
        /// the single cheapest way to make still air read as "stale,
        /// unfiltered, abandoned" rather than "empty because nobody
        /// modeled anything." Unlit default particle material, no
        /// custom texture needed.
        /// </summary>
        private static void BuildDustMotes(Transform parent, float centerZ)
        {
            GameObject dustGo = new("DustMotes");
            dustGo.transform.SetParent(parent, false);
            dustGo.transform.localPosition = new Vector3(0f, 1.5f, centerZ);

            ParticleSystem ps = dustGo.AddComponent<ParticleSystem>();
            var main = ps.main;
            main.loop = true;
            main.startLifetime = 8f;
            main.startSpeed = 0.1f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.02f);
            main.startColor = new Color(0.6f, 0.55f, 0.45f, 0.35f);
            main.maxParticles = 60;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;

            var emission = ps.emission;
            emission.rateOverTime = 4f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(SectionHalfWidth * 2f - 1f, 2.5f, SectionHalfDepth * 2f - 1f);

            var velocityOverLifetime = ps.velocityOverLifetime;
            velocityOverLifetime.enabled = true;
            velocityOverLifetime.space = ParticleSystemSimulationSpace.Local;
            velocityOverLifetime.x = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
            velocityOverLifetime.y = new ParticleSystem.MinMaxCurve(0.01f, 0.05f);
            velocityOverLifetime.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);

            ParticleSystemRenderer renderer = ps.GetComponent<ParticleSystemRenderer>();
            // Built-in particle shaders don't draw under HDRP; this one does.
            renderer.sharedMaterial = ShipWear.MoteMaterial();
            renderer.maxParticleSize = 0.02f;
        }

        /// <summary>
        /// Mounts a generated warning-sign texture flush against the
        /// given wall as a flat double-sided quad. Double-sided so
        /// facing direction (unverified without a live render) is a
        /// non-issue instead of something that needs checking per-
        /// instance. Uses HDRP's stock HDRP/Unlit shader -- a custom
        /// Built-in-RP CGPROGRAM shader used to do this
        /// (UnlitTransparentDoubleSided.shader, retired by the HDRP
        /// migration, see docs/HDRP_ART_UPGRADE_PLAN.md) but Built-in
        /// shaders don't render under any Scriptable Render Pipeline.
        /// </summary>
        private static void BuildSignage(Transform parent, string texturePath, Vector3 position, float yRotationDegrees)
        {
            Texture2D texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            if (texture == null)
            {
                return; // generated asset not present in this checkout -- skip, room is still fully functional without it.
            }

            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "Signage_" + System.IO.Path.GetFileNameWithoutExtension(texturePath);
            Object.DestroyImmediate(quad.GetComponent<Collider>()); // decal, not something to collide with.
            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = position;
            quad.transform.localRotation = Quaternion.Euler(0f, yRotationDegrees, 0f);

            const float signAspectRatio = 2720f / 1530f; // native generated resolution.
            const float signHeight = 0.9f;
            quad.transform.localScale = new Vector3(signHeight * signAspectRatio, signHeight, 1f);

            Material material = new(Shader.Find(DecalShaderName));
            material.mainTexture = texture; // [MainTexture] on HDRP/Unlit's _UnlitColorMap.
            HDMaterial.SetSurfaceType(material, transparent: true);
            // _DoubleSidedEnable/_CullMode: property names confirmed from HDRP/Unlit's
            // own shipped shader source (Runtime/Material/Unlit/Unlit.shader) -- no
            // public runtime setter exists for this one knob, unlike SetSurfaceType.
            material.SetFloat("_DoubleSidedEnable", 1f);
            material.SetFloat("_CullMode", (float)CullMode.Off);
            quad.GetComponent<Renderer>().sharedMaterial = material;
        }

        /// <summary>
        /// A real PBR diamond-plate floor decal (HDRP/Lit, full
        /// BaseColor+Normal+MaskMap -- see PbrMaterialUpgrade) at each
        /// airlock threshold. A flat quad laid on the floor, not a real
        /// raised grating mesh -- cheap and avoids adding a trip hazard
        /// collider for a purely cosmetic floor marking.
        /// </summary>
        private static void BuildFloorGratingDecal(Transform parent, Vector3 position)
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>(PbrMaterialUpgrade.FloorGratingMaterialPath);
            if (material == null)
            {
                return; // PbrMaterialUpgrade hasn't been run in this checkout yet -- floor stays plain, still fully functional.
            }

            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "FloorGratingDecal";
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = position;
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // lay flat, facing up.
            quad.transform.localScale = new Vector3(2.8f, 2.8f, 1f); // just shy of the 3m-wide corridor/room footprint.
            quad.GetComponent<Renderer>().sharedMaterial = material;
        }

        /// <summary>
        /// emissiveIntensity &gt; 0 makes the surface glow at
        /// `color * emissiveIntensity` regardless of scene lighting --
        /// HDRP/Lit's own _EmissiveColor property, read unconditionally
        /// when no emissive map is assigned (confirmed in
        /// LitBuiltinData.hlsl's GetEmissiveColor(surfaceData), the no-
        /// map overload: `_EmissiveColor * lerp(1, baseColor, _AlbedoAffectEmissive)`,
        /// no _EMISSIVE_COLOR_MAP keyword required). Used for the
        /// colored indicator-light props (buttons, consoles, door
        /// panels) so they read as powered sci-fi tech and actually
        /// trigger DerelictAtmosphere's Bloom pass -- NOT used for the
        /// plain gray structural props (levers, keypad slots), which
        /// have no reason to glow.
        /// </summary>
        private static Material MakeMaterial(Color color, float emissiveIntensity = 0f)
        {
            var material = new Material(Shader.Find("HDRP/Lit")
                ?? Shader.Find("Universal Render Pipeline/Lit")
                ?? Shader.Find("Standard")
                ?? Shader.Find("Legacy Shaders/Diffuse"));
            material.color = color; // [MainColor] on both HDRP/Lit's _BaseColor and URP/Standard's equivalents.

            if (emissiveIntensity > 0f && material.HasProperty("_EmissiveColor"))
            {
                material.SetColor("_EmissiveColor", color * emissiveIntensity);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }

            return material;
        }

        private static void WireDiveScene(NetworkObject buttonPrefab, NetworkObject airlock1Prefab, NetworkObject airlock2Prefab,
            NetworkObject airlock3Prefab, NetworkObject airlock4Prefab,
            NetworkObject puzzleRoomPrefab, NetworkObject cipherLockRoomPrefab, NetworkObject deadMansSwitchRoomPrefab)
        {
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/Dive.unity");
            FixSceneDirectionalLight();

            // Re-load by path AFTER the scene switch -- OpenScene can
            // fake-null references from before it (same reasoning as
            // every other scaffolder here).
            buttonPrefab = AssetDatabase.LoadAssetAtPath<NetworkObject>(TestButtonPrefabPath);
            airlock1Prefab = AssetDatabase.LoadAssetAtPath<NetworkObject>(AirlockPrefabPath);
            airlock2Prefab = AssetDatabase.LoadAssetAtPath<NetworkObject>(GatedAirlockPrefabPath);
            airlock3Prefab = AssetDatabase.LoadAssetAtPath<NetworkObject>(CipherLockAirlockPrefabPath);
            airlock4Prefab = AssetDatabase.LoadAssetAtPath<NetworkObject>(DeadMansSwitchAirlockPrefabPath);
            puzzleRoomPrefab = AssetDatabase.LoadAssetAtPath<NetworkObject>(PuzzleRoomPrefabPath);
            cipherLockRoomPrefab = AssetDatabase.LoadAssetAtPath<NetworkObject>(CipherLockRoomPrefabPath);
            deadMansSwitchRoomPrefab = AssetDatabase.LoadAssetAtPath<NetworkObject>(DeadMansSwitchRoomPrefabPath);

            foreach (string staleName in new[] { "TestRoom", "DiveSceneBootstrap", "ShipLayout" })
            {
                GameObject existing = GameObject.Find(staleName);
                if (existing != null)
                {
                    Object.DestroyImmediate(existing);
                }
            }

            GameObject root = new("ShipLayout");
            root.AddComponent<DerelictAtmosphere>();
            if (_kit)
            {
                ShipWear.CrashScene(root.transform);
            }

            AccentMaterialCache.Clear();

            // Each room gets a doorway in every wall that a corridor joins: A has only a
            // north exit, E only a south entrance, B-D both.
            BuildSectionRoom(root.transform, "SectionA_Spawn", SectionAZ, SectionTheme.Spawn, northDoor: true, southDoor: false);
            BuildCorridor(root.transform, "Corridor_AB", (SectionAZ + SectionBZ) / 2f, CorridorLength);
            BuildSectionRoom(root.transform, "SectionB_ConfluxVents", SectionBZ, SectionTheme.ConfluxVents, northDoor: true, southDoor: true);
            BuildCorridor(root.transform, "Corridor_BC", (SectionBZ + SectionCZ) / 2f, CorridorLength);
            BuildSectionRoom(root.transform, "SectionC_CipherLock", SectionCZ, SectionTheme.CipherLock, northDoor: true, southDoor: true);
            BuildCorridor(root.transform, "Corridor_CD", (SectionCZ + SectionDZ) / 2f, CorridorLength);
            BuildSectionRoom(root.transform, "SectionD_DeadMansSwitch", SectionDZ, SectionTheme.DeadMansSwitch, northDoor: true, southDoor: true);
            BuildCorridor(root.transform, "Corridor_DE", (SectionDZ + SectionEZ) / 2f, CorridorLength);
            BuildSectionRoom(root.transform, "SectionE_Extraction", SectionEZ, SectionTheme.Extraction, northDoor: false, southDoor: true);

            BuildCommsZone(root.transform, "CommsZone_A", "A", new Vector3(0f, 1f, SectionAZ), new Vector3(SectionHalfWidth * 2f, 3f, SectionHalfDepth * 2f + CorridorLength));
            BuildCommsZone(root.transform, "CommsZone_B", "B", new Vector3(0f, 1f, SectionBZ), new Vector3(SectionHalfWidth * 2f, 3f, SectionHalfDepth * 2f + CorridorLength));
            BuildCommsZone(root.transform, "CommsZone_C", "C", new Vector3(0f, 1f, SectionCZ), new Vector3(SectionHalfWidth * 2f, 3f, SectionHalfDepth * 2f + CorridorLength));
            BuildCommsZone(root.transform, "CommsZone_D", "D", new Vector3(0f, 1f, SectionDZ), new Vector3(SectionHalfWidth * 2f, 3f, SectionHalfDepth * 2f + CorridorLength));
            BuildCommsZone(root.transform, "CommsZone_E", "E", new Vector3(0f, 1f, SectionEZ), new Vector3(SectionHalfWidth * 2f, 3f, SectionHalfDepth * 2f));

            GameObject extractionZoneGo = new("ExtractionZone");
            extractionZoneGo.transform.SetParent(root.transform, false);
            extractionZoneGo.transform.localPosition = new Vector3(0f, 1f, SectionEZ);
            BoxCollider extractionCollider = extractionZoneGo.AddComponent<BoxCollider>();
            extractionCollider.size = new Vector3(8f, 3f, 8f);
            extractionCollider.isTrigger = true;
            extractionZoneGo.AddComponent<ExtractionZone>();

            GameObject alarmListenerGo = new("AlarmSfxListener");
            alarmListenerGo.transform.SetParent(root.transform, false);
            AlarmSfxListener alarmListener = alarmListenerGo.AddComponent<AlarmSfxListener>();
            var alarmSo = new SerializedObject(alarmListener);
            alarmSo.FindProperty("_alarmClip").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(AlarmClipPath);
            alarmSo.ApplyModifiedPropertiesWithoutUndo();

            // MVP_PLAN Phase 8.4 art pass: generated warning signage.
            // yRotation picked so the texture reads right-way-round to
            // a player walking the MVP loop's normal direction (south
            // to north); UNVERIFIED without a live render -- see
            // unity-headless-rendering in the project wiki. The decal
            // shader is double-sided either way, so a wrong guess here
            // means "readable from the other side first," not invisible.
            // x=3.6: beside the doorway (centred on the wall panel right of it), not in the opening.
            if (!_kit)
            {
            BuildSignage(root.transform, SignAirlockPath, new Vector3(3.6f, 1.8f, SectionAZ + SectionHalfDepth - 0.05f), yRotationDegrees: 0f);
            BuildSignage(root.transform, SignCipherLockPath, new Vector3(3.6f, 1.8f, SectionCZ + SectionHalfDepth - 0.05f), yRotationDegrees: 0f);
            BuildSignage(root.transform, SignExtractionPath, new Vector3(3.6f, 1.8f, SectionEZ - SectionHalfDepth + 0.05f), yRotationDegrees: 180f);

            // HDRP migration Phase 3a (docs/HDRP_ART_UPGRADE_PLAN.md):
            // a real PBR diamond-plate floor grating decal at every
            // airlock threshold -- the classic "this is a hull
            // breach/hazard transition point" sci-fi floor marking.
            // Z positions reused from the airlock spawn points computed
            // just below this block.
            float airlock1FloorZ = SectionAZ + SectionHalfDepth + 0.5f;
            float airlock2FloorZ = SectionBZ + SectionHalfDepth + 0.5f;
            float airlock3FloorZ = SectionCZ + SectionHalfDepth + 0.5f;
            float airlock4FloorZ = SectionDZ + SectionHalfDepth + 0.5f;
            BuildFloorGratingDecal(root.transform, new Vector3(0f, 0.01f, airlock1FloorZ));
            BuildFloorGratingDecal(root.transform, new Vector3(0f, 0.01f, airlock2FloorZ));
            BuildFloorGratingDecal(root.transform, new Vector3(0f, 0.01f, airlock3FloorZ));
            BuildFloorGratingDecal(root.transform, new Vector3(0f, 0.01f, airlock4FloorZ));
            }

            // Ambient hum: one global 2D looping source, not per-section
            // 3D placement -- a real derelict ship would want localized
            // engine/vent hum per corridor, but that's real Phase 8
            // polish scope, not this pass (same "cheap, not final" bar
            // as everything else this scaffolder builds).
            GameObject ambientGo = new("AmbientShipHum");
            ambientGo.transform.SetParent(root.transform, false);
            AudioSource ambientSource = ambientGo.AddComponent<AudioSource>();
            ambientSource.clip = AssetDatabase.LoadAssetAtPath<AudioClip>(ShipHumClipPath);
            ambientSource.loop = true;
            ambientSource.playOnAwake = false; // AmbientLoop starts it (random offset, Ambience volume group).
            ambientSource.spatialBlend = 0f;
            // Quieter than before (was 0.35): it's now only the bed under each section's own
            // positional ambience, not the ship's only sound.
            SetAmbientLoop(ambientGo.AddComponent<HullBreach.Audio.AmbientLoop>(), ambientSource, 0.2f);

            float airlock1Z = SectionAZ + SectionHalfDepth + 0.5f;
            float airlock2Z = SectionBZ + SectionHalfDepth + 0.5f;
            float airlock3Z = SectionCZ + SectionHalfDepth + 0.5f;
            float airlock4Z = SectionDZ + SectionHalfDepth + 0.5f;

            GameObject bootstrapGo = new("DiveSceneBootstrap");
            DiveSceneBootstrap bootstrap = bootstrapGo.AddComponent<DiveSceneBootstrap>();
            var so = new SerializedObject(bootstrap);
            so.FindProperty("_shipConditionPrefab").objectReferenceValue = AssetDatabase.LoadAssetAtPath<NetworkObject>(ShipConditionPrefabPath);
            so.FindProperty("_testButtonPrefab").objectReferenceValue = buttonPrefab;
            so.FindProperty("_testButtonSpawnPosition").vector3Value = new Vector3(2f, 1f, SectionAZ);
            so.FindProperty("_airlockPrefab").objectReferenceValue = airlock1Prefab;
            so.FindProperty("_airlockSpawnPosition").vector3Value = new Vector3(0f, 1.5f, airlock1Z);
            so.FindProperty("_gatedAirlockPrefab").objectReferenceValue = airlock2Prefab;
            so.FindProperty("_gatedAirlockSpawnPosition").vector3Value = new Vector3(0f, 1.5f, airlock2Z);
            so.FindProperty("_puzzleRoomPrefab").objectReferenceValue = puzzleRoomPrefab;
            so.FindProperty("_puzzleRoomSpawnPosition").vector3Value = new Vector3(0f, 0f, SectionBZ);
            so.FindProperty("_cipherLockAirlockPrefab").objectReferenceValue = airlock3Prefab;
            so.FindProperty("_cipherLockAirlockSpawnPosition").vector3Value = new Vector3(0f, 1.5f, airlock3Z);
            so.FindProperty("_cipherLockRoomPrefab").objectReferenceValue = cipherLockRoomPrefab;
            so.FindProperty("_cipherLockRoomSpawnPosition").vector3Value = new Vector3(0f, 0f, SectionCZ);
            so.FindProperty("_deadMansSwitchAirlockPrefab").objectReferenceValue = airlock4Prefab;
            so.FindProperty("_deadMansSwitchAirlockSpawnPosition").vector3Value = new Vector3(0f, 1.5f, airlock4Z);
            so.FindProperty("_deadMansSwitchRoomPrefab").objectReferenceValue = deadMansSwitchRoomPrefab;
            so.FindProperty("_deadMansSwitchRoomSpawnPosition").vector3Value = new Vector3(0f, 0f, SectionDZ);
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            Debug.Log("ShipLayoutScaffolder: wired ShipLayout + DiveSceneBootstrap into Dive.unity " +
                $"(button={(buttonPrefab == null ? "NULL" : "ok")}, airlock1={(airlock1Prefab == null ? "NULL" : "ok")}, " +
                $"airlock2={(airlock2Prefab == null ? "NULL" : "ok")}, puzzle={(puzzleRoomPrefab == null ? "NULL" : "ok")}, " +
                $"airlock3={(airlock3Prefab == null ? "NULL" : "ok")}, cipherLockRoom={(cipherLockRoomPrefab == null ? "NULL" : "ok")}, " +
                $"airlock4={(airlock4Prefab == null ? "NULL" : "ok")}, deadMansSwitchRoom={(deadMansSwitchRoomPrefab == null ? "NULL" : "ok")}).");
        }

        // Doorway where a corridor meets a room wall. Half-width matches the Kenney corridor
        // tube's inner wall (its +/-X inner faces sit at 0.4 of the 1m mesh, x3 scale = 1.2m);
        // height matches the tube's inner ceiling (0.9 of the mesh, x3 scale, minus the -0.5
        // offset it is placed at = 2.2m). Measured from triangle data, not guessed.
        private const float DoorwayHalfWidth = 1.2f;
        private const float DoorwayHeight = 2.2f;

        private static void BuildSectionRoom(Transform parent, string name, float centerZ, SectionTheme theme, bool northDoor, bool southDoor)
        {
            GameObject section = new(name);
            section.transform.SetParent(parent, false);

            BuildFloor(section.transform, new Vector3(0f, -0.5f, centerZ), new Vector3(SectionHalfWidth * 2f, 1f, SectionHalfDepth * 2f), visible: false);
            BuildEndWallCollision(section.transform, $"{name}_North", centerZ + SectionHalfDepth, northDoor);
            BuildEndWallCollision(section.transform, $"{name}_South", centerZ - SectionHalfDepth, southDoor);
            BuildWall(section.transform, $"{name}_East", new Vector3(SectionHalfWidth, 1.5f, centerZ), new Vector3(0.3f, 3f, SectionHalfDepth * 2f), visible: false);
            BuildWall(section.transform, $"{name}_West", new Vector3(-SectionHalfWidth, 1.5f, centerZ), new Vector3(0.3f, 3f, SectionHalfDepth * 2f), visible: false);

            if (_kit)
            {
                char letter = name[7]; // "SectionA_..." -> 'A'
                ShipInteriorKit.BuildRoom(section.transform, name, centerZ, northDoor, southDoor, theme.AccentColor,
                    AccentMaterial(theme.AccentColor, 4f), letter, DoorwayHalfWidth, DoorwayHeight, theme.DeadFixtures,
                    windowSide: letter == 'A' ? 1 : letter == 'E' ? -1 : 0);
            }
            else
            {
                BuildSectionRoomVisuals(section.transform, centerZ, northDoor, southDoor);
                BuildAccentStrips(section.transform, centerZ, theme.AccentColor, northDoor, southDoor);
            }
            BuildEmergencyLighting(section.transform, centerZ, theme);
            BuildDustMotes(section.transform, centerZ);
            BuildSectionDressing(section.transform, centerZ, theme);
            if (_kit)
            {
                ShipWear.ScatterDebris(section.transform, centerZ, (char)('A' + (int)theme.Dressing % 5), northDoor, southDoor,
                    theme.Dressing == SectionDressing.Extraction ? 4f : 2.5f);
            }
            if (_kit)
            {
                BotsoneBranding.BrandRoom(section.transform, centerZ, (char)('A' + (int)theme.Dressing % 5));
            }
            if (_kit)
            {
                ShipWear.PipeRoom(section.transform, centerZ, (char)('A' + (int)theme.Dressing % 5),
                    theme.Dressing == SectionDressing.Spawn ? 1 : theme.Dressing == SectionDressing.Extraction ? -1 : 0);
                ShipWear.LivedRoom(section.transform, centerZ, (char)('A' + (int)theme.Dressing % 5), northDoor, southDoor,
                    theme.Dressing == SectionDressing.Extraction ? 4f : 2.5f);
                ShipWear.TracesRoom(section.transform, centerZ, (char)('A' + (int)theme.Dressing % 5), northDoor, southDoor);
            }
            if (_kit)
            {
                ShipWear.CrashRoom(section.transform, centerZ, (char)('A' + (int)theme.Dressing % 5), northDoor, southDoor, DoorwayHalfWidth,
                    theme.Dressing == SectionDressing.Extraction ? 4f : 2.5f, theme.Dressing == SectionDressing.Spawn ? 1 : theme.Dressing == SectionDressing.Extraction ? -1 : 0);
            }

            // A bare 12x12x3 m metal room: short, bright reflections. Reverb zones are spheres,
            // so full strength covers the floor and it fades out through the doorways.
            BuildReverbZone(section.transform, "RoomReverb", new Vector3(0f, 1.5f, centerZ), AudioReverbPreset.Stoneroom, 5f, 8f);
        }

        /// <summary>
        /// A north/south room wall's collision. Solid when no corridor
        /// joins it; otherwise two pieces either side of a doorway, so
        /// players can walk from the room into the corridor (where the
        /// airlock door is the real barrier). No lintel collider: the
        /// corridors have no ceiling collider either, and nobody can
        /// jump 2.2m.
        /// </summary>
        private static void BuildEndWallCollision(Transform parent, string name, float z, bool hasDoor)
        {
            if (!hasDoor)
            {
                BuildWall(parent, name, new Vector3(0f, 1.5f, z), new Vector3(SectionHalfWidth * 2f, 3f, 0.3f), visible: false);
                return;
            }

            float pieceWidth = SectionHalfWidth - DoorwayHalfWidth;
            float pieceCenterX = DoorwayHalfWidth + pieceWidth / 2f;
            BuildWall(parent, $"{name}_W", new Vector3(-pieceCenterX, 1.5f, z), new Vector3(pieceWidth, 3f, 0.3f), visible: false);
            BuildWall(parent, $"{name}_E", new Vector3(pieceCenterX, 1.5f, z), new Vector3(pieceWidth, 3f, 0.3f), visible: false);
        }

        private const string QuaterniusWallPath = "Assets/Art/Quaternius_ModularSciFi/FBX/ShortWall_MetalPlates_Straight.fbx";
        private const string QuaterniusFloorPath = "Assets/Art/Quaternius_ModularSciFi/FBX/Platform_Metal.fbx";
        private const float QuaterniusGridCell = 4f; // confirmed via Tools/Hull Breach/Debug/Probe Quaternius Bounds: wall panel size=(0,1,4), floor tile size=(4,0,4).

        // MVP_PLAN Phase 8.4 art pass: generated signage/decal textures (Nano Banana / Gemini).
        private const string SignAirlockPath = "Assets/Art/Generated/Decals/sign_airlock.png";
        private const string SignCipherLockPath = "Assets/Art/Generated/Decals/sign_cipherlock.png";
        private const string SignExtractionPath = "Assets/Art/Generated/Decals/sign_extraction.png";
        private const string DecalShaderName = "HDRP/Unlit";

        /// <summary>
        /// Section rooms are now exactly 12x12 (3x3 Quaternius 4m grid
        /// cells per the collision primitives above, which stayed at
        /// their original transforms per the corridor-texturing
        /// precedent -- only the visible renderers are the new asset,
        /// collision is untouched primitives with disabled renderers).
        /// The wall panel's own pivot sits at a 4x4 cell's CENTER with
        /// the mesh offset to that cell's +local-X edge (confirmed via
        /// the bounds probe: size.x=0, center.x=2) -- each wall
        /// instance below is wrapped in a "mount" empty recentered so
        /// the rendered panel's world center lands exactly on the
        /// mount's position, so mount placement/rotation math doesn't
        /// have to account for that off-center pivot.
        /// </summary>
        private static void BuildSectionRoomVisuals(Transform parent, float centerZ, bool northDoor, bool southDoor)
        {
            GameObject wallPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(QuaterniusWallPath);
            GameObject floorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(QuaterniusFloorPath);
            if (wallPrefab == null || floorPrefab == null)
            {
                return; // Art pack not present in this checkout -- room stays primitives, still fully functional.
            }

            // Floor: 3x3 grid of 4x4 tiles, pivot already centered per cell (center=(0,0,0)) so no recenter offset needed.
            for (int ix = 0; ix < 3; ix++)
            {
                for (int iz = 0; iz < 3; iz++)
                {
                    float x = (ix - 1) * QuaterniusGridCell;
                    float z = centerZ + (iz - 1) * QuaterniusGridCell;
                    GameObject tile = (GameObject)PrefabUtility.InstantiatePrefab(floorPrefab, parent);
                    tile.name = $"FloorVisual_{ix}_{iz}";
                    // y=0 = top of the walkable floor collider and bottom of the wall panels.
                    // Platform_Metal is a zero-thickness plane, so anything lower leaves a
                    // see-through gap under every wall.
                    tile.transform.localPosition = new Vector3(x, 0f, z);

                    // Ceiling: same tile flipped upside down (its only face points +Y, so
                    // flipped it faces down into the room) at the top of the 3m walls.
                    // Without it, looking up showed the dark ambient sky, which reads as black.
                    GameObject ceiling = (GameObject)PrefabUtility.InstantiatePrefab(floorPrefab, parent);
                    ceiling.name = $"CeilingVisual_{ix}_{iz}";
                    ceiling.transform.localPosition = new Vector3(x, 3f, z);
                    ceiling.transform.localRotation = Quaternion.Euler(180f, 0f, 0f);
                }
            }

            // Walls: 3 segments per side, each a 4x4 cell. North/South run along world X and need the panel's
            // local-Z length axis rotated 90 degrees onto world X; East/West run along world Z.
            // Facing, measured from triangle winding (no render needed): the panel's ONLY visible face
            // points along its local -X, and HDRP culls the back. Each rotation below turns local -X
            // toward the room center (Unity: Euler(0,90,0) maps -X to +Z, Euler(0,-90,0) maps -X to -Z).
            // Getting the sign wrong makes that wall invisible from inside the room.
            for (int i = 0; i < 3; i++)
            {
                float x = (i - 1) * QuaterniusGridCell;
                bool isMiddle = i == 1;
                if (isMiddle && northDoor)
                {
                    BuildDoorwayWallVisuals(parent, wallPrefab, centerZ + SectionHalfDepth, yRotationDegrees: -90f, intoRoomZ: -1f);
                }
                else
                {
                    BuildWallVisual(parent, wallPrefab, new Vector3(x, 1.5f, centerZ + SectionHalfDepth), yRotationDegrees: -90f); // faces -Z, into the room
                }

                if (isMiddle && southDoor)
                {
                    BuildDoorwayWallVisuals(parent, wallPrefab, centerZ - SectionHalfDepth, yRotationDegrees: 90f, intoRoomZ: 1f);
                }
                else
                {
                    BuildWallVisual(parent, wallPrefab, new Vector3(x, 1.5f, centerZ - SectionHalfDepth), yRotationDegrees: 90f); // faces +Z, into the room
                }

                float z = centerZ + (i - 1) * QuaterniusGridCell;
                BuildWallVisual(parent, wallPrefab, new Vector3(SectionHalfWidth, 1.5f, z), yRotationDegrees: 0f);
                BuildWallVisual(parent, wallPrefab, new Vector3(-SectionHalfWidth, 1.5f, z), yRotationDegrees: 180f);
            }
        }

        /// <summary>
        /// Replaces the middle 4m panel of a north/south wall with a
        /// doorway: a jamb either side and a lintel above, all the
        /// same wall panel scaled down. Pulled 2cm into the room so
        /// they don't z-fight with the corridor tube's end rim, which
        /// sits exactly in the wall plane.
        /// </summary>
        private static void BuildDoorwayWallVisuals(Transform parent, GameObject wallPrefab, float wallZ, float yRotationDegrees, float intoRoomZ)
        {
            float z = wallZ + intoRoomZ * 0.02f;
            float jambWidth = QuaterniusGridCell / 2f - DoorwayHalfWidth;
            float jambCenterX = DoorwayHalfWidth + jambWidth / 2f;
            const float wallHeight = 3f;
            float lintelHeight = wallHeight - DoorwayHeight;

            BuildWallVisual(parent, wallPrefab, new Vector3(-jambCenterX, wallHeight / 2f, z), yRotationDegrees, width: jambWidth);
            BuildWallVisual(parent, wallPrefab, new Vector3(jambCenterX, wallHeight / 2f, z), yRotationDegrees, width: jambWidth);
            BuildWallVisual(parent, wallPrefab, new Vector3(0f, DoorwayHeight + lintelHeight / 2f, z), yRotationDegrees,
                width: DoorwayHalfWidth * 2f, height: lintelHeight);
        }

        /// <summary>
        /// One mount+panel pair. The panel's native size is 4m long
        /// (local Z) by 1m tall; width/height scale it to fit. The
        /// panel is recentered under the mount using the probe's
        /// measured center=(2, 0.5, 0) -- only the Y part scales with
        /// height, and Z is already centred -- then the mount itself
        /// is placed/rotated. Rotation happens around the mount's own
        /// origin, which coincides with the panel's visual center, so
        /// it rotates in place correctly.
        /// </summary>
        private static void BuildWallVisual(Transform parent, GameObject wallPrefab, Vector3 position, float yRotationDegrees,
            float width = QuaterniusGridCell, float height = 3f)
        {
            const float nativeCenterX = 2f;
            const float nativeCenterY = 0.5f;

            GameObject mount = new("WallVisualMount");
            mount.transform.SetParent(parent, false);
            mount.transform.localPosition = position;
            mount.transform.localRotation = Quaternion.Euler(0f, yRotationDegrees, 0f);

            GameObject panel = (GameObject)PrefabUtility.InstantiatePrefab(wallPrefab, mount.transform);
            panel.name = "WallPanel";
            panel.transform.localScale = new Vector3(1f, height, width / QuaterniusGridCell);
            panel.transform.localPosition = new Vector3(-nativeCenterX, -nativeCenterY * height, 0f);
        }

        // --- Section look pass (docs/HDRP_ART_UPGRADE_PLAN.md Phase 4) ---

        private enum SectionDressing { Spawn, ConfluxVents, CipherLock, DeadMansSwitch, Extraction }

        /// <summary>
        /// What makes each section read as its own place: the colour of
        /// its emergency lights and wall accent strips, how hard the
        /// lights flicker, and which set of props it gets. Colours
        /// follow each room's job: amber staging, teal coolant vents,
        /// cold blue data, alarm red, and green for the way out.
        /// </summary>
        private readonly struct SectionTheme
        {
            public readonly Color LightColor;
            public readonly Color AccentColor;
            public readonly float FlickerFraction;
            public readonly SectionDressing Dressing;
            public readonly int DeadFixtures; // ceiling lights out of 6 that have failed: how much of the room is left to the emergency lights.

            private SectionTheme(Color lightColor, Color accentColor, float flickerFraction, SectionDressing dressing, int deadFixtures)
            {
                LightColor = lightColor;
                AccentColor = accentColor;
                FlickerFraction = flickerFraction;
                Dressing = dressing;
                DeadFixtures = deadFixtures;
            }

            public static readonly SectionTheme Spawn = new(new Color(1f, 0.55f, 0.2f), new Color(1f, 0.5f, 0.1f), 0.25f, SectionDressing.Spawn, 1);
            public static readonly SectionTheme ConfluxVents = new(new Color(0.35f, 0.9f, 0.85f), new Color(0.1f, 0.9f, 0.8f), 0.2f, SectionDressing.ConfluxVents, 2);
            public static readonly SectionTheme CipherLock = new(new Color(0.55f, 0.7f, 1f), new Color(0.2f, 0.45f, 1f), 0.15f, SectionDressing.CipherLock, 1);
            public static readonly SectionTheme DeadMansSwitch = new(new Color(1f, 0.25f, 0.15f), new Color(1f, 0.1f, 0.05f), 0.5f, SectionDressing.DeadMansSwitch, 5);
            public static readonly SectionTheme Extraction = new(new Color(0.5f, 1f, 0.55f), new Color(0.2f, 1f, 0.3f), 0.1f, SectionDressing.Extraction, 0);
        }

        // Kit materials already upgraded to PBR by PbrMaterialUpgrade -- reused for props so they
        // match the walls and corridors instead of reading as flat-coloured primitives.
        private const string DarkHullMaterialPath = "Assets/Art/Kenney_SpaceKit/Models/Materials/metalDark.mat";
        private const string PanelMetalMaterialPath = "Assets/Art/Kenney_SpaceKit/Models/Materials/metal.mat";
        private const string HazardStripeMaterialPath = "Assets/Art/Kenney_SpaceKit/Models/Materials/metalRed.mat";

        // One emissive material per accent colour per build, instead of one per strip.
        private static readonly System.Collections.Generic.Dictionary<(Color, float), Material> AccentMaterialCache = new();

        private static Material AccentMaterial(Color color, float emissiveIntensity = 2.5f)
        {
            if (!AccentMaterialCache.TryGetValue((color, emissiveIntensity), out Material material))
            {
                material = MakeMaterial(color, emissiveIntensity);
                AccentMaterialCache[(color, emissiveIntensity)] = material;
            }

            return material;
        }

        private static GameObject BuildProp(Transform parent, string name, PrimitiveType type, Vector3 position, Vector3 scale,
            Material material, bool solid, Quaternion? rotation = null)
        {
            GameObject prop = GameObject.CreatePrimitive(type);
            prop.name = name;
            prop.transform.SetParent(parent, false);
            prop.transform.localPosition = position;
            prop.transform.localScale = scale;
            prop.transform.localRotation = rotation ?? Quaternion.identity;
            if (!solid)
            {
                Object.DestroyImmediate(prop.GetComponent<Collider>());
            }

            if (material != null)
            {
                prop.GetComponent<Renderer>().sharedMaterial = material;
            }

            return prop;
        }

        /// <summary>
        /// A thin glowing strip along the top of every wall in the
        /// section's accent colour, broken at doorways, plus a frame
        /// around each doorway so exits read at a glance even in the
        /// dark. Sits just inside the collision walls (inner face at
        /// 5.85m) so nothing can touch it.
        /// </summary>
        private static void BuildAccentStrips(Transform parent, float centerZ, Color accent, bool northDoor, bool southDoor)
        {
            Material material = AccentMaterial(accent);
            const float y = 2.85f;
            const float thickness = 0.05f;
            const float inset = 5.92f;
            const float length = 11.8f;

            BuildProp(parent, "AccentStrip_East", PrimitiveType.Cube, new Vector3(inset, y, centerZ), new Vector3(thickness, thickness, length), material, solid: false);
            BuildProp(parent, "AccentStrip_West", PrimitiveType.Cube, new Vector3(-inset, y, centerZ), new Vector3(thickness, thickness, length), material, solid: false);

            foreach ((bool hasDoor, float sign, string side) in new[] { (northDoor, 1f, "North"), (southDoor, -1f, "South") })
            {
                float z = centerZ + sign * inset;
                if (!hasDoor)
                {
                    BuildProp(parent, $"AccentStrip_{side}", PrimitiveType.Cube, new Vector3(0f, y, z), new Vector3(length, thickness, thickness), material, solid: false);
                    continue;
                }

                float pieceLength = length / 2f - DoorwayHalfWidth - 0.1f;
                float pieceCenterX = DoorwayHalfWidth + 0.1f + pieceLength / 2f;
                BuildProp(parent, $"AccentStrip_{side}_W", PrimitiveType.Cube, new Vector3(-pieceCenterX, y, z), new Vector3(pieceLength, thickness, thickness), material, solid: false);
                BuildProp(parent, $"AccentStrip_{side}_E", PrimitiveType.Cube, new Vector3(pieceCenterX, y, z), new Vector3(pieceLength, thickness, thickness), material, solid: false);

                // Doorway frame: two uprights and a header, just inside the opening's edge.
                float frameZ = centerZ + sign * (SectionHalfDepth - 0.05f);
                float frameX = DoorwayHalfWidth + 0.04f;
                BuildProp(parent, $"DoorFrame_{side}_W", PrimitiveType.Cube, new Vector3(-frameX, DoorwayHeight / 2f, frameZ), new Vector3(thickness, DoorwayHeight, thickness), material, solid: false);
                BuildProp(parent, $"DoorFrame_{side}_E", PrimitiveType.Cube, new Vector3(frameX, DoorwayHeight / 2f, frameZ), new Vector3(thickness, DoorwayHeight, thickness), material, solid: false);
                BuildProp(parent, $"DoorFrame_{side}_Top", PrimitiveType.Cube, new Vector3(0f, DoorwayHeight + 0.04f, frameZ), new Vector3(frameX * 2f + thickness, thickness, thickness), material, solid: false);
            }
        }

        /// <summary>
        /// Section-specific props. Everything stays out of the middle
        /// of the room, where the puzzle prefabs spawn (within about
        /// 3.5m of centre in X and 2.5m in Z, 4m each way for the
        /// extraction zone), and out of the doorway lanes (|x| &lt; 2
        /// near the north and south walls). Solid props keep their
        /// colliders so players can't walk through them.
        /// </summary>
        private static void BuildSectionDressing(Transform parent, float centerZ, SectionTheme theme)
        {
            if (_kit && AssetDatabase.IsValidFolder(ThirdPartyProps.Root))
            {
                char letter = theme.Dressing switch
                {
                    SectionDressing.Spawn => 'A',
                    SectionDressing.ConfluxVents => 'B',
                    SectionDressing.CipherLock => 'C',
                    SectionDressing.DeadMansSwitch => 'D',
                    _ => 'E',
                };
                ThirdPartyProps.DressSection(parent, centerZ, letter);
            }

            Material darkHull = _kit ? ShipInteriorKit.Structural : AssetDatabase.LoadAssetAtPath<Material>(DarkHullMaterialPath);
            Material panelMetal = _kit ? ShipInteriorKit.HullDark : AssetDatabase.LoadAssetAtPath<Material>(PanelMetalMaterialPath);
            Material hazard = AssetDatabase.LoadAssetAtPath<Material>(HazardStripeMaterialPath);
            Material grating = AssetDatabase.LoadAssetAtPath<Material>(PbrMaterialUpgrade.FloorGratingMaterialPath);
            Material accent = AccentMaterial(theme.AccentColor);

            GameObject dressing = new("Dressing");
            dressing.transform.SetParent(parent, false);
            Transform root = dressing.transform;

            switch (theme.Dressing)
            {
                case SectionDressing.Spawn:
                    // Staging area: a row of crew lockers on the west wall and a stack of supply crates.
                    for (int i = 0; i < 4; i++)
                    {
                        float z = centerZ - 2.4f + i * 0.85f;
                        GameObject locker = BuildProp(root, $"Locker_{i}", PrimitiveType.Cube, new Vector3(-5.45f, 1f, z), new Vector3(0.7f, 2f, 0.8f), panelMetal, solid: true);
                        if (_kit)
                        {
                            ShipInteriorKit.Skin(locker, "locker", theme.AccentColor);
                            continue; // the modelled locker has its own lit name plate
                        }

                        BuildProp(root, $"LockerLight_{i}", PrimitiveType.Cube, new Vector3(-5.08f, 1.7f, z), new Vector3(0.02f, 0.06f, 0.3f), accent, solid: false);
                    }

                    BuildCrateStack(root, new Vector3(4.6f, 0f, centerZ + 4.3f), new Vector2(-1f, -1f), darkHull, panelMetal);
                    BuildCrateStack(root, new Vector3(-4.4f, 0f, centerZ - 4.4f), new Vector2(1f, 1f), darkHull, panelMetal);

                    // Buzz and crackle from the two failing emergency lights (same spots as BuildEmergencyLighting).
                    BuildAmbientEmitter(root, "LightBuzz", ElectricalBuzzClipPath, new Vector3(-SectionHalfWidth + 1.5f, 2.6f, centerZ + SectionHalfDepth - 1.5f), 0.35f, 1f, 8f);
                    BuildAmbientEmitter(root, "LightBuzz", ElectricalBuzzClipPath, new Vector3(SectionHalfWidth - 1.5f, 2.6f, centerZ - SectionHalfDepth + 1.5f), 0.35f, 1f, 8f);
                    break;

                case SectionDressing.ConfluxVents:
                    // Coolant plant: pipe runs along both side walls and two glowing floor vents.
                    foreach (float side in new[] { -1f, 1f })
                    {
                        foreach (float pipeY in new[] { 0.45f, 2.35f })
                        {
                            BuildProp(root, "Pipe", PrimitiveType.Cylinder, new Vector3(side * 5.65f, pipeY, centerZ),
                                new Vector3(0.28f, 5.9f, 0.28f), panelMetal, solid: true, Quaternion.Euler(90f, 0f, 0f));
                        }

                        for (int i = 0; i < 3; i++)
                        {
                            // Pipe brackets every 4m, in the accent colour so the runs read in the dark.
                            BuildProp(root, "PipeBracket", PrimitiveType.Cube, new Vector3(side * 5.65f, 1.4f, centerZ + (i - 1) * 4f),
                                new Vector3(0.12f, 2.2f, 0.12f), darkHull, solid: false);
                        }
                    }

                    BuildFloorVent(root, new Vector3(-4.3f, 0f, centerZ + 3.9f), grating, theme.AccentColor);
                    BuildFloorVent(root, new Vector3(4.3f, 0f, centerZ - 3.9f), grating, theme.AccentColor);
                    BuildAmbientEmitter(root, "VentHiss", VentHissClipPath, new Vector3(-4.3f, 0.3f, centerZ + 3.9f), 0.6f, 1.5f, 12f);
                    BuildAmbientEmitter(root, "VentHiss", VentHissClipPath, new Vector3(4.3f, 0.3f, centerZ - 3.9f), 0.6f, 1.5f, 12f);
                    break;

                case SectionDressing.CipherLock:
                    // Data room: server racks along both side walls, each with blinking-blue status strips.
                    foreach (float side in new[] { -1f, 1f })
                    {
                        for (int i = 0; i < 3; i++)
                        {
                            float z = centerZ + (i - 1) * 2.6f;
                            GameObject rack = BuildProp(root, "ServerRack", PrimitiveType.Cube, new Vector3(side * 5.35f, 1.1f, z), new Vector3(0.9f, 2.2f, 1.1f), darkHull, solid: true);
                            if (_kit)
                            {
                                ShipInteriorKit.Skin(rack, "rack", theme.AccentColor);
                                continue;
                            }

                            for (int s = 0; s < 3; s++)
                            {
                                BuildProp(root, "RackStatus", PrimitiveType.Cube, new Vector3(side * 4.88f, 0.6f + s * 0.6f, z),
                                    new Vector3(0.02f, 0.05f, 0.8f), accent, solid: false);
                            }
                        }

                        BuildAmbientEmitter(root, "ServerHum", ServerHumClipPath, new Vector3(side * 5f, 1.2f, centerZ), 0.45f, 2f, 12f);
                    }

                    break;

                case SectionDressing.DeadMansSwitch:
                    // Hazard floor under the pressure-plate row, and debris crates in the corners.
                    if (_kit)
                    {
                        // painted hazard lane under the pressure plates, tiled every 2.4m of its length
                        ShipInteriorKit.Decal(root, "decal_hazard_band", new Vector3(0f, 0f, centerZ), Quaternion.Euler(90f, 0f, 0f), new Vector2(9.6f, 2.4f), 0.3f, new Vector2(2f, 4f));
                    }
                    else
                    {
                        BuildFloorDecal(root, "HazardFloor", new Vector3(0f, 0.005f, centerZ), new Vector2(9.6f, 2.4f), hazard, tileMeters: 2.4f);
                    }
                    BuildCrateStack(root, new Vector3(-4.6f, 0f, centerZ + 4.4f), new Vector2(1f, -1f), darkHull, panelMetal);
                    GameObject fallen = BuildProp(root, "FallenCrate", PrimitiveType.Cube, new Vector3(4.5f, 0.45f, centerZ - 4.2f), new Vector3(0.9f, 0.9f, 0.9f), darkHull,
                        solid: true, Quaternion.Euler(0f, 27f, 12f));
                    if (_kit)
                    {
                        ShipInteriorKit.Skin(fallen, "crate", new Color(0.85f, 0.45f, 0.1f));
                    }

                    // A klaxon that never stopped: loud enough to bleed down both corridors as a warning.
                    BuildAmbientEmitter(root, "AlarmKlaxon", AlarmKlaxonClipPath, new Vector3(0f, 2.8f, centerZ), 0.35f, 3f, 22f);
                    break;

                case SectionDressing.Extraction:
                    // The way out: hazard border around the extraction zone and four green beacon posts.
                    foreach (float side in new[] { -1f, 1f })
                    {
                        if (_kit)
                        {
                            ShipInteriorKit.Decal(root, "decal_hazard_band", new Vector3(0f, 0f, centerZ + side * 4.2f), Quaternion.Euler(90f, 0f, 0f), new Vector2(8.8f, 0.4f), 0.3f, new Vector2(2.75f, 1f));
                            ShipInteriorKit.Decal(root, "decal_hazard_band", new Vector3(side * 4.2f, 0f, centerZ), Quaternion.Euler(90f, 90f, 0f), new Vector2(8f, 0.4f), 0.3f, new Vector2(2.5f, 1f));
                        }
                        else
                        {
                            BuildFloorDecal(root, "ExtractionBorder", new Vector3(0f, 0.005f, centerZ + side * 4.2f), new Vector2(8.8f, 0.4f), hazard, tileMeters: 0.8f);
                            BuildFloorDecal(root, "ExtractionBorder", new Vector3(side * 4.2f, 0.005f, centerZ), new Vector2(0.4f, 8f), hazard, tileMeters: 0.8f);
                        }
                    }

                    foreach (float sx in new[] { -1f, 1f })
                    {
                        foreach (float sz in new[] { -1f, 1f })
                        {
                            BuildBeacon(root, new Vector3(sx * 4.9f, 0f, centerZ + sz * 4.9f), darkHull, theme.AccentColor);
                        }
                    }

                    // A homing ping, so the way out can be found by ear from the last corridor.
                    BuildAmbientEmitter(root, "BeaconPing", BeaconPingClipPath, new Vector3(0f, 1.3f, centerZ), 0.4f, 3f, 18f);
                    break;
            }
        }

        /// <summary>A 1m crate with a smaller one on top and another beside it, toward the room (inward = +/-1 per axis).</summary>
        private static void BuildCrateStack(Transform parent, Vector3 basePosition, Vector2 inward, Material crateMaterial, Material lidMaterial)
        {
            GameObject[] crates =
            {
                BuildProp(parent, "Crate", PrimitiveType.Cube, basePosition + new Vector3(0f, 0.5f, 0f), Vector3.one, crateMaterial, solid: true),
                BuildProp(parent, "Crate", PrimitiveType.Cube, basePosition + new Vector3(0.1f * inward.x, 0.35f, 1.0f * inward.y),
                    new Vector3(0.7f, 0.7f, 0.7f), lidMaterial, solid: true, Quaternion.Euler(0f, 18f, 0f)),
                BuildProp(parent, "Crate", PrimitiveType.Cube, basePosition + new Vector3(0.05f, 1.3f, -0.05f), new Vector3(0.6f, 0.6f, 0.6f), lidMaterial,
                    solid: true, Quaternion.Euler(0f, -12f, 0f)),
            };

            if (_kit)
            {
                Color[] paints = { new(0.85f, 0.45f, 0.1f), new(0.35f, 0.4f, 0.3f), new(0.6f, 0.62f, 0.64f) };
                for (int i = 0; i < crates.Length; i++)
                {
                    ShipInteriorKit.Skin(crates[i], "crate", paints[i]);
                }
            }
        }

        /// <summary>
        /// A flat floor marking: a quad laid face-up just above the
        /// floor, no collider. With tileMeters set, the texture repeats
        /// every tileMeters instead of stretching once across the whole
        /// quad (HDRP/Lit applies the base map's tiling to its normal
        /// and mask maps too), using a per-decal copy of the material.
        /// </summary>
        private static void BuildFloorDecal(Transform parent, string name, Vector3 position, Vector2 size, Material material, float tileMeters = 0f)
        {
            if (material == null)
            {
                return;
            }

            if (tileMeters > 0f)
            {
                material = new Material(material) { name = material.name + "_Tiled" };
                material.SetTextureScale("_BaseColorMap", new Vector2(size.x / tileMeters, size.y / tileMeters));
            }

            BuildProp(parent, name, PrimitiveType.Quad, position, new Vector3(size.x, size.y, 1f), material, solid: false, Quaternion.Euler(90f, 0f, 0f));
        }

        /// <summary>A grated floor vent with a coloured light under it, glowing up through the haze.</summary>
        private static void BuildFloorVent(Transform parent, Vector3 position, Material grating, Color color)
        {
            BuildFloorDecal(parent, "FloorVent", position + new Vector3(0f, 0.008f, 0f), new Vector2(1.4f, 1.4f), grating);
            BuildProp(parent, "FloorVentGlow", PrimitiveType.Quad, position + new Vector3(0f, 0.004f, 0f), new Vector3(1.5f, 1.5f, 1f),
                AccentMaterial(color, 1.2f), solid: false, Quaternion.Euler(90f, 0f, 0f));
            BuildPointLight(parent, "FloorVentLight", position + new Vector3(0f, 0.3f, 0f), color, 150f, 3f);
        }

        /// <summary>A short post with a glowing cap and a small light, marking the extraction zone corners.</summary>
        private static void BuildBeacon(Transform parent, Vector3 position, Material postMaterial, Color color)
        {
            BuildProp(parent, "BeaconPost", PrimitiveType.Cylinder, position + new Vector3(0f, 0.6f, 0f), new Vector3(0.22f, 0.6f, 0.22f), postMaterial, solid: true);
            BuildProp(parent, "BeaconCap", PrimitiveType.Sphere, position + new Vector3(0f, 1.3f, 0f), new Vector3(0.24f, 0.24f, 0.24f), AccentMaterial(color, 4f), solid: false);
            BuildPointLight(parent, "BeaconLight", position + new Vector3(0f, 1.3f, 0f), color, 120f, 3.5f);
        }

        private static void BuildPointLight(Transform parent, string name, Vector3 position, Color color, float lumens, float range)
        {
            GameObject lightGo = new(name);
            lightGo.transform.SetParent(parent, false);
            lightGo.transform.localPosition = position;
            lightGo.AddHDLight(LightType.Point);
            Light light = lightGo.GetComponent<Light>();
            light.color = color;
            light.lightUnit = LightUnit.Lumen;
            light.intensity = lumens;
            light.range = range;
            light.shadows = LightShadows.None; // same perf reasoning as BuildFlickerLight.
        }

        // --- Audio pass (docs/HDRP_ART_UPGRADE_PLAN.md Phase 5) ---
        // All generated by tools/generate_audio.py: original, no third-party license.
        private const string ElectricalBuzzClipPath = "Assets/Audio/Ambient/amb_electrical_buzz.ogg";
        private const string VentHissClipPath = "Assets/Audio/Ambient/amb_vent_hiss.ogg";
        private const string ServerHumClipPath = "Assets/Audio/Ambient/amb_server_hum.ogg";
        private const string AlarmKlaxonClipPath = "Assets/Audio/Ambient/amb_alarm_klaxon.ogg";
        private const string BeaconPingClipPath = "Assets/Audio/Ambient/amb_beacon_ping.ogg";
        private const string CorridorDroneClipPath = "Assets/Audio/Ambient/amb_corridor_drone.ogg";

        /// <summary>
        /// A positional looping sound. Silent beyond maxDistance (see
        /// AudioSpatial), so each section's ambience stays mostly in
        /// that section and changes as you walk between them.
        /// </summary>
        private static void BuildAmbientEmitter(Transform parent, string name, string clipPath, Vector3 position, float volume, float minDistance, float maxDistance)
        {
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(clipPath);
            if (clip == null)
            {
                return; // generated clip missing in this checkout -- run tools/generate_audio.py; the level still works silently.
            }

            GameObject go = new(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            AudioSource source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.playOnAwake = false;
            HullBreach.Audio.AudioSpatial.Configure(source, minDistance, maxDistance);
            SetAmbientLoop(go.AddComponent<HullBreach.Audio.AmbientLoop>(), source, volume);
        }

        private static void SetAmbientLoop(HullBreach.Audio.AmbientLoop loop, AudioSource source, float volume)
        {
            var so = new SerializedObject(loop);
            so.FindProperty("_source").objectReferenceValue = source;
            so.FindProperty("_baseVolume").floatValue = volume;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildReverbZone(Transform parent, string name, Vector3 position, AudioReverbPreset preset, float minDistance, float maxDistance)
        {
            GameObject go = new(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            AudioReverbZone zone = go.AddComponent<AudioReverbZone>();
            zone.reverbPreset = preset;
            zone.minDistance = minDistance;
            zone.maxDistance = maxDistance;
        }

        private const string KenneyCorridorPath = "Assets/Art/Kenney_SpaceKit/Models/corridor.fbx";

        private static void BuildCorridor(Transform parent, string name, float centerZ, float length)
        {
            GameObject corridor = new(name);
            corridor.transform.SetParent(parent, false);

            // Collision geometry stays EXACTLY as before (same primitives,
            // same BoxColliders) -- only their renderers are disabled.
            // Real art goes in as purely visual siblings tiled on top, so
            // this can never change anything the existing smoke/MVP-loop
            // tests already verified about player movement/collision.
            BuildFloor(corridor.transform, new Vector3(0f, -0.5f, centerZ), new Vector3(3f, 1f, length), visible: false);
            BuildWall(corridor.transform, $"{name}_East", new Vector3(1.5f, 1.5f, centerZ), new Vector3(0.3f, 3f, length), visible: false);
            BuildWall(corridor.transform, $"{name}_West", new Vector3(-1.5f, 1.5f, centerZ), new Vector3(0.3f, 3f, length), visible: false);

            if (_kit)
            {
                char to = (char)('A' + Mathf.RoundToInt((centerZ + length / 2f + SectionHalfDepth) / (2f * SectionHalfDepth + CorridorLength)));
                ShipInteriorKit.BuildCorridor(corridor.transform, name, centerZ, length, DoorwayHalfWidth, DoorwayHeight,
                    Color.white, Color.white, to, Mathf.RoundToInt(centerZ));
                BotsoneBranding.BrandCorridor(corridor.transform, centerZ, length);
                ShipWear.CrashCorridor(corridor.transform, name, centerZ, length);
            }
            else
            {
                BuildCorridorVisuals(corridor.transform, centerZ, length);
                BuildCorridorLighting(corridor.transform, centerZ, length);
            }

            // Low hull drone along the corridor, and a long narrow reverb. Two zones, because a
            // single sphere can't cover a 28m tube without spilling far into both rooms.
            BuildAmbientEmitter(corridor.transform, "CorridorDrone", CorridorDroneClipPath, new Vector3(0f, 1.5f, centerZ), 0.45f, 4f, length / 2f + 2f);
            BuildReverbZone(corridor.transform, "CorridorReverb_A", new Vector3(0f, 1.2f, centerZ - length / 4f), AudioReverbPreset.StoneCorridor, 5f, 7.5f);
            BuildReverbZone(corridor.transform, "CorridorReverb_B", new Vector3(0f, 1.2f, centerZ + length / 4f), AudioReverbPreset.StoneCorridor, 5f, 7.5f);
        }

        /// <summary>
        /// Ceiling strip lights every ~7m along the corridor -- cool
        /// white, contrasting with the amber emergency lights in the
        /// section rooms, to read as "the corridor's own working
        /// lighting" rather than bleed from the rooms at either end.
        /// One in three is left dead-dark (no Light component at all,
        /// not even a dim one) -- a stretch of failed lighting reads as
        /// more deliberately "abandoned" than every fixture glowing at
        /// a uniform low level. Volumetric fog (DerelictAtmosphere) is
        /// what actually makes these read as light shafts rather than
        /// flat pools on the floor.
        /// </summary>
        private static void BuildCorridorLighting(Transform parent, float centerZ, float length)
        {
            float startZ = centerZ - length / 2f;
            int lightCount = Mathf.Max(1, Mathf.RoundToInt(length / 7f));

            for (int i = 0; i < lightCount; i++)
            {
                float t = (i + 0.5f) / lightCount;
                float z = startZ + t * length;

                if (i % 3 == 2)
                {
                    continue; // one in three fixtures is dead -- failed lighting, not uniform coverage.
                }

                GameObject lightGo = new($"CorridorLight_{i}");
                lightGo.transform.SetParent(parent, false);
                lightGo.transform.localPosition = new Vector3(0f, 2.7f, z);

                HDAdditionalLightData hdLight = lightGo.AddHDLight(LightType.Point);
                Light light = lightGo.GetComponent<Light>();
                light.color = new Color(0.75f, 0.85f, 1f); // cool white/blue -- working fixture, contrasts with amber emergency lighting.
                light.lightUnit = LightUnit.Lumen;
                light.intensity = 250f;
                light.range = 6f;
                light.shadows = LightShadows.None; // same batchmode/perf reasoning as BuildFlickerLight -- many small cosmetic point lights, no real-time shadows.

                if (i % 3 == 1)
                {
                    // Every third surviving fixture flickers instead of running clean -- a corridor that's ALL dead or ALL perfect both read wrong.
                    LightFlicker flicker = lightGo.AddComponent<LightFlicker>();
                    var so = new SerializedObject(flicker);
                    so.FindProperty("_light").objectReferenceValue = light;
                    so.FindProperty("_baseIntensity").floatValue = light.intensity;
                    so.FindProperty("_flickerAmount").floatValue = light.intensity * 0.35f; // see BuildFlickerLight: the default is absolute, not relative.
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }
        }

        /// <summary>
        /// Tiles Kenney's 1m-grid corridor.fbx pieces along the corridor's
        /// length, scaled 3x in X/Y to visually fill the existing 3m-wide,
        /// 3m-tall footprint (the footprint itself was sized for comms-
        /// clarity distances, not this asset's grid -- stretching the
        /// mesh is the pragmatic MVP trade-off rather than redesigning
        /// the layout's dimensions around a specific asset kit's grid).
        /// Corridor lengths are chosen as whole meters specifically so
        /// this tiles with no leftover fractional segment. Every segment
        /// is the open tube: corridor_end.fbx is a closed cap, which
        /// used to wall off each corridor half a metre short of the
        /// room doorways.
        /// </summary>
        private static void BuildCorridorVisuals(Transform parent, float centerZ, float length)
        {
            GameObject tilePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(KenneyCorridorPath);
            if (tilePrefab == null)
            {
                return; // Art pack not present in this checkout -- corridor stays a plain primitive, which is still fully functional.
            }

            float startZ = centerZ - length / 2f;
            int segmentCount = Mathf.RoundToInt(length);
            for (int i = 0; i < segmentCount; i++)
            {
                GameObject tile = (GameObject)PrefabUtility.InstantiatePrefab(tilePrefab, parent);
                tile.name = $"CorridorVisual_{i}";
                tile.transform.localPosition = new Vector3(0f, -0.5f, startZ + i + 0.5f);
                tile.transform.localScale = new Vector3(3f, 3f, 1f);
            }

            // The Kenney corridor mesh has no upward-facing floor (its floor slab only has a
            // downward face), so from inside the corridor floor was see-through. Lay Quaternius
            // floor tiles (4x4m, one +Y face) along it at the walkable height, squeezed to 3m wide.
            GameObject floorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(QuaterniusFloorPath);
            if (floorPrefab != null)
            {
                int floorTiles = Mathf.CeilToInt(length / QuaterniusGridCell);
                float tileLength = length / floorTiles;
                for (int i = 0; i < floorTiles; i++)
                {
                    GameObject floorTile = (GameObject)PrefabUtility.InstantiatePrefab(floorPrefab, parent);
                    floorTile.name = $"CorridorFloorVisual_{i}";
                    floorTile.transform.localPosition = new Vector3(0f, 0f, startZ + (i + 0.5f) * tileLength);
                    floorTile.transform.localScale = new Vector3(3f / QuaterniusGridCell, 1f, tileLength / QuaterniusGridCell);
                }
            }
        }

        private static void BuildCommsZone(Transform parent, string name, string sectionId, Vector3 position, Vector3 scale)
        {
            GameObject zone = new(name);
            zone.transform.SetParent(parent, false);
            zone.transform.localPosition = position;

            BoxCollider collider = zone.AddComponent<BoxCollider>();
            collider.size = scale;
            collider.isTrigger = true;

            CommsZone commsZone = zone.AddComponent<CommsZone>();
            var so = new SerializedObject(commsZone);
            so.FindProperty("_sectionId").stringValue = sectionId;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildFloor(Transform parent, Vector3 position, Vector3 scale, bool visible = true)
        {
            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.name = "Floor";
            floor.transform.SetParent(parent, false);
            floor.transform.localPosition = position;
            floor.transform.localScale = scale;
            if (!visible)
            {
                floor.GetComponent<Renderer>().enabled = false;
            }
        }

        private static void BuildWall(Transform parent, string name, Vector3 position, Vector3 scale, bool visible = true)
        {
            GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = name;
            wall.transform.SetParent(parent, false);
            wall.transform.localPosition = position;
            wall.transform.localScale = scale;
            if (!visible)
            {
                wall.GetComponent<Renderer>().enabled = false;
            }
        }
    }
}
