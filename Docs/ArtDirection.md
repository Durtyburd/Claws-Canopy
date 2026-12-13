# Wilderness art direction

## User-supplied redwood concept

The current composition reference is [RedwoodForestConcept.jpg](ArtReferences/RedwoodForestConcept.jpg), supplied December 13. It is concept/reference art, not a game screenshot, an asset license, or final naming. Its daylight makes the forms readable; the game remains a stylized low-poly night hunt.

Carry over enormous reddish trunks with flared roots, layered groves, a thick fern/grass/groundcover floor, mossy rocks and fallen timber, uneven river valleys with small waterfalls, open fern clearings, and wooded ridge overlooks. Build believable landforms and vegetation clusters around truck-sized route corridors. The forest should continue beyond the road rather than read as trees scattered on a rectangular flat yard. Keep the original terrain's familiar ground palette and materials, with Corn Shucker informing road/grass transitions.

Next map pass: improve trunk taper/root flares; shape valley banks and ridge silhouettes; make road bends follow terrain; cluster vegetation while preserving loaded-truck clearance; and create one composed river/fern/redwood view before repeating it across the full region. Night readability, actual concealment zones, collision, return routes and measured rendering cost remain part of acceptance.

The original game's terrain is the baseline style the user already likes. Preserve its assets and use its ground layers, vegetation and landforms (`OriginalTerrainReference.md`) when evolving the new scene. Corn Shucker's approved ground-level dirt-road and landscape captures provide additional guidance for grass/soil transitions and rolling ground. Keep the original visual character while adapting the layout for giant redwoods, truck routes and the river. These references do not authorize deletion of the source terrain.

Use [RV There Yet?](https://store.steampowered.com/app/3949040/RV_There_Yet/) as the requested wilderness reference: readable low-poly masses, clear terrain silhouettes, and routes framed by vegetation and rocks. Our composition is a nighttime redwood hunting forest with its own layout and existing project assets.

- Ancient trunks should feel enormous beside crew and truck: roughly 5–7 m diameter on the largest trees, with crowns beginning far above headlight reach. Keep other trees for scale contrast.
- Frame routes with terrain folds, giant trunks and rock masses. Preserve broad truck/load clearances; open clearings are intentional hunting and recovery spaces.
- Dense ferns, shrubs, fallen timber and rocks provide ground-level richness and cover. Only authored concealment patches affect grass visibility; ordinary scenery is not automatically a hiding mechanic.
- Cool moonlit forms and layered fog reveal silhouettes. Warm camp/work lights orient players. Preserve the value of personal white/red lights without turning the whole forest into a flat black silhouette.
- Riverbanks need readable depth cues, crossings, a visible water surface and room for eventual anchored truck recovery. Water gameplay is still pending.
- Reuse supplied and existing models, meshes and textures. Keep source packages intact; create project-owned material adjustments when required.

## Performance and evidence

Scatter is authored in the Editor rather than by per-tree runtime scripts. Shared meshes/materials and static scenery are the baseline; distance detail and shadow budgets must be measured. Distant backdrop rocks need no colliders, tiny vegetation should not receive expensive shadow/collision work by default, and performance checks must include AI and loaded-truck physics.

Track the saved-scene inventory in `ForestPerformance.md`; distinguish that from measured frame rate. Inspect actual game captures after meaningful art changes and retain unfinished-work labels until verified.

## Visual perimeter — December 13

The user requires a dense visual border of trees and jungle/undergrowth. The first implementation combines bounded distant silhouettes outside the existing terrain, with matte reddish trunks, dark green crowns raised on redwoods, and low vegetation. Existing foreground assets remain. This is a first blockout pass; vary the silhouettes, improve terrain joins and forest-floor coverage in later art iterations. No distant per-tree collision/lights are added. The supplied camp asset was rejected and must not appear in the playable scene.

## Forest floor source � 2026-12-13

[Leafy Grass](https://polyhaven.com/a/leafy_grass) by Charlotte Baglioni, Poly Haven. [CC0 asset license](https://polyhaven.com/license), commercial use permitted without attribution. The [1K diffuse JPEG](https://dl.polyhaven.org/file/ph-assets/Textures/jpg/1k/leafy_grass/leafy_grass_diff_1k.jpg) is saved unchanged at `Assets/Art/Vegetation/LeafyGrass.jpg`. SHA-256 `CFA40BC9D9417D1852DB8753A8D5917F110C40101179F63543C382E39BC05E4A`. The ground shader tints the image in world space. The upright grass geometry and blade gradient are project-generated.
