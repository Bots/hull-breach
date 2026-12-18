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
    /// Builds the crew: the Gynoid 2000 body (Loves_Art, CC-BY, Assets/Art/ThirdParty/Gynoid2000)
    /// with a different visor colour per crew slot, animated by the Microsoft Rocketbox locomotion
    /// clips (MIT, Assets/Art/ThirdParty/Rocketbox) retargeted through Unity's humanoid rig. Writes
    /// one prefab per slot to Resources/Crew, which PlayerAvatar spawns at runtime.
    /// </summary>
    public static class CrewScaffolder
    {
        public const string Root = "Assets/Art/ThirdParty/Rocketbox";
        public const string ControllerPath = Root + "/CrewLocomotion.controller";
        public const string PrefabDir = "Assets/Resources/Crew";
        public const string GynoidRoot = "Assets/Art/ThirdParty/Gynoid2000";
        public const string GynoidFbx = GynoidRoot + "/Gynoid2000.fbx";
        public const int CrewSlots = 4;

        // standing height the body is scaled to, metres
        private const float CrewHeight = 1.74f;

        private static readonly string[] LoopClips = { "m_idle_neutral_01", "f_idle_neutral_01", "m_crouch_idle", "m_walk_neutral_01", "m_run_slow_01", "m_run_fast_01" };

        [MenuItem("Tools/Hull Breach/Build Crew")]
        public static void Build()
        {
            ConfigureImports();
            ConfigureGynoid();
            AnimatorController controller = BuildController();
            Directory.CreateDirectory(PrefabDir);
            for (int i = 0; i < CrewSlots; i++)
            {
                BuildGynoidPrefab(i, controller);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[CrewScaffolder] crew built.");
        }

        // ---------------------------------------------------------------- import settings

        /// <summary>The Rocketbox locomotion clips: humanoid, looping, in place.</summary>
        public static void ConfigureImports()
        {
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

        // ---------------------------------------------------------------- gynoid

        public static void ConfigureGynoid()
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(GynoidFbx);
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

            // scale the body to crew height, measured from the head top bone in the bind pose
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(GynoidFbx);
            var inst = (GameObject)Object.Instantiate(model);
            float top = 0f;
            foreach (Transform t in inst.GetComponentsInChildren<Transform>())
            {
                top = Mathf.Max(top, t.position.y);
            }

            Object.DestroyImmediate(inst);
            if (top > 0.01f && Mathf.Abs(top - CrewHeight) > 0.01f)
            {
                mi.globalScale *= CrewHeight / top;
                mi.SaveAndReimport();
                Debug.Log($"[CrewScaffolder] gynoid was {top:F3} m tall, globalScale now {mi.globalScale:F4}");
            }

            foreach (string tex in Directory.GetFiles($"{GynoidRoot}/Textures", "*.png"))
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
                    ti.SaveAndReimport();
                }
            }
        }

        private static Texture2D GynoidTex(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{GynoidRoot}/Textures/{name}.png");

        /// <summary>white panels, black joints, glass visor (its colour map has the eyes; glass_emit_* is what glows).</summary>
        private static Material GynoidMaterial(string set, int slot)
        {
            string dir = $"{GynoidRoot}/Materials";
            Directory.CreateDirectory(dir);
            string file = set == "glass" ? $"glass_{slot}" : set;
            string path = $"{dir}/{file}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("HDRP/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }

            Texture2D color = GynoidTex(set == "glass" ? $"glass_color_{slot}" : $"{set}_color");
            mat.SetTexture("_BaseColorMap", color);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_NormalMap", GynoidTex($"{set}_normal"));
            mat.SetFloat("_NormalScale", 1f);
            mat.SetTexture("_MaskMap", GynoidTex($"{set}_mask"));
            mat.SetFloat("_MetallicRemapMax", 1f);
            mat.SetFloat("_SmoothnessRemapMin", 0f);
            mat.SetFloat("_SmoothnessRemapMax", 1f);
            if (set == "glass")
            {
                // dark tinted glass: the eyes glow and the rest only faintly, so the visor doesn't
                // read as a bare face from across a room
                mat.SetTexture("_EmissiveColorMap", GynoidTex($"glass_emit_{slot}"));
                mat.SetColor("_EmissiveColor", Color.white * 40f);
                mat.SetFloat("_SmoothnessRemapMin", 0.85f);
                mat.SetFloat("_SmoothnessRemapMax", 0.95f);
            }

            HDMaterial.ValidateMaterial(mat);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>
        /// The FBX came out of Blender with a 100x scale on its Armature node and the bones in
        /// centimetre-sized local units under it. Humanoid animation writes metres into the hips and
        /// blows the body up 100x, so: take the scale off the armature, put every bone back where it
        /// was in world space, rescale the mesh's bind poses to match, and build a humanoid avatar
        /// from the fixed skeleton. Mesh and avatar are saved next to the FBX and shared by every slot.
        /// </summary>
        private static void NormalizeGynoid(GameObject inst, bool save)
        {
            Transform armature = inst.transform.Find("Armature");
            var smr = inst.GetComponentInChildren<SkinnedMeshRenderer>();
            if (armature == null || smr == null || Mathf.Approximately(armature.localScale.x, 1f))
            {
                return;
            }

            Transform[] all = armature.GetComponentsInChildren<Transform>();
            var pos = all.Select(t => t.position).ToArray();
            var rot = all.Select(t => t.rotation).ToArray();
            var scaleBefore = smr.bones.Select(b => b.lossyScale.x).ToArray();
            armature.localScale = Vector3.one;
            for (int i = 1; i < all.Length; i++)
            {
                all[i].SetPositionAndRotation(pos[i], rot[i]);
            }

            string meshPath = $"{GynoidRoot}/Gynoid2000_mesh.asset";
            string avatarPath = $"{GynoidRoot}/Gynoid2000_avatar.asset";
            if (save)
            {
                Mesh mesh = Object.Instantiate(smr.sharedMesh);
                mesh.name = "Gynoid2000";
                Matrix4x4[] bind = mesh.bindposes;
                for (int i = 0; i < bind.Length; i++)
                {
                    float k = scaleBefore[i] / smr.bones[i].lossyScale.x;
                    bind[i] = Matrix4x4.Scale(Vector3.one * k) * bind[i];
                }

                mesh.bindposes = bind;
                AssetDatabase.DeleteAsset(meshPath);
                AssetDatabase.CreateAsset(mesh, meshPath);

                var mi = (ModelImporter)AssetImporter.GetAtPath(GynoidFbx);
                HumanDescription hd = mi.humanDescription;
                hd.skeleton = inst.GetComponentsInChildren<Transform>().Select(t => new SkeletonBone
                {
                    name = t.name,
                    position = t.localPosition,
                    rotation = t.localRotation,
                    scale = t.localScale,
                }).ToArray();
                Avatar avatar = AvatarBuilder.BuildHumanAvatar(inst, hd);
                avatar.name = "Gynoid2000";
                Debug.Log($"[CrewScaffolder] gynoid avatar human {avatar.isHuman} valid {avatar.isValid}");
                AssetDatabase.DeleteAsset(avatarPath);
                AssetDatabase.CreateAsset(avatar, avatarPath);
            }

            smr.sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
            if (save)
            {
                BuildArmsMesh(smr);
            }
        }

        private const string ArmsMeshPath = GynoidRoot + "/Gynoid2000_arms_mesh.asset";

        /// <summary>
        /// The first-person copy of the body: forearms slimmed toward their bone, since the camera
        /// sits right above them. Each vertex moves in by how much it's skinned to a forearm.
        /// </summary>
        private static void BuildArmsMesh(SkinnedMeshRenderer smr, float elbowGirth = 0.8f, float wristGirth = 0.42f)
        {
            Mesh mesh = Object.Instantiate(smr.sharedMesh);
            mesh.name = "Gynoid2000_arms";
            Transform[] bones = smr.bones;
            Matrix4x4[] bind = mesh.bindposes;
            var slim = new HashSet<int>();
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i].name is "mixamorig:LeftForeArm" or "mixamorig:RightForeArm")
                {
                    slim.Add(i);
                }
            }

            Vector3[] v = mesh.vertices;
            BoneWeight[] w = mesh.boneWeights;
            (int bone, float weight)[] Weights(BoneWeight bw) => new[] { (bw.boneIndex0, bw.weight0), (bw.boneIndex1, bw.weight1), (bw.boneIndex2, bw.weight2), (bw.boneIndex3, bw.weight3) };

            // how far along each forearm its skin runs (bone space +Y, elbow to wrist)
            var reach = new Dictionary<int, float>();
            for (int k = 0; k < v.Length; k++)
            {
                foreach ((int bone, float weight) in Weights(w[k]))
                {
                    if (weight < 0.5f || !slim.Contains(bone)) continue;
                    float y = bind[bone].MultiplyPoint3x4(v[k]).y;
                    reach[bone] = Mathf.Max(reach.TryGetValue(bone, out float r) ? r : 0f, y);
                }
            }

            for (int k = 0; k < v.Length; k++)
            {
                Vector3 moved = v[k];
                foreach ((int bone, float weight) in Weights(w[k]))
                {
                    if (weight <= 0f || !slim.Contains(bone)) continue;
                    // bone space: the forearm runs along +Y, so pull x and z in, more toward the
                    // wrist, where the camera looks straight at the end of the tube
                    Vector3 b = bind[bone].MultiplyPoint3x4(v[k]);
                    float girth = Mathf.Lerp(elbowGirth, wristGirth, Mathf.Clamp01(b.y / reach[bone]));
                    var thin = new Vector3(b.x * girth, b.y, b.z * girth);
                    moved += (bind[bone].inverse.MultiplyPoint3x4(thin) - v[k]) * weight;
                }

                v[k] = moved;
            }

            mesh.vertices = v;
            mesh.RecalculateBounds();
            AssetDatabase.DeleteAsset(ArmsMeshPath);
            AssetDatabase.CreateAsset(mesh, ArmsMeshPath);
        }

        private static Avatar GynoidAvatar => AssetDatabase.LoadAssetAtPath<Avatar>($"{GynoidRoot}/Gynoid2000_avatar.asset");

        private static void BuildGynoidPrefab(int index, AnimatorController controller)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(GynoidFbx);
            var inst = (GameObject)Object.Instantiate(model);
            inst.name = $"Crew_{index}";
            Transform[] skeleton = inst.GetComponentsInChildren<Transform>();
            NormalizeGynoid(inst, index == 0);
            var fixedPos = skeleton.Select(t => t.localPosition).ToArray();
            var fixedRot = skeleton.Select(t => t.localRotation).ToArray();
            var fixedScale = skeleton.Select(t => t.localScale).ToArray();
            foreach (Renderer r in inst.GetComponentsInChildren<Renderer>())
            {
                r.sharedMaterials = r.sharedMaterials.Select(slot =>
                {
                    string n = slot == null ? "" : slot.name.ToLowerInvariant();
                    string set = n.Contains("glass") ? "glass" : n.Contains("black") ? "black" : "white";
                    return GynoidMaterial(set, index);
                }).ToArray();
                if (r is SkinnedMeshRenderer smr)
                {
                    smr.updateWhenOffscreen = true; // bones move the mesh far from its bind-pose bounds
                }
            }

            var anim = inst.GetComponent<Animator>();
            anim.avatar = GynoidAvatar;
            anim.runtimeAnimatorController = controller;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var body = inst.AddComponent<CrewBody>();
            body.ArmsMesh = AssetDatabase.LoadAssetAtPath<Mesh>(ArmsMeshPath);
            body.Female = true;

            // assigning the avatar and controller re-binds the Animator, which puts part of the
            // skeleton back to the FBX's own values: put the fixed skeleton back before saving
            for (int i = 0; i < skeleton.Length; i++)
            {
                skeleton[i].localPosition = fixedPos[i];
                skeleton[i].localRotation = fixedRot[i];
                skeleton[i].localScale = fixedScale[i];
            }

            PrefabUtility.SaveAsPrefabAsset(inst, $"{PrefabDir}/Crew_{index}.prefab");
            Object.DestroyImmediate(inst);
        }

        // ---------------------------------------------------------------- inspection

        [MenuItem("Tools/Hull Breach/Inspect Crew And Items")]
        public static void Inspect()
        {
            ConfigureImports();
            ConfigureGynoid();
            string suit = "Gynoid2000";
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(GynoidFbx);
            var inst = (GameObject)Object.Instantiate(model);
            var a = inst.GetComponent<Animator>();
            Bounds b = new(inst.transform.position, Vector3.zero);
            foreach (Renderer r in inst.GetComponentsInChildren<Renderer>())
            {
                b.Encapsulate(r.bounds);
                Debug.Log($"[Inspect] renderer {r.name} {r.GetType().Name} mats [{string.Join(", ", r.sharedMaterials.Select(m => m == null ? "null" : m.name))}]");
            }

            void Walk(Transform t, int d)
            {
                Debug.Log($"[Inspect] node {new string(' ', d * 2)}{t.name} lp {t.localPosition:F3} le {t.localEulerAngles:F1} ls {t.localScale:F3}");
                if (d < 3) foreach (Transform c in t) Walk(c, d + 1);
            }

            Walk(inst.transform, 0);
            var mi = (ModelImporter)AssetImporter.GetAtPath(GynoidFbx);
            Debug.Log($"[Inspect] importer globalScale {mi.globalScale} useFileScale {mi.useFileScale} fileScale {mi.fileScale} bakeAxis {mi.bakeAxisConversion}");
            Debug.Log($"[Inspect] {suit} bounds {b.size:F2} min {b.min:F2} human {a?.avatar?.isHuman} valid {a?.avatar?.isValid}");
            if (a != null && a.isHuman)
            {
                foreach (HumanBodyBones hb in new[] { HumanBodyBones.Hips, HumanBodyBones.Head, HumanBodyBones.RightHand, HumanBodyBones.LeftHand, HumanBodyBones.RightShoulder, HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexDistal, HumanBodyBones.RightThumbProximal, HumanBodyBones.RightLittleProximal, HumanBodyBones.LeftMiddleProximal })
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
