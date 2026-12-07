# District gate: the concept look, and walkable once open (design)

Owner, 2026-12-07: "get the locked gates to look like this and to be able to be walked through once they open. Use independent critics to review." Target: `Docs/concepts/map-rework/12-locked-district-gate.png` (the image the owner attached). Owner approved the design below ("Sounds good").

## Intent
A locked district reads as sealed by necromancy at a glance, and buying it visibly breaks the seal and lets the player walk straight in.

## Goals
- Every district gate (`DistrictGate`, placed by `DistrictMap.PlaceGate` at the layout's `gate`/`gateYaw`) looks like concept 12: two stone pillars with capped tops, a hanging lantern on an iron arm and a green banner on each; a stone block arch over them with a glowing green eye keystone; two iron leaves (vertical bars, spear tips, an arched top rail); while locked, glowing green chains crossing the leaves in an X anchored into the pillars, a round seal (stone ring, green swirl, four diamond studs) at the crossing, a green rune circle on the ground in front with a glow line down to it, and a blocker filling the gap.
- Opening: chains, seal and rune go (the existing green burst plays), the blocker goes, the leaves swing **inward** (into the district), clear of the opening; at least 3.6 m clear width.
- The player's real CharacterController walks through every open gate from outside to inside (ramps included); minions still path through (existing `MapSceneTests` gate checks).

## Non-goals / anti-goals
- No paid AssetForge/Tripo work. No new realtime lights (lantern glow is emission and a `GlowDecal`). No change to which districts lock or to the layout.
- Anti-goal: a gate that looks right but snags the player, or leaves that float over a ramp.

## Approaches
1. **Code-built from palette parts and owned KayKit pieces (picked).** Matches how the map is built (`MapBuilder`, `DistrictGate.Build`), no imports, every part named so open/close logic stays simple.
2. KayKit `arch_gate` model: its leaves are joined into one mesh by the forge import, so they cannot swing. Rejected.
3. A new hero model through AssetForge/Tripo: paid and slower; can replace the parts later.

## Design
- `DistrictGate.Build` builds the new parts (pillars, arch, leaves, chains, seal, rune, blocker) from toon palette primitives; optional serialized references for the lantern and banner prefabs and the rune/swirl materials, wired by the scene build (`GreyboxSetup`, beside the existing `openBurst` wiring). Missing references fall back to greybox parts.
- Pillars stand just outside the 5 m gap (`OutlineFences.GateWidth` unchanged), so the clear width stays ~5 m minus nothing.
- Leaves hinge at the gap edges and open by rotating toward -Z (inward).
- Tests: a PlayMode walk-through test over every gate (open all districts, rebake, drive `FirstPersonMotor.SetMoveInput` from 3 m outside to 3 m inside, assert the player arrives); EditMode checks that a locked gate has its chains/seal/rune and blocker, and an open one has neither and leaves no collider in the gap.
- Review: shots (locked close-up, open, a mid-walk frame) beside concept 12; two independent critic subagents; fix and re-shoot.

## Left to the builder
Exact dimensions, colours from the palette, link mesh shape, critic iteration count.
