# Creature scale standard

Use one Unity unit as one metre. The crew's authored height is 1.8 m. The user explicitly chose a roughly human-height movie-style raptor; its 3 m overall-length target and approximately 1.7 m standing reference preserve that role. Animated posture changes visible head height.

Profiles live in `Assets/Data/Creatures/ScaleProfiles`; `CreatureScaleProfile` stores height, overall body length and wingspan separately. Builders fit uniformly, keeping model proportions. Height is not substituted for nose-to-tail length. Existing authored profiles are preserved when defaults are ensured.

| Profile | Authored target | Basis |
|---|---:|---|
| Human | 1.8 m height | Fixed game reference |
| Raptor | 3 m length, roughly human height | User-confirmed movie-style role |
| Iguanodon | 10 m length | Representative reference from [Natural History Museum](https://www.nhm.ac.uk/discover/the-discovery-of-iguanodon.html) |
| Parasaurolophus | 9 m length | [Natural History Museum](https://www.nhm.ac.uk/discover/dino-directory/parasaurolophus.html?pubDate=20250613) |
| Tyrannosaurus rex | 12 m length | [Natural History Museum](https://www.nhm.ac.uk/discover/dino-directory/tyrannosaurus.html) |
| Stegosaurus | 9 m length | Large-individual target; [NHM records specimens reaching this length](https://www.nhm.ac.uk/discover/stegosaurus-interview-dinosaur-expert.html) |
| Pachycephalosaurus | 3 m length | Representative target from [Natural History Museum](https://www.nhm.ac.uk/discover/dino-directory/pachycephalosaurus.html) |
| Pteranodon | 6 m wingspan | [American Museum of Natural History](https://www.amnh.org/explore/news-blogs/pteranodon-longiceps) |
| Compsognathus | 1 m length | Small-mob design target within the known size range; [MNHN describes the larger specimen reaching 1.5 m](https://www.mnhn.fr/fr/compsognathus). No supplied model yet. |

These are consistent game reference targets, not a claim that every specimen had identical dimensions. The stylized raptor is deliberately a design exception. Physics simulation mass remains separately tuned for gameplay; visual size alone does not establish realistic mass or complete hauling balance.

## Application and verification

- Player and active raptor/iguanodon builders read the same profiles. The live hit capsules, authored ragdoll setup and placement checks are rebuilt with their model dimensions.
- Carcasses retain their scale profile so large tow spacing uses body length rather than a fixed five-metre offset. Large towing still needs dedicated acceptance beyond small-cargo route checks.
- `CreatureScalePreview` creates disposable, uniformly fitted art comparisons against the same 1.8 m human. Flight poses are sampled for extended wings rather than scaling a folded-wing body to a full wingspan.
- Comparison images and measured dimensions go to `Docs/ArtPreviews/CreatureScaleReport.md`. Previewed legacy/static art does not mean that species has been integrated into the playable forest. Missing Compy art stays explicitly pending.
- After size changes, regenerate actor prefabs and hunt points, run pose/physics/recovery checks and the loaded route, rebuild the Windows player, and run its packaged model check. Preserve source GLBs and imported prefabs.

The next authoring layer is per-species attack reach, senses, navigation envelopes and content integration. Do not infer that those are finished from a scaled art preview.
