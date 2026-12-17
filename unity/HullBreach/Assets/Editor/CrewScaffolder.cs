using System.Collections.Generic;
using System.IO;
using System.Linq;
using HullBreach.Player;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Editor
{
    /// <summary>
    /// Turns the Microsoft Rocketbox avatars (MIT, Assets/Art/ThirdParty/Rocketbox, brought in by
    /// tools/import_rocketbox.py) into the crew: humanoid import settings, HDRP materials, a
    /// locomotion controller and one prefab per crew suit in Resources/Crew, which PlayerAvatar
    /// spawns at runtime.
    /// </summary>
    public static class CrewScaffolder
    {
        public const string Root = "Assets/Art/ThirdParty/Rocketbox";
        public const string ControllerPath = Root + "/CrewLocomotion.controller";
        public const string PrefabDir = "Assets/Resources/Crew";

        // crew slot -> suit. Players get these in join order.
        public static readonly string[] Suits = { "Fire_Male_04", "Fire_Female_02", "Fire_Male_07", "Fire_Female_03" };

        private static readonly string[] LoopClips = { "m_idle_neutral_01", "f_idle_neutral_01", "m_crouch_idle", "m_walk_neutral_01", "m_run_slow_01", "m_run_fast_01" };

        [MenuItem("Tools/Hull Breach/Build Crew")]
        public static void Build()
        {
            ConfigureImports();
            AnimatorController controller = BuildController();
            Directory.CreateDirectory(PrefabDir);
            for (int i = 0; i < Suits.Length; i++)
            {
                BuildPrefab(i, Suits[i], controller);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[CrewScaffolder] crew built.");
        }

        // ---------------------------------------------------------------- import settings

        public static void ConfigureImports()
        {
            foreach (string suit in Suits)
            {
                var mi = (ModelImporter)AssetImporter.GetAtPath($"{Root}/{suit}/{suit}.fbx");
                bool dirty = mi.animationType != ModelImporterAnimationType.Human || mi.importAnimation || mi.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                mi.animationType = ModelImporterAnimationType.Human;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.importAnimation = false;
                mi.importBlendShapes = false;
                mi.importCameras = false;
                mi.importLights = false;
                mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                mi.materialLocation = ModelImporterMaterialLocation.InPrefab;
                if (dirty)
                {
                    mi.SaveAndReimport();
                }

                foreach (string tex in Directory.GetFiles($"{Root}/{suit}/Textures", "*.png"))
                {
                    var ti = (TextureImporter)AssetImporter.GetAtPath(tex.Replace('\\', '/'));
                    bool normal = tex.EndsWith("_normal.png"), mask = tex.EndsWith("_mask.png");
                    TextureImporterType type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                    bool srgb = !normal && !mask;
                    if (ti.textureType != type || ti.sRGBTexture != srgb || ti.maxTextureSize != 2048)
                    {
                        ti.textureType = type;
                        ti.sRGBTexture = srgb;
                        ti.maxTextureSize = 2048;
                        ti.alphaIsTransparency = tex.Contains("_opacity_color");
                        ti.SaveAndReimport();
                    }
                }
            }

            foreach (string clip in LoopClips)
            {
                string path = $"{Root}/Animations/{clip}.fbx";
                var mi = (ModelImporter)AssetImporter.GetAtPath(path);
                if (mi == null)
                {
                    Debug.LogError($"[CrewScaffolder] missing {path}");
                    continue;
                }

                mi.animationType = ModelImporterAnimationType.Human;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.materialImportMode = ModelImporterMaterialImportMode.None;
                mi.importAnimation = true;
                ModelImporterClipAnimation[] clips = mi.clipAnimations.Length > 0 ? mi.clipAnimations : mi.defaultClipAnimations;
                foreach (ModelImporterClipAnimation c in clips)
                {
                    c.name = clip;
                    c.loopTime = true;
                    c.loopPose = true;
                    c.lockRootRotation = true;
                    c.keepOriginalOrientation = true;
                    c.lockRootHeightY = true;
                    c.keepOriginalPositionY = true;
                    c.lockRootPositionXZ = false; // left as root motion, which the Animator ignores: clips play in place
                }

                mi.clipAnimations = clips;
                mi.SaveAndReimport();
            }
        }

        public static AnimationClip Clip(string name) =>
            AssetDatabase.LoadAllAssetsAtPath($"{Root}/Animations/{name}.fbx").OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));

        // ---------------------------------------------------------------- controller

        /// <summary>
        /// Speed (m/s, signed: negative walks backwards), Crouch. Blend thresholds are each clip's
        /// own ground speed, so feet match the capsule's real speed instead of skating.
        /// </summary>
        public static AnimatorController BuildController()
        {
            AssetDatabase.DeleteAsset(ControllerPath);
            AnimatorController ac = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ac.AddParameter("Crouch", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Female", AnimatorControllerParameterType.Bool);

            AnimatorControllerLayer layer = ac.layers[0];
            layer.iKPass = true;
            ac.layers = new[] { layer };
            AnimatorStateMachine sm = layer.stateMachine;

            AnimationClip idleM = Clip("m_idle_neutral_01"), idleF = Clip("f_idle_neutral_01");
            AnimationClip walk = Clip("m_walk_neutral_01"), jog = Clip("m_run_slow_01"), run = Clip("m_run_fast_01");
            AnimationClip crouch = Clip("m_crouch_idle");

            AnimatorState move = ac.CreateBlendTreeInController("Move", out BlendTree tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            float ws = Mathf.Max(0.8f, walk.averageSpeed.magnitude), js = Mathf.Max(ws + 0.5f, jog.averageSpeed.magnitude), rs = Mathf.Max(js + 0.5f, run.averageSpeed.magnitude);
            // backwards: the walk clip played in reverse
            tree.AddChild(walk, -ws);
            tree.children = SetSpeed(tree.children, 0, -1f);
            tree.AddChild(idleM, 0f);
            tree.AddChild(walk, ws);
            tree.AddChild(jog, js);
            tree.AddChild(run, rs);
            Debug.Log($"[CrewScaffolder] clip speeds walk {ws:F2} jog {js:F2} run {rs:F2} m/s");
            sm.defaultState = move;

            AnimatorState crouchState = sm.AddState("Crouch");
            crouchState.motion = crouch;
            AnimatorStateTransition toCrouch = move.AddTransition(crouchState);
            toCrouch.hasExitTime = false;
            toCrouch.duration = 0.2f;
            toCrouch.AddCondition(AnimatorConditionMode.If, 0, "Crouch");
            toCrouch.AddCondition(AnimatorConditionMode.Less, 0.4f, "Speed");
            toCrouch.AddCondition(AnimatorConditionMode.Greater, -0.4f, "Speed");
            AnimatorStateTransition fromCrouchA = crouchState.AddTransition(move);
            fromCrouchA.hasExitTime = false;
            fromCrouchA.duration = 0.25f;
            fromCrouchA.AddCondition(AnimatorConditionMode.IfNot, 0, "Crouch");
            AnimatorStateTransition fromCrouchB = crouchState.AddTransition(move);
            fromCrouchB.hasExitTime = false;
            fromCrouchB.duration = 0.25f;
            fromCrouchB.AddCondition(AnimatorConditionMode.Greater, 0.4f, "Speed");
            AnimatorStateTransition fromCrouchC = crouchState.AddTransition(move);
            fromCrouchC.hasExitTime = false;
            fromCrouchC.duration = 0.25f;
            fromCrouchC.AddCondition(AnimatorConditionMode.Less, -0.4f, "Speed");

            EditorUtility.SetDirty(ac);
            return ac;
        }

        private static ChildMotion[] SetSpeed(ChildMotion[] children, int i, float speed)
        {
            children[i].timeScale = speed;
            return children;
        }

        // ---------------------------------------------------------------- materials and prefabs

        private static Material SuitMaterial(string suit, string set)
        {
            string dir = $"{Root}/{suit}/Materials";
            Directory.CreateDirectory(dir);
            string path = $"{dir}/{set}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("HDRP/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }

            string tex = $"{Root}/{suit}/Textures/{set}";
            mat.SetTexture("_BaseColorMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tex + "_color.png"));
            mat.SetTexture("_NormalMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tex + "_normal.png"));
            mat.SetFloat("_NormalScale", 1f);
            var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(tex + "_mask.png");
            mat.SetTexture("_MaskMap", mask);
            mat.SetFloat("_MetallicRemapMax", 1f);
            mat.SetFloat("_SmoothnessRemapMin", 0f);
            mat.SetFloat("_SmoothnessRemapMax", 1f);
            if (set.EndsWith("_opacity"))
            {
                // the breathing mask's visor: smoked glass
                mat.SetFloat("_SurfaceType", 1f);
                mat.SetFloat("_BlendMode", 0f);
                mat.SetFloat("_EnableBlendModePreserveSpecularLighting", 1f);
                mat.SetFloat("_TransparentDepthPrepassEnable", 1f);
                mat.SetFloat("_DoubleSidedEnable", 1f);
                mat.SetFloat("_SmoothnessRemapMin", 0.85f);
                mat.SetFloat("_SmoothnessRemapMax", 0.95f);
            }

            HDMaterial.ValidateMaterial(mat);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static void BuildPrefab(int index, string suit, AnimatorController controller)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/{suit}/{suit}.fbx");
            var inst = (GameObject)Object.Instantiate(model);
            inst.name = $"Crew_{index}";
            string[] sets = Directory.GetFiles($"{Root}/{suit}/Textures", "*_color.png")
                .Select(f => Path.GetFileName(f).Replace("_color.png", "")).ToArray();

            foreach (Renderer r in inst.GetComponentsInChildren<Renderer>())
            {
                r.sharedMaterials = r.sharedMaterials.Select(slot =>
                {
                    string n = slot == null ? "" : slot.name.ToLowerInvariant();
                    string set = sets.FirstOrDefault(s => n.Contains(s.Substring(s.IndexOf('_') + 1)))
                        ?? sets.FirstOrDefault(s => n.Contains(s)) ?? sets.First(s => s.EndsWith("_body"));
                    return SuitMaterial(suit, set);
                }).ToArray();
                if (r is SkinnedMeshRenderer smr)
                {
                    smr.updateWhenOffscreen = true; // bones move the mesh far from its bind-pose bounds
                }
            }

            var anim = inst.GetComponent<Animator>();
            anim.runtimeAnimatorController = controller;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var body = inst.AddComponent<CrewBody>();
            body.Female = suit.Contains("Female");

            PrefabUtility.SaveAsPrefabAsset(inst, $"{PrefabDir}/Crew_{index}.prefab");
            Object.DestroyImmediate(inst);
        }

        // ---------------------------------------------------------------- inspection

        [MenuItem("Tools/Hull Breach/Inspect Crew And Items")]
        public static void Inspect()
        {
            ConfigureImports();
            string suit = Suits[0];
            var model = AssetDatabase.LoadAssetAtPath<GameObject>($"{Root}/{suit}/{suit}.fbx");
            var inst = (GameObject)Object.Instantiate(model);
            var a = inst.GetComponent<Animator>();
            Bounds b = new(inst.transform.position, Vector3.zero);
            foreach (Renderer r in inst.GetComponentsInChildren<Renderer>())
            {
                b.Encapsulate(r.bounds);
                Debug.Log($"[Inspect] renderer {r.name} {r.GetType().Name} mats [{string.Join(", ", r.sharedMaterials.Select(m => m == null ? "null" : m.name))}]");
            }

            Debug.Log($"[Inspect] {suit} bounds {b.size:F2} min {b.min:F2} human {a?.avatar?.isHuman} valid {a?.avatar?.isValid}");
            if (a != null && a.isHuman)
            {
                foreach (HumanBodyBones hb in new[] { HumanBodyBones.Hips, HumanBodyBones.Head, HumanBodyBones.RightHand, HumanBodyBones.LeftHand, HumanBodyBones.RightShoulder, HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.LeftUpperLeg })
                {
                    Transform t = a.GetBoneTransform(hb);
                    Debug.Log($"[Inspect] bone {hb} -> {(t == null ? "none" : t.name + " at " + t.position.ToString("F2"))}");
                }
            }

            Object.DestroyImmediate(inst);
            foreach (string clip in LoopClips)
            {
                AnimationClip c = Clip(clip);
                Debug.Log($"[Inspect] clip {clip}: {(c == null ? "MISSING" : $"len {c.length:F2}s speed {c.averageSpeed} human {c.humanMotion}")}");
            }
        }
    }
}
