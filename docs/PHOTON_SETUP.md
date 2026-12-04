# Photon setup

Photon App IDs for this project (not secrets — these ship inside the
client build by design, same as any Fusion/Voice project; fine to keep
in source control, unlike a server-side secret key).

- Fusion App ID: `b98e6279-a3da-48e9-8ad9-9c3774065c7b`
- Voice App ID: `f9c596e8-c13a-4df2-ad17-3cc1166f0e27`

## Status

SDKs not yet imported into `unity/HullBreach/`. Photon gates its
`.unitypackage` downloads behind an authenticated Photon account session
(the direct-looking download URLs on
https://doc.photonengine.com/fusion/v2/getting-started/sdk-download
redirect to the marketing homepage without one) — this has to be a
manual download step in a signed-in browser, not something scriptable
headlessly.

Needed versions (must be a matching pair — Fusion 2.1.x only pairs with
the Realtime5 Voice package, not the older Voice 2.0.x build):
- Fusion SDK 2.1.4 Stable
- Voice 2.65 Realtime5

## Once the .unitypackage files are in `sdks/` at the repo root

1. Import both via the Editor CLI (no GUI needed):
   ```
   /home/bots/Unity/Hub/Editor/6000.0.85f2/Editor/Unity -batchmode -nographics -quit \
     -projectPath /home/bots/Work/hull-breach/unity/HullBreach \
     -importPackage /home/bots/Work/hull-breach/sdks/<fusion-file>.unitypackage

   /home/bots/Unity/Hub/Editor/6000.0.85f2/Editor/Unity -batchmode -nographics -quit \
     -projectPath /home/bots/Work/hull-breach/unity/HullBreach \
     -importPackage /home/bots/Work/hull-breach/sdks/<voice-file>.unitypackage
   ```
2. Set the two App IDs above in Fusion's generated
   `PhotonAppSettings.asset` (exact path/fields depend on the SDK version
   actually imported — inspect the asset after import rather than
   guessing its schema ahead of time).
3. Confirm Asset Serialization stays Force Text (already satisfied,
   `ProjectSettings/EditorSettings.asset` has `m_SerializationMode: 2`).
4. Run the two-client connectivity smoke test (MVP_PLAN Phase 0.7).
