# Desert ground integration and oasis crossing — 2026-11-05

User brief: the race road sits far above the sand; make it feel like racing through a desert. Replace the road over the oasis with a shallow pond crossing, reusing water from the original river theme. Preserve figure-eight grade separation, cave, scenery and sphinx quiz.

## Decisions
- Preserve route XZ, sample order and cumulative distances. Raising adjacent sand rather than lowering the whole route avoids moving the cave, sphinx and landmarks. Modify a copy of the current CavernDunes mesh, preserving its triangle holes. Match exterior road edges and blend to the existing terrain over 35m. Do not lower the cave's existing earth cover. Add narrow matching sand shoulders where the 2m terrain grid cannot meet a road edge exactly.
- Replace tall exterior sandstone parapets with low sandy banks; retain the course boundary logic. Keep vertical separation at the crossing and the cave's floor/walls/colliders untouched. Road mesh copies remove exposed slab sides outside the cave; hide now-buried bridge piers.
- Create one irregular oval basin across the route near legacy407.5, with a flat water level near11.764 and a shallow sandy floor. Retire the two side-only ponds. Cut both road rendering and road/parapet collision triangles out of the water footprint so no hidden bridge remains.
- Use a shared oasis surface profile to lower only local driving Y, pitch, restart and follow-camera targets (legacy375–466). This avoids recomputing all route distances. Flat middle386–434, smooth approaches. No gravity/automatic forward movement is introduced.
- Copy JungleRiver/Materials/River_Synty.mat for the desert pond, preserving the shader/textures. Enable depth/opaque textures on the desert camera, following the original river setup. Do not alter river assets or install anything.
- Re-ground existing exterior plants/rocks/village roots by measured old/new terrain height delta. Move any pond-intersecting plants to the shoreline; keep the traversable central lane clear. Preserve artist edits and original source assets.

## Stages and checks
1. Inspect heights, existing meshes, river shader and dependencies; independent plan review.
2. Back up scene/controller; implement terrain/mesh copies and local surface profile; compile; inspect actual driver previews at high road, approach, pond, exit and cave mouth.
3. Measure road-edge gaps, slope continuity, water footprint/depth, absence of road/parapet collisions above water, both crossing levels and cave preservation. Test forward/reverse/no-input stop through oasis and sphinx hold. Compare river source hashes; save scene; final independent review.

No new package, DB change, quiz-content change, remote upload or push. Old scene/meshes retained for rollback.
