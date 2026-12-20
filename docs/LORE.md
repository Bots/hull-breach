# Lore: Botsone Industries

## Who they are

Botsone Industries is the company that built the ship you're stripping.

They started out making fasteners, which is why the logo is a hex nut with "B1" punched through it. Over about forty years they grew into one of the bigger orbital shipbuilders. Their slogan is **"Built to hold."** It's on every plate, poster and logo in the ship, and the game is called Hull Breach. That's the joke.

## What happened

Botsone ran a line of deep salvage tenders out of Orbital Yard 4: small, crew-of-six ships sent out to strip wrecks. Then the company went quiet. Nobody's sure whether it went bust, got bought out or just stopped answering. Either way the tenders got left wherever they were parked, with a lot of expensive tech still bolted in.

That's where you come in. Your crew are freelancers stripping abandoned Botsone hulls. The irony of salvagers salvaging a salvage ship is on purpose.

Botsone still technically owns every hull, which is why the corridors say "PROPERTY OF BOTSONE INDUSTRIES. UNAUTHORISED SALVAGE WILL BE PROSECUTED." Nobody has ever been prosecuted.

## The MVP ship

- **Hull no.** BN-0471
- **Class:** deep salvage tender
- **Built:** Orbital Yard 4, laid down 2094.11
- **Crew:** 6
- **Pressure rating:** 1.4 atm

## Where it shows up in the game

- **Company logo** on the south wall of Sector A (crew staging) and Sector E (extraction).
- **Builder's plate** by the first pressure door in Sector A.
- **Morale posters**, one per section. There are ten of them in `Resources/Posters` and `PosterShuffle` deals a different set onto the walls every dive (seeded off the room code, so the whole crew sees the same ones). They're the usual corporate stuff gone wrong: days without a pressure incident (000), employee of the month (vacant since 2094), hard hats are mandatory (yes, in space), keep your hands attached.
- **"Property of" stencils** in every corridor.
- **The lobby** shows the contract: strip hull BN-0471.
- **The dive complete screen** logs the salvage against BN-0471.
- **The PA.** Every couple of minutes the ship's automated PA chimes and reads out a Botsone announcement nobody asked for. It's been running unattended since the company went under and it hasn't noticed. Lines live in `Scripts/UI/Quips.cs`.
- **Hazard pay** is listed on the lobby card and the end screen ledger. It's always zero.

The art comes from `tools/generate_branding.py` and is placed by `Assets/Editor/BotsoneBranding.cs`.

## Ideas for later (not built)

- **Procedural ships** get their own hull numbers and build dates, with Botsone ship classes as derelict tiers.
- **Faction:** Botsone could come back as a threat, such as corporate repo drones, a recall notice that shortens the dive clock, or a rival contractor crew.
- **Lore pickups:** Botsone memos and shift logs as audio or terminal pickups.
