# Loaded cargo pivot review

Run `python -B Tools/Art/FootTrial/TowPivot.py` from the project root with the original driver-pair folders in TEMP. This reads the closed v2 records through driver_pair_pose.compare and prints the sidecar hashes. Distances below are world-space millimetres. Both trucks were parked. The large tow was moving and the small bed load was frozen.

## 61e5fa20 T. rex

The **672.133 mm render-phase maximum** was Head_M, zero-based articulated index 10, guest pair 0 frame 1414 against host pair 10 frame 3786. The host sample was 9.601 ms later on the measured timeline. These are nearest recorded rows, not simultaneous clocks. The fixed-phase maximum was a separate Head_M observation of 759.875 mm at guest pair 2 frame 1441 and host pair 12 frame 3819.

| Same render-phase rows at the peak | Distance | XYZ difference |
|---|---:|---|
| Source transform, guest minus host | 944.582 | −82.011, +446.045, −828.586 |
| Render pivot, guest minus host | 672.133 | −47.831, +448.532, −498.291 |
| Host render minus source | 336.552 | +82.028, −190.826, +264.809 |
| Guest render minus source | 634.920 | +116.209, −188.339, +595.103 |

The Rigidbody head positions differed by 948.661 mm. Root positions differed by 39.362 mm and RecoveryCenter by 23.180 mm. Adding the guest render offset and subtracting the host offset from the source difference accounts for the render difference, principally reducing the Z discrepancy by 330.294 mm. The large gap was already present on the source transforms.

### Timing sensitivity

The guest timeline read 14.780947 s. Its 37.442 ms buffer and 100 ms moving interval put bone playback at 14.718389 s. The newest bone stamp was 14.689675 s. SampleRemote held that last pose, 91.272 ms behind timeline. The same guest head against host pair 8 frame 3758, 3.126 ms after that stamp, differs by 34.584 mm source and 86.381 mm render. The host within-peer offset there was 560.393 mm. The root gap rises to 119.433 mm because the root and articulated stream use different timing.

| Host selection across 25 guest render rows | Head source median / peak | Head render median / peak |
|---|---:|---:|
| Nearest measured timeline | 197.483 / 944.582 | 100.369 / 672.133 |
| Nominal root timeline | 181.831 / 669.498 | 103.563 / 541.186 |
| Bone playback bounded to available stamps | 110.030 / 266.754 | 120.845 / 325.666 |

Seven guest rows held the newest sample. The bone-time comparison reduces the peak but increases the render median. Its remaining peak is guest pair 5 against host pair 13, and its largest absolute sampling skew is 27.730 ms. This comparison changes which recorded host pose is selected. It cannot reconstruct an exact synchronized pose or demonstrate a timing correction.

### Limits and stationary comparison

CarcassSkin.Follow retains copied link translations and limits local rotation relative to the captured pose. A head pivot displacement can accumulate from upstream rotations and translations. Rotating a head around its own pivot alone cannot translate that pivot. These traces lack per-link rotation, rest and clamp output needed to separate those effects. They contain no vertex or silhouette evidence.

In 909f23bc the Raptor's peak was Tail5_M at 8.327 mm across all 26 measured render comparisons. Its source gap was 7.915 mm despite 96.923 and 98.106 mm host and guest source-to-render offsets. Head_M had a 5.419 mm source gap and 7.164 mm rendered gap with 38.166 and 36.023 mm within-peer offsets. Changing timing did not change those stationary gaps. This is a different species and transport mode, so it cannot isolate the effect of motion by itself.
