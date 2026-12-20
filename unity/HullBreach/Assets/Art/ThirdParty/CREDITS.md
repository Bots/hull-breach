# Third-party art

Most assets in this folder are **CC0 (public domain)**, credited here anyway. The exceptions are
marked: Rocketbox is MIT (licence text in `Rocketbox/LICENSE.txt`) and the two laser guns under
`Sketchfab/` are CC BY 4.0, which means the credit below has to stay.

## Poly Haven (https://polyhaven.com), CC0
Textures (2K JPG), `PolyHaven/Textures/`:
metal_plate, metal_plate_02, blue_metal_plate, rusty_metal_sheet, green_metal_rust

These are layered into the procedural ship kit by `tools/generate_textures.py`.

Models (1K FBX), `PolyHaven/Models/`:
mounted_fluorescent_lights, industrial_caged_sconce, modular_industrial_pipes_01,
modular_airduct_rectangular_01, modular_electric_cables, power_box_01, utility_box_01,
utility_box_02, metal_tool_chest, fire_alarm, korean_fire_extinguisher_01,
security_camera_01, vintage_spacecraft_instrument, old_military_compressor,
portable_generator, worn_metal_rack

Organic set for the crashed-planet variant, downloaded 2026-12-16:
- Textures (1K): mossy_rock, lichen_rock, rock_pitted_mossy, roots, mud_forest, brown_mud_02
- Models (1K FBX): moss_01, fern_02, rock_moss_set_01, single_root, boulder_01,
  root_cluster_01, root_cluster_02, pine_roots

Crew belongings, downloaded 2026-12-16:
- Models (1K FBX): metal_stool_01, rubber_boots, modified_thermos, clipboard, binder_notebook,
  metal_toolbox, russian_food_cans_01, trashbag, signal_flashlight, wall_clock,
  metal_trash_can, small_oil_can_01

Items and weapons, downloaded 2026-12-17:
- Models (1K FBX): crowbar_01, service_pistol, bolt_action_rifle_7_62, sledgehammer_01,
  propane_torch, pastic_torch_6v, stick_grenade, ammo_box
  (service_pistol and bolt_action_rifle_7_62 aren't used any more, the laser guns replaced them)

## Sketchfab laser guns, CC BY 4.0 (https://creativecommons.org/licenses/by/4.0/)
Downloaded 2026-12-20 as GLB and converted with `tools/import_glb.py` (meshes baked into one OBJ,
textures shrunk to 2K, metal/roughness turned into HDRP mask maps, the rifle scaled to 1.2 m).
- `Sketchfab/laser_pistol/`: "Pistol" by SINNIK (sinnik),
  https://sketchfab.com/3d-models/pistol-54c52df11e164b42992a7d418d99cd3f
- `Sketchfab/laser_rifle/`: "Sci-FI Sniper Rifle" by Matija Švaco (svacomatija), from a concept by
  Hakob Patrikya, https://sketchfab.com/3d-models/sci-fi-sniper-rifle-2d1bef3aa9ae47c5aee26cc3f032ab31

## Microsoft Rocketbox (https://github.com/microsoft/Microsoft-Rocketbox), MIT
`Rocketbox/`: the crew bodies (Construction_Male_03, Construction_Female_01, Police_Male_02, Military_Female_01,
one per crew slot, downloaded 2026-12-20) and the idle, walk and run clips they play, under
`Rocketbox/Animations/`. Changes: textures converted to PNG with HDRP mask maps (`tools/import_rocketbox.py`) and a
slimmer-forearm copy of each mesh for the first-person arms (`Editor/CrewScaffolder.cs`). The older firefighter
bodies (Fire_Female_02, Fire_Female_03, Fire_Male_04, Fire_Male_07) are still here but unused.
Licence text in `Rocketbox/LICENSE.txt`.

## Quaternius Universal Animation Library (https://quaternius.itch.io/universal-animation-library), CC0
`Quaternius/UAL1_Standard_RM.fbx`: the free Standard tier, root motion export, downloaded 2026-12-20. The crew
use its crouch idle, crouch walk, fall (Death01), kneeling revive (Fixing_Kneeling) and hit flinches
(Hit_Chest, Hit_Head), retargeted onto the Rocketbox bodies as humanoid clips.

Downloaded 2026-12-17.

## ambientCG (https://ambientcg.com), CC0
`AmbientCG/MetalWalkway013/`: MetalWalkway013 (2K JPG)

Downloaded 2026-12-15.

## Fonts (`Assets/Art/Fonts/`, licence texts alongside)
Copied from the Photon packages already in the project, used by the menu and loading screens.
- Oswald (SIL Open Font License 1.1), The Oswald Project Authors
- Roboto Condensed Light / Regular / Bold (Apache License 2.0), Google
- JetBrains Mono Regular (SIL Open Font License 1.1), JetBrains
