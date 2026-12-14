# Cargo root center check

Run `python -B Tools/Art/FootTrial/RootCenter.py` from the project root. The script uses the Python standard library and writes no files. To compare the original loaded records when the closed pair folders are available, run

```powershell
python -B Tools/Art/FootTrial/RootCenter.py --raptor "$env:TEMP/driver-pair-a3b9e757d2f44359bfcf94938fc360e8" --trex "$env:TEMP/driver-pair-35e40f680823497d89f81a7ee6806b07"
```

| Species | Serialized capsule center in cargo root coordinates (m) | Predicted length (m) | Loaded guest minus host length (m) | Observed minus predicted (mm) |
|---|---|---:|---:|---:|
| Raptor | (−0.090014, 0.813090, 0.503174) | 0.960418 | 0.955453 | −4.965 |
| TRex | (−0.310691, 3.337707, 0.269613) | 3.362962 | 3.360719 | −2.243 |

The script follows the nested model from Root_M through its parents, applying local scale, quaternion rotation and translation with prefab overrides. It stops before applying the cargo root transform. The optional comparison checks species, body, receipt, revision, truck and secured state. The loaded phase pairs are independent samples.

## Which center to compare

In both prefabs 14 hull shapes have their own limb rigidbodies. Root_M's capsule is the only corpse shape on the root body. After the controller is disabled and PrototypeCorpseHull.Activate enables the hull and resets mass properties, the geometric prediction for root-local COM is the current capsule center transformed into root coordinates. At unit root scale compare `body.centerOfMass` with `body.transform.InverseTransformPoint(cap.transform.TransformPoint(cap.center))`. Check that `cap.attachedRigidbody == body`. Root_M animation can change that center before death. Independent limb movement and the copied Skin bones do not contribute to the root mass. A reset at one pose does not establish that a later guest link update recomputed COM.

If guest local COM were zero and both roots agreed, the expected guest minus host vector would be the negative host-rotated local center. The small observed vector was (+0.909999, +0.279984, +0.080000) m. The lengths are compatible with this hypothesis. The 0.01 m position grid alone allows up to 8.66 mm of 3D rounding error under nearest-grid rounding. This is not a measured error bound for a moving tow.

The parser targets these two current text-prefab layouts. It cannot evaluate runtime animation, collider registration, kinematic COM updates, render timing or interpolation. The original records lack synchronized root poses and local centers. Compare those alongside the actual capsule center at activation, first remote follow and bed or tow observation. Check rendered vertices separately because CarcassSkin.BindFall uses world COM as its initial root weighting site.
