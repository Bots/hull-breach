PBR texture sources for HDRP migration Phase 3 (docs/HDRP_ART_UPGRADE_PLAN.md).

All CC0 (public domain equivalent) -- no attribution legally required,
but recorded here for provenance per house convention.

MetalWallPanel/  -- ambientCG "MetalPlates017A", 2K JPG, https://ambientcg.com/view?id=MetalPlates017A
HullPlateMetal_Worn/ -- ambientCG "MetalPlates013", 2K JPG, https://ambientcg.com/view?id=MetalPlates013
FloorGrating_DiamondPlate/ -- ambientCG "DiamondPlate009", 2K JPG, https://ambientcg.com/view?id=DiamondPlate009
HazardStripe_Generated/ -- SUBSTITUTE: ambientCG has no hazard/warning-stripe decal texture in
  its catalog. This set was procedurally generated (not sourced from ambientCG) to fill the gap --
  treat its AO/Metalness maps as flat placeholders, not real scanned data. Revisit with a real
  scanned/hand-painted hazard stripe texture if the flat look shows.

Each folder has 5 source maps (Color/Normal/Roughness/AmbientOcclusion/Metalness, as shipped by
ambientCG) plus one *_MaskMap.png generated locally by /tmp/pack_maskmaps.py (not committed --
one-off packing script, rerun if a map needs regenerating): HDRP/Lit's MaskMap packs
R=Metallic, G=AmbientOcclusion, B=unused/DetailMask, A=Smoothness(=255-Roughness). ambientCG ships
these as five separate maps; HDRP/Lit wants one packed RGBA texture, so packing is a mandatory
step, not a style choice.

Materials wired up by Assets/Editor/PbrMaterialUpgrade.cs -- see that file's doc comment for which
texture set maps to which extracted Kenney/Quaternius material, and why (name-based matching,
deliberately conservative about guessing which mesh submesh a given material lands on without a
live render to check against).
