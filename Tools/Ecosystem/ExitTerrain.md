# Driver exits on the saved logging forest

These are offline probe selections for a future live check of PrototypeTruck.TryDriverExit. No truck was driven or unloaded. **Y in the table is the supporting surface at the truck center.** Stage the actual wheel and hull envelope above it and measure the settled pose before scoring. Use Unity world metres, X east and Z north. Yaw 0° faces north, 90° east and 270° west.

## Minimum matrix

| Probe | Truck X, Z | Floor Y | Yaw | Nominal side X, Z | Expected first surface Y | Prediction at nominal pose |
|---|---|---:|---:|---|---:|---|
| Ridge uphill | 20, 144 | 1.64152 | 90° | 21, 147.4 | 1.84324 | Clear road, feet 1.94324 |
| Ridge downhill | 20, 144 | 1.64152 | 270° | 19, 140.6 | 1.44063 | Clear road, feet 1.54063 |
| Bank downhill | −23.6, 65.4 | −1.24071 | 0° | −27, 66.4 | −1.48581 | Submerged sloping bank, feet −1.38581 if settled within ray range |
| Bank across grade | −26, 67.4 | −1.89376 | 270° | −27, 64 | −0.54716 | Uphill bank likely above ray origin, expect refusal |
| East bridge center | 65, 70 | 0.14520 | 0° | 61.6, 71 | 0.14520 | Clear deck, feet 0.24520 |
| East bridge inside rail | 62.40, 70 | 0.14520 | 0° | 59.00, 71 | 0.14520 | Deck ray, standing capsule intersects rail |
| East bridge on rail | 62.06, 70 | 0.14520 | 0° | 58.66, 71 | 1.25520 | Rail top may qualify, feet 1.35520 if accepted |

Run the bridge trio first. It separates a clear floor, a blocked landing and a narrow upper surface with the same truck heading. A true result on the rail or underwater records current behavior only. Neither establishes a safe landing policy.

## What the live check must measure

The saved Exit transform (fileID 1790404414) is local (−3.4, 0.4, 1). In Assets/Scripts/Vehicles/PrototypeTruck.cs the current normal exit uses the horizontal projection of the actual forward vector. It rejects a projected squared magnitude below 0.01. For normalized horizontal forward (fx, fz) the side offset is (fx − 3.4 fz, fz + 3.4 fx). Roll and anchor Y do not directly set the sample point. Pitch and roll still change the lowest point of the chassis. Recompute from the measured pose if the truck slides or turns.

1. Record settled root, rotation, velocity, projected forward, actual exit offset and lowest bounds.min.y of enabled active nontrigger colliders attached to the truck body. Call that minimum B. Report initial overlap, continuing slide or displaced setup separately. A 1° yaw change can move the side point about 6 cm.
2. Repeat the current first-hit ray from B + 1.25 down 2.5 m at the side XZ with the saved all-layer ground mask and triggers ignored. Record collider path, point, normal Y, attached body and controller status. A usable floor must lie within B ± 1.25, have normal Y at least 0.707107 and be static without a CharacterController. An obstructing first hit can hide a usable floor below.
3. Record the returned bool independently of the out position. At floor + 0.10 m the upright capsule has radius 0.30 m and sphere centers 0.30 and 1.50 m above the proposed feet. Enumerate overlaps including the truck. A failed capsule check can still leave a populated out position. Compare with the ordinary living driver's LeaveTruck result and subsequent support. Keep forced exit and the old raw-anchor capsule out of the normal-exit verdict.

## Geometry and uncertainty

- **Ridge.** The enabled Dirt route - North loop crossroad collider references Road_4.asset under Assets/Art/ForestEnvironment/RoadMeshes. Indexed triangle interpolation gives 11.39–11.42° at the center and 11.21–11.40° across the two landings. The underlying NorthTerrain heights are 1.38645, 1.58624 and 1.18666 m respectively. A terrain hit instead of the higher road needs investigation. Both landings lie within the full-height strip. The closest surveyed ridge tree pivots are over 8 m from the exits. This is a pivot screen, not a clearance guarantee.
- **Bank.** Wait for PrototypeDeliveryBay.Awake to create South sloping riverbank. Values use the saved SouthTerrain edge at Z 62, Y −0.05 and ForestRiverBanks.BuildSide's 1 m X subdivisions, variable shoreline and exact triangle split. The submerged landing is about 21.6° and the uphill landing about 19.3°. The uphill landing rises 1.34660 m from center. B must reach at least −1.79716 m for that ray to start high enough. A lower B can cause a miss even on a gentle face. Water Y −0.62 has no solid surface. Do not infer drowning, a dry exit, or absent support from a ray miss. The nearest surveyed rock pivots are near (−29, 60) and (−23, 60). Inspect actual contacts and drift on the bank before comparing outcomes.
- **Bridge.** Road_7.asset is flat across the three side samples. The saved East bridge box top is 0.13 m, below the mesh. The two enabled Timber trestle rail boxes are centered at X 58.66 and 71.34, span Z 59.65–80.35 and are 0.31 m wide by 1.12 m high. West rail X spans 58.505–58.815. The inside-rail probe leaves 0.185 m to its inner face, less than the 0.30 m standing radius. At rail center the flat top is 1.11 m above deck. With B near deck the ray starts 0.14 m above that top. The current method has no minimum support width check. Verify that the returned feet stay supported after controller enablement and several physics ticks. Record any slide toward the river separately.
