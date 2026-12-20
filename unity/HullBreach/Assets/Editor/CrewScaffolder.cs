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
    /// Builds the crew from Microsoft Rocketbox avatars (MIT, Assets/Art/ThirdParty/Rocketbox,
    /// brought in by tools/import_rocketbox.py): one suit per crew slot, HDRP materials, the
    /// Rocketbox locomotion clips on their own skeleton, full finger bones for the grips, and a
    /// slim-forearm copy of each mesh for the first-person arms. Writes one prefab per slot to
    /// Resources/Crew, which PlayerAvatar spawns at runtime.
    /// </summary>
    public static class CrewScaffolder
    {
        public const string Root = "Assets/Art/ThirdParty/Rocketbox";
        public const string ControllerPath = Root + "/CrewLocomotion.controller";
        public const string PrefabDir = "Assets/Resources/Crew";

        // crew slot -> suit, in join order
        public static readonly string[] Suits = { "Construction_Male_03", "Construction_Female_01", "Police_Male_02", "Military_Female_01" };
        public static int CrewSlots => Suits.Length;

        private static readonly string[] LoopClips = { "m_idle_neutral_01", "f_idle_neutral_01", "m_walk_neutral_01", "m_run_slow_01", "m_run_fast_01" };

        // Quaternius Universal Animation Library (CC0), the root motion export: the Animator
        // ignores root motion, but it gives each clip a ground speed to set blend thresholds by
        public const string UalPath = "Assets/Art/ThirdParty/Quaternius/UAL1_Standard_RM.fbx";
        public const string UpperBodyMaskPath = Root + "/CrewUpperBody.mask";
        private static readonly string[] UalClips = { "Crouch_Idle_Loop", "Crouch_Fwd_Loop", "Death01", "Hit_Chest", "Hit_Head", "Fixing_Kneeling" };
        private static bool UalLoops(string clip) => clip.EndsWith("_Loop") || clip == "Fixing_Kneeling";

        private static string SuitFbx(string suit) => $"{Root}/{suit}/{suit}.fbx";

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

        /// <summary>The suits (humanoid, no animation) and the locomotion clips (humanoid, looping, in place).</summary>
        public static void ConfigureImports()
        {
            foreach (string suit in Suits)
            {
                var mi = (ModelImporter)AssetImporter.GetAtPath(SuitFbx(suit));
                if (mi == null)
                {
                    Debug.LogError($"[CrewScaffolder] missing {SuitFbx(suit)}, run tools/import_rocketbox.py");
                    continue;
                }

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
                    bool alpha = tex.Contains("_opacity_color");
                    if (ti.textureType != type || ti.sRGBTexture != srgb || ti.maxTextureSize != 2048 || ti.alphaIsTransparency != alpha)
                    {
                        ti.textureType = type;
                        ti.sRGBTexture = srgb;
                        ti.maxTextureSize = 2048;
                        ti.alphaIsTransparency = alpha;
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

            ConfigureUal();
        }

        private static void ConfigureUal()
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(UalPath);
            if (mi == null)
            {
                Debug.LogError($"[CrewScaffolder] missing {UalPath}");
                return;
            }

            mi.animationType = ModelImporterAnimationType.Human;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importAnimation = true;
            mi.importBlendShapes = false;
            mi.importCameras = false;
            mi.importLights = false;
            var keep = new List<ModelImporterClipAnimation>();
            foreach (ModelImporterClipAnimation c in mi.defaultClipAnimations)
            {
                string name = c.takeName.Substring(c.takeName.LastIndexOf('|') + 1);
                if (!UalClips.Contains(name)) continue;
                c.name = name;
                c.loopTime = UalLoops(name);
                c.loopPose = UalLoops(name);
                c.lockRootRotation = true;
                c.keepOriginalOrientation = true;
                c.rotationOffset = 180f; // the pack's armature faces -Z
                c.lockRootHeightY = true;
                c.keepOriginalPositionY = true;
                c.lockRootPositionXZ = false; // root motion, ignored: the body stays centred on the capsule
                keep.Add(c);
            }

            mi.clipAnimations = keep.ToArray();
            mi.SaveAndReimport();
        }

        public static AnimationClip UalClip(string name) =>
            AssetDatabase.LoadAllAssetsAtPath(UalPath).OfType<AnimationClip>().FirstOrDefault(c => c.name == name);

        /// <summary>Spine, head and arms: for hit flinches on top of whatever the legs are doing.</summary>
        private static AvatarMask UpperBodyMask()
        {
            AssetDatabase.DeleteAsset(UpperBodyMaskPath);
            var m = new AvatarMask();
            for (var part = AvatarMaskBodyPart.Root; part < AvatarMaskBodyPart.LastBodyPart; part++)
            {
                bool on = part is AvatarMaskBodyPart.Body or AvatarMaskBodyPart.Head or AvatarMaskBodyPart.LeftArm or AvatarMaskBodyPart.RightArm;
                m.SetHumanoidBodyPartActive(part, on);
            }

            AssetDatabase.CreateAsset(m, UpperBodyMaskPath);
            return m;
        }

        public static AnimationClip Clip(string name) =>
            AssetDatabase.LoadAllAssetsAtPath($"{Root}/Animations/{name}.fbx").OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview"));

        // ---------------------------------------------------------------- controller

        /// <summary>
        /// Speed (m/s, signed: negative walks backwards), Crouch, Downed, Fixing (kneeling over a
        /// crewmate), Hit (trigger, upper body flinch). Blend thresholds are each clip's own ground
        /// speed, so feet match the capsule's real speed instead of skating.
        /// </summary>
        public static AnimatorController BuildController()
        {
            AssetDatabase.DeleteAsset(ControllerPath);
            AnimatorController ac = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ac.AddParameter("Crouch", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Female", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Downed", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Fixing", AnimatorControllerParameterType.Bool);
            ac.AddParameter("Hit", AnimatorControllerParameterType.Trigger);
            ac.AddParameter("HitHead", AnimatorControllerParameterType.Bool);

            AnimatorControllerLayer layer = ac.layers[0];
            layer.iKPass = true;
            ac.layers = new[] { layer };
            AnimatorStateMachine sm = layer.stateMachine;

            AnimationClip idleM = Clip("m_idle_neutral_01"), idleF = Clip("f_idle_neutral_01");
            AnimationClip walk = Clip("m_walk_neutral_01"), jog = Clip("m_run_slow_01"), run = Clip("m_run_fast_01");
            AnimationClip crouchIdle = UalClip("Crouch_Idle_Loop"), crouchWalk = UalClip("Crouch_Fwd_Loop");
            AnimationClip death = UalClip("Death01"), fixing = UalClip("Fixing_Kneeling");
            AnimationClip hitChest = UalClip("Hit_Chest"), hitHead = UalClip("Hit_Head");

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

            // crouched: its own blend tree, so crouch walking doesn't stand up into the walk
            AnimatorState crouchState = ac.CreateBlendTreeInController("Crouch", out BlendTree ctree, 0);
            ctree.blendType = BlendTreeType.Simple1D;
            ctree.blendParameter = "Speed";
            ctree.useAutomaticThresholds = false;
            float cs = Mathf.Max(0.5f, crouchWalk.averageSpeed.magnitude);
            // the game crouches at 1.75 m/s, three times the clip's pace: at full speed play it 2.2x
            // (any faster and the legs go frantic) and let the last bit slide
            const float crouchTop = 1.75f, crouchRate = 2.2f;
            ctree.AddChild(crouchWalk, -crouchTop);
            ctree.AddChild(crouchWalk, -cs);
            ctree.AddChild(crouchIdle, 0f);
            ctree.AddChild(crouchWalk, cs);
            ctree.AddChild(crouchWalk, crouchTop);
            ctree.children = SetSpeed(SetSpeed(SetSpeed(ctree.children, 0, -crouchRate), 1, -1f), 4, crouchRate);
            Debug.Log($"[CrewScaffolder] clip speeds crouch {cs:F2} m/s, death {death.length:F2}s, fixing {fixing.length:F2}s");
            Link(move, crouchState, 0.25f, ("Crouch", true));
            Link(crouchState, move, 0.25f, ("Crouch", false));

            // down on the deck: plays once and holds the last frame until revived
            AnimatorState downState = sm.AddState("Down");
            downState.motion = death;
            AnimatorStateTransition toDown = sm.AddAnyStateTransition(downState);
            toDown.hasExitTime = false;
            toDown.duration = 0.15f;
            toDown.canTransitionToSelf = false;
            toDown.AddCondition(AnimatorConditionMode.If, 0, "Downed");
            Link(downState, move, 0.6f, ("Downed", false));

            // kneeling over a downed crewmate while bringing them back
            AnimatorState fixState = sm.AddState("Fixing");
            fixState.motion = fixing;
            Link(move, fixState, 0.3f, ("Fixing", true), ("Downed", false));
            Link(crouchState, fixState, 0.3f, ("Fixing", true), ("Downed", false));
            Link(fixState, move, 0.35f, ("Fixing", false));

            // hit flinch: upper body only, over whatever the legs are doing
            var hitLayer = new AnimatorControllerLayer
            {
                name = "Hit",
                defaultWeight = 0f, // PlayerAvatar fades it in for each hit: an idle override layer would pin the arms
                avatarMask = UpperBodyMask(),
                blendingMode = AnimatorLayerBlendingMode.Override,
                stateMachine = new AnimatorStateMachine { name = "Hit", hideFlags = HideFlags.HideInHierarchy },
            };
            AssetDatabase.AddObjectToAsset(hitLayer.stateMachine, ac);
            AnimatorStateMachine hsm = hitLayer.stateMachine;
            AnimatorState idleHit = hsm.AddState("None");
            hsm.defaultState = idleHit;
            foreach ((AnimationClip clip, bool head) in new[] { (hitChest, false), (hitHead, true) })
            {
                AnimatorState h = hsm.AddState(clip.name);
                h.motion = clip;
                AnimatorStateTransition t = hsm.AddAnyStateTransition(h);
                t.hasExitTime = false;
                t.duration = 0.05f;
                t.canTransitionToSelf = true;
                t.AddCondition(AnimatorConditionMode.If, 0, "Hit");
                t.AddCondition(head ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0, "HitHead");
                AnimatorStateTransition back = h.AddTransition(idleHit);
                back.hasExitTime = true;
                back.exitTime = 0.75f;
                back.duration = 0.25f;
            }

            ac.AddLayer(hitLayer);

            EditorUtility.SetDirty(ac);
            return ac;
        }

        private static void Link(AnimatorState from, AnimatorState to, float duration, params (string param, bool on)[] when)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = false;
            t.duration = duration;
            foreach ((string param, bool on) in when)
            {
                t.AddCondition(on ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0, param);
            }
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
            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_NormalMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tex + "_normal.png"));
            mat.SetFloat("_NormalScale", 1f);
            mat.SetTexture("_MaskMap", AssetDatabase.LoadAssetAtPath<Texture2D>(tex + "_mask.png"));
            mat.SetFloat("_MetallicRemapMax", 1f);
            mat.SetFloat("_SmoothnessRemapMin", 0f);
            mat.SetFloat("_SmoothnessRemapMax", 1f);
            if (set.EndsWith("_opacity"))
            {
                // eyelashes, hair strands and strap edges: cut out on the colour map's alpha
                mat.SetFloat("_AlphaCutoffEnable", 1f);
                mat.SetFloat("_AlphaCutoff", 0.4f);
                mat.SetFloat("_DoubleSidedEnable", 1f);
            }

            HDMaterial.ValidateMaterial(mat);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>
        /// The first-person copy of one skinned mesh: forearms slimmed toward their bone, since the
        /// camera sits right above them. Each vertex moves in by how much it's skinned to a forearm.
        /// Null when the mesh has no forearm skin (head, helmet).
        /// </summary>
        private static Mesh BuildArmsMesh(SkinnedMeshRenderer smr, Transform leftLower, Transform rightLower, Transform[] armRoots, string path, float elbowGirth = 0.85f, float wristGirth = 0.6f)
        {
            Transform[] bones = smr.bones;
            // collarbones down: everything else (torso, collar, neck, legs) is cut out of the mesh
            var armBones = new HashSet<int>();
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] != null && armRoots.Any(r => r != null && bones[i].IsChildOf(r)))
                {
                    armBones.Add(i);
                }
            }

            var slim = new HashSet<int>();
            for (int i = 0; i < bones.Length; i++)
            {
                if (bones[i] == leftLower || bones[i] == rightLower)
                {
                    slim.Add(i);
                }
            }

            Mesh mesh = Object.Instantiate(smr.sharedMesh);
            mesh.name = smr.sharedMesh.name + "_arms";
            Matrix4x4[] bind = mesh.bindposes;
            Vector3[] v = mesh.vertices;
            BoneWeight[] w = mesh.boneWeights;
            (int bone, float weight)[] Weights(BoneWeight bw) => new[] { (bw.boneIndex0, bw.weight0), (bw.boneIndex1, bw.weight1), (bw.boneIndex2, bw.weight2), (bw.boneIndex3, bw.weight3) };

            // which bone-space axis each forearm runs along (the one its skin spreads furthest on),
            // and how far along it the skin reaches
            var axis = new Dictionary<int, int>();
            var reach = new Dictionary<int, float>();
            foreach (int bone in slim)
            {
                Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
                for (int k = 0; k < v.Length; k++)
                {
                    if (Weights(w[k]).Any(x => x.bone == bone && x.weight >= 0.5f))
                    {
                        Vector3 b = bind[bone].MultiplyPoint3x4(v[k]);
                        lo = Vector3.Min(lo, b);
                        hi = Vector3.Max(hi, b);
                    }
                }

                if (float.IsInfinity(lo.x))
                {
                    continue;
                }

                Vector3 size = hi - lo;
                int a = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
                axis[bone] = a;
                reach[bone] = Mathf.Max(Mathf.Abs(lo[a]), Mathf.Abs(hi[a]));
            }

            if (axis.Count == 0)
            {
                Object.DestroyImmediate(mesh);
                return null;
            }

            for (int k = 0; k < v.Length; k++)
            {
                Vector3 moved = v[k];
                foreach ((int bone, float weight) in Weights(w[k]))
                {
                    if (weight <= 0f || !axis.TryGetValue(bone, out int a)) continue;
                    Vector3 b = bind[bone].MultiplyPoint3x4(v[k]);
                    float girth = Mathf.Lerp(elbowGirth, wristGirth, Mathf.Clamp01(Mathf.Abs(b[a]) / reach[bone]));
                    Vector3 thin = b * girth;
                    thin[a] = b[a];
                    moved += (bind[bone].inverse.MultiplyPoint3x4(thin) - v[k]) * weight;
                }

                v[k] = moved;
            }

            mesh.vertices = v;

            // keep a triangle only if all its corners are mostly arm: a clean cut at the collar, so
            // sliding a shoulder can't drag a sheet of chest or neck skin across the view
            float ArmWeight(BoneWeight bw) => Weights(bw).Where(x => armBones.Contains(x.bone)).Sum(x => x.weight);
            bool[] arm = w.Select(bw => ArmWeight(bw) >= 0.5f).ToArray();
            int kept = 0, total = 0;
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                int[] tris = mesh.GetTriangles(sub);
                var keep = new List<int>(tris.Length);
                for (int t = 0; t < tris.Length; t += 3)
                {
                    if (arm[tris[t]] && arm[tris[t + 1]] && arm[tris[t + 2]])
                    {
                        keep.Add(tris[t]);
                        keep.Add(tris[t + 1]);
                        keep.Add(tris[t + 2]);
                    }
                }

                total += tris.Length / 3;
                kept += keep.Count / 3;
                mesh.SetTriangles(keep, sub);
            }

            Debug.Log($"[CrewScaffolder] {mesh.name}: kept {kept} of {total} triangles for the first-person arms");
            mesh.RecalculateBounds();
            AssetDatabase.DeleteAsset(path);
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static void BuildPrefab(int index, string suit, AnimatorController controller)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(SuitFbx(suit));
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

            Transform leftLower = anim.GetBoneTransform(HumanBodyBones.LeftLowerArm), rightLower = anim.GetBoneTransform(HumanBodyBones.RightLowerArm);
            var armsRenderers = new List<SkinnedMeshRenderer>();
            var armsMeshes = new List<Mesh>();
            foreach (SkinnedMeshRenderer smr in inst.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                Transform[] armRoots =
                {
                    anim.GetBoneTransform(HumanBodyBones.LeftShoulder) ?? anim.GetBoneTransform(HumanBodyBones.LeftUpperArm),
                    anim.GetBoneTransform(HumanBodyBones.RightShoulder) ?? anim.GetBoneTransform(HumanBodyBones.RightUpperArm),
                };
                Mesh arms = BuildArmsMesh(smr, leftLower, rightLower, armRoots, $"{Root}/{suit}/{suit}_{smr.name}_arms.asset");
                if (arms != null)
                {
                    armsRenderers.Add(smr);
                    armsMeshes.Add(arms);
                }
            }

            body.ArmsRenderers = armsRenderers.ToArray();
            body.ArmsMeshes = armsMeshes.ToArray();
            Debug.Log($"[CrewScaffolder] Crew_{index} = {suit}: {inst.GetComponentsInChildren<Renderer>().Length} renderers, " +
                $"{armsMeshes.Count} slimmed for first person, human {anim.isHuman}, fingers {anim.GetBoneTransform(HumanBodyBones.RightIndexDistal) != null}");

            PrefabUtility.SaveAsPrefabAsset(inst, $"{PrefabDir}/Crew_{index}.prefab");
            Object.DestroyImmediate(inst);
        }

        // ---------------------------------------------------------------- inspection

        [MenuItem("Tools/Hull Breach/Inspect Crew And Items")]
        public static void Inspect()
        {
            ConfigureImports();
            foreach (string suit in Suits)
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(SuitFbx(suit));
                var inst = (GameObject)Object.Instantiate(model);
                var a = inst.GetComponent<Animator>();
                Bounds b = new(inst.transform.position, Vector3.zero);
                foreach (Renderer r in inst.GetComponentsInChildren<Renderer>())
                {
                    b.Encapsulate(r.bounds);
                    Debug.Log($"[Inspect] {suit} renderer {r.name} {r.GetType().Name} mats [{string.Join(", ", r.sharedMaterials.Select(m => m == null ? "null" : m.name))}] verts {(r is SkinnedMeshRenderer s ? s.sharedMesh.vertexCount : 0)}");
                }

                Debug.Log($"[Inspect] {suit} bounds {b.size:F2} min {b.min:F2} human {a?.avatar?.isHuman} valid {a?.avatar?.isValid}");
                if (a != null && a.isHuman)
                {
                    foreach (HumanBodyBones hb in new[] { HumanBodyBones.Hips, HumanBodyBones.Head, HumanBodyBones.RightHand, HumanBodyBones.RightLowerArm, HumanBodyBones.RightIndexProximal, HumanBodyBones.RightIndexDistal, HumanBodyBones.RightThumbProximal, HumanBodyBones.RightLittleProximal })
                    {
                        Transform t = a.GetBoneTransform(hb);
                        Debug.Log($"[Inspect] {suit} bone {hb} -> {(t == null ? "none" : t.name + " at " + t.position.ToString("F2"))}");
                    }
                }

                Object.DestroyImmediate(inst);
            }

            foreach (string clip in UalClips)
            {
                AnimationClip c = UalClip(clip);
                Debug.Log($"[Inspect] ual clip {clip}: {(c == null ? "MISSING" : $"len {c.length:F2}s speed {c.averageSpeed} human {c.humanMotion} loop {c.isLooping}")}");
            }

            foreach (string clip in LoopClips)
            {
                AnimationClip c = Clip(clip);
                Debug.Log($"[Inspect] clip {clip}: {(c == null ? "MISSING" : $"len {c.length:F2}s speed {c.averageSpeed} human {c.humanMotion}")}");
            }
        }
    }
}
