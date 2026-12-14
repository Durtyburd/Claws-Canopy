# Stationary Rest during a wildlife night

Run `python Tools/Ecosystem/analyze_night.py Builds/WildlifePreview/WildlifeChecks/night.csv` from the project root. Add `--rest-seconds 30` to filter for spans lasting at least 30 seconds. The default includes all qualifying spans, longest first. A single sample has zero elapsed seconds.

The `stationary_rest` list groups consecutive living Rest samples at identical recorded XYZ. A change of position or activity, missing actor, gap over 1.5 seconds, death or counter reset ends the span. A span qualifies when at least one hunger value reaches 0.67 or thirst reaches 0.72. Compare `first_need` and the sample counts with the full span before attributing its duration to an unmet need. Position precision and sample frequency limit what can be inferred between observations. Walking stalls remain a separate measure.

## Test instrumentation plan

1. Append either or both optional columns to the positional CSV. Capture `movementMode` from the host branch that handled movement for the sampled actor. Supported values are Cover, Stalk, Watch, CrewPursuit, Ecology and Inactive. Keep the same span across mode changes and compare the mode counts.
2. Record `interrupts` as a per-actor cumulative nonnegative integer for the night. Keep the final count on dead samples. The analyzer subtracts the first observed value from the last within each span. A decrease flags incomplete counter data and starts a fresh span.
3. Compare prolonged Rest against mode counts and interrupt deltas. Review individual rows for changes in movement control. The data cannot establish the cause of any particular interrupt.

Recordings without optional columns report Unknown mode and a null interrupt delta. Recordings without XYZ return null for the entire Rest analysis. Use the existing result file to confirm expiry independently of CSV coverage.
