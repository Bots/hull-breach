using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace HullBreach.Editor
{
    /// <summary>
    /// One-time (idempotent) HDRP migration setup -- see
    /// docs/HDRP_ART_UPGRADE_PLAN.md Phase 1. Run via
    /// `-executeMethod HullBreach.Editor.HDRPSetup.Run`. Kept as
    /// permanent tooling (not throwaway) since it's a safe,
    /// idempotent "ensure the project is wired for HDRP" step rather
    /// than a one-off diagnostic -- useful again if the pipeline asset
    /// or global settings ever need recreating.
    ///
    /// Does four things, each using HDRP's own official entry points
    /// rather than hand-rolled equivalents:
    ///   1. PlayerSettings.colorSpace = Linear (HDRP requires it).
    ///   2. Create + assign an HDRenderPipelineAsset as the default
    ///      render pipeline.
    ///   3. Extract every FBX-embedded Material sub-asset in
    ///      Assets/Art/ into a real standalone .mat file.
    ///      Unity's official material upgrader only scans real .mat
    ///      files on disk (AssetDatabase.FindAssets with a
    ///      glob:"**/*.mat" filter) -- non-extracted materials living
    ///      inside an imported FBX (which is how the Kenney/Quaternius
    ///      kits' materials exist today) are invisible to it, so they
    ///      would otherwise stay on the Standard shader and render as
    ///      HDRP's magenta "unsupported shader" fallback.
    ///   4. Run HDRP's own batch material upgrader
    ///      (Edit/Rendering/Materials/Convert All Built-in Materials
    ///      to HDRP) so every Standard-shader .mat in the project --
    ///      now including the newly-extracted ones -- becomes
    ///      HDRP/Lit.
    ///
    /// What this does NOT do: lighting/post-processing (Phase 2),
    /// swapping in higher-fidelity art (Phase 3+). Those need a human
    /// looking at the live Editor to tune -- see the plan doc for why
    /// this agent can't do that part blind (headless batchmode cannot
    /// render/screenshot on this machine).
    /// </summary>
    public static class HDRPSetup
    {
        private const string PipelineAssetPath = "Assets/Settings/HDRenderPipelineAsset.asset";
        private const string ArtRoot = "Assets/Art";

        public static void Run()
        {
            EnsureVulkanOnLinux();

            if (PlayerSettings.colorSpace != ColorSpace.Linear)
            {
                PlayerSettings.colorSpace = ColorSpace.Linear;
                Debug.Log("[HDRP SETUP] Switched PlayerSettings.colorSpace to Linear.");
            }
            else
            {
                Debug.Log("[HDRP SETUP] Color space already Linear.");
            }

            var asset = AssetDatabase.LoadAssetAtPath<HDRenderPipelineAsset>(PipelineAssetPath);
            if (asset == null)
            {
                Directory.CreateDirectory("Assets/Settings");
                asset = ScriptableObject.CreateInstance<HDRenderPipelineAsset>();
                AssetDatabase.CreateAsset(asset, PipelineAssetPath);
                Debug.Log($"[HDRP SETUP] Created {PipelineAssetPath}.");
            }
            else
            {
                Debug.Log($"[HDRP SETUP] Reusing existing {PipelineAssetPath}.");
            }

            if (GraphicsSettings.defaultRenderPipeline != asset)
            {
                GraphicsSettings.defaultRenderPipeline = asset;
                Debug.Log("[HDRP SETUP] Assigned GraphicsSettings.defaultRenderPipeline.");
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            ExtractEmbeddedFbxMaterials();

            bool upgraderRan = EditorApplication.ExecuteMenuItem("Edit/Rendering/Materials/Convert All Built-in Materials to HDRP");
            Debug.Log($"[HDRP SETUP] Convert All Built-in Materials to HDRP menu item invoked: {upgraderRan}");

            AssetDatabase.SaveAssets();
            Debug.Log("[HDRP SETUP] Done. Check ProjectSettings/GraphicsSettings.asset for " +
                      "an HDRenderPipelineGlobalSettings reference -- if absent, open " +
                      "Window/Rendering/HDRP Wizard once in a live Editor and click \"Fix All\".");
        }

        /// <summary>
        /// HDRP flat-out doesn't support OpenGLCore on Linux ("Platform
        /// StandaloneLinux64 with graphics API OpenGLCore is not
        /// supported with HDRP" -- thrown as a GUI error the moment the
        /// Editor/Wizard touches it). Vulkan is HDRP's supported Linux
        /// API; this pins it explicitly instead of relying on Unity's
        /// "Auto Graphics API" default list, which still offers
        /// OpenGLCore as a fallback entry on Linux.
        /// </summary>
        private static void EnsureVulkanOnLinux()
        {
            const BuildTarget target = BuildTarget.StandaloneLinux64;
            var wanted = new[] { GraphicsDeviceType.Vulkan };

            if (PlayerSettings.GetUseDefaultGraphicsAPIs(target))
            {
                PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
                Debug.Log("[HDRP SETUP] Disabled 'Auto Graphics API' for Linux (was including unsupported OpenGLCore).");
            }

            GraphicsDeviceType[] current = PlayerSettings.GetGraphicsAPIs(target);
            bool alreadyVulkanOnly = current.Length == 1 && current[0] == GraphicsDeviceType.Vulkan;
            if (!alreadyVulkanOnly)
            {
                PlayerSettings.SetGraphicsAPIs(target, wanted);
                Debug.Log("[HDRP SETUP] Set Linux Graphics APIs to Vulkan only (was: " +
                          string.Join(", ", current) + ").");
            }
            else
            {
                Debug.Log("[HDRP SETUP] Linux Graphics APIs already Vulkan-only.");
            }
        }

        /// <summary>
        /// Extracts every embedded Material sub-asset found in any FBX
        /// under Assets/Art/ into a sibling Materials/ folder next to
        /// the model, mirroring what the Model Importer's own
        /// "Extract Materials" inspector button does. Idempotent: once
        /// extracted, a model's materials are external references, so
        /// re-running this is a no-op for models already done.
        /// </summary>
        private static void ExtractEmbeddedFbxMaterials()
        {
            string[] fbxGuids = AssetDatabase.FindAssets("t:Model", new[] { ArtRoot });
            var seenPaths = new HashSet<string>();
            int extractedCount = 0;

            foreach (string guid in fbxGuids)
            {
                string fbxPath = AssetDatabase.GUIDToAssetPath(guid);
                if (!seenPaths.Add(fbxPath))
                {
                    continue;
                }

                Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
                string materialsDir = Path.Combine(Path.GetDirectoryName(fbxPath) ?? ArtRoot, "Materials").Replace('\\', '/');

                foreach (Object sub in subAssets)
                {
                    // Every sub-asset of an FBX reports IsForeignAsset == true
                    // (it means "produced by a non-native/foreign importer",
                    // i.e. the FBX importer itself -- not "already extracted
                    // to its own file"). The actual embedded-vs-extracted
                    // signal is IsSubAsset: true while still embedded, false
                    // (and a different asset path entirely) once extracted.
                    if (sub is not Material material || !AssetDatabase.IsSubAsset(material))
                    {
                        continue;
                    }

                    Directory.CreateDirectory(materialsDir);
                    string newPath = AssetDatabase.GenerateUniqueAssetPath($"{materialsDir}/{material.name}.mat");
                    string error = AssetDatabase.ExtractAsset(material, newPath);
                    if (string.IsNullOrEmpty(error))
                    {
                        extractedCount++;
                    }
                    else
                    {
                        Debug.LogWarning($"[HDRP SETUP] Failed to extract material '{material.name}' from {fbxPath}: {error}");
                    }
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[HDRP SETUP] Extracted {extractedCount} embedded FBX material(s) from {fbxGuids.Length} model(s) under {ArtRoot}.");
        }
    }
}
