# Grounded desert and shallow oasis — 2026-11-05

The desert route now sits against sculpted sand rather than above a detached ground surface. The figure-eight XZ/distance table is unchanged, as are the sphinx encounter and underground cave assets.

- `DesertGroundedOasisBuilder.Apply()` modifies copies stored in Art/Maps/DesertCarpet/Grounded. SourceCavernDunes and SourceRoad assets retain the pre-change geometry for repeatable rebuilding. Existing cave opening triangles and entrance heights are preserved. New sand shoulders close terrain-grid gaps. Exterior .75m stone parapets become .13m sand banks.
- An irregular oval pond crosses the course near legacy407.5. It uses a copy of JungleRiver/Materials/River_Synty.mat and the original Synty/Water shader. The two former side ponds and buried support piers remain inactive for rollback. Water has no collider; the sandy basin floor lies below it.
- The road and bank meshes AND their MeshColliders omit the pond footprint. A shared DesertOasisSurface height profile controls the player, pitch, restart, camera and new road mesh. Legacy375–386 blends into Y11.724, 386–434 stays flat just below water11.764, and 434–466 returns smoothly to the previous grade. Course distance and XZ are unchanged. Sand dust is disabled above water. No gravity acceleration or auto-steering was added.
- Existing exterior scenery is grounded after terrain updates; pond/road-intersecting plants and rocks move outward, and prefab transform overrides are recorded. The builder reports unresolved placements under output/desert/grounded-props-check.txt.

Backups: output/desert/backup/DesertBeforeGroundedOasis.unity and DesertCarpetController-before-grounded-oasis.cs.txt. Before/after driver previews, source hashes and measured geometry/Play results are under output/desert/grounded-* and oasis-play-crossing.png. River source material/shader and the previous cave entrance blend remain unchanged.

No package dependencies, backend changes, remote upload or push were performed. A previous exported unitypackage does not automatically include these changes; export the saved scene and its dependencies when a refreshed team package is requested.
