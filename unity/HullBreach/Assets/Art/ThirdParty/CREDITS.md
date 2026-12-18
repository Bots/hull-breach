# Third-party art

Most assets in this folder are **CC0 (public domain)**, credited here anyway. The exceptions are
marked: Rocketbox is MIT and the Gynoid 2000 is CC-BY 4.0, which **requires** the credit below
to ship with the game.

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

## Microsoft Rocketbox (https://github.com/microsoft/Microsoft-Rocketbox), MIT
`Rocketbox/`: the idle, walk, run and crouch clips the crew plays, under `Rocketbox/Animations/`. The old crew
bodies (Fire_Female_02, Fire_Female_03, Fire_Male_04, Fire_Male_07) are still here but unused.
Licence text in `Rocketbox/LICENSE.txt`.

Downloaded 2026-12-17.

## Gynoid 2000 Series by Loves_Art, CC-BY 4.0
"Gynoid 2000 Series" (https://sketchfab.com/3d-models/gynoid-2000-series-56993f528d7041f9b734c0221f5dffe0)
by Loves_Art (https://sketchfab.com/Loves_Art), licensed under Creative Commons Attribution 4.0
(http://creativecommons.org/licenses/by/4.0/).

`Gynoid2000/`: the crew body. Changes: textures cut to 2K, metallic and roughness packed into HDRP
mask maps, the visor redone as dark tinted glass with glowing eyes in a colour per crew slot, a
slimmer-forearm copy of the mesh for the first-person arms, and the armature's 100x scale baked out
at build time (`Editor/CrewScaffolder.cs`). Downloaded 2026-12-17.

## ambientCG (https://ambientcg.com), CC0
`AmbientCG/MetalWalkway013/`: MetalWalkway013 (2K JPG)

Downloaded 2026-12-15.

## Fonts (`Assets/Art/Fonts/`, licence texts alongside)
Copied from the Photon packages already in the project, used by the menu and loading screens.
- Oswald (SIL Open Font License 1.1), The Oswald Project Authors
- Roboto Condensed Light / Regular / Bold (Apache License 2.0), Google
- JetBrains Mono Regular (SIL Open Font License 1.1), JetBrains
