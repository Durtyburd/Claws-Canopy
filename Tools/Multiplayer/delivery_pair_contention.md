# Delivery switch contention

Run from the project root against a Windows graphical development preview with port 17985 free. This mode cannot be combined with `--base` or `--legacy`.

```powershell
python -B Tools/Multiplayer/delivery_pair.py --build "<preview directory>" --contention
python -B Tools/Multiplayer/delivery_pair.py --verify "<printed delivery-contention-UUID directory>" --contention
python -B Tools/Multiplayer/delivery_pair_contention_test.py
```

One invocation makes one attempt. A host and two separate guest owners use CampaignLoopback and three pinned empty temporary save roots. The host removes unrelated wildlife during deployment and suspends one staged live Raptor until guest A selects its contract. It restores the actor before lethal damage. Both guests settle off the pad and face the console. A common file signal releases the two independent coroutines. Each invokes the normal field input and action commands through PodInput and PodAction. This exercises ownership and server handling. Physical key edges, focus and visible HUD text remain outside this test.

The trace pairs each local outbound Use and action with its host arrival by actor ID, component, generation and direction. The host checks the authenticated ready owner on the spawned identity. Mirror diagnostics do not expose a per-message sender connection. Normal command authority remains enabled. Both rays must hit the button first within four metres. The verifier compares the two measured eye positions and hit distances for each owner within 5 cm. The host checks grounded state and cooldown independently for each command.

The host records state before each dispatch. Before the second handler, the first action must already have paid one matching receipt, removed the body from both host registries and produced the singular success notice. Exactly one destroy broadcast must reach all three observers, with one receipt of that message per remote. Both clients and the host must converge on one launch stamp, contract and balances, the winner's success and the other owner's busy notice, then clearance. Only the host reads the private ledger. Host and guest timestamps are separate clock domains.

* Exit 0 requires equal host frame and network time for the two dispatches.
* Exit 2 on a valid completed trial means split host frame or time, explicitly inconclusive for same-frame contention.
* Exit 1 covers fixture, isolation or accounting failures, including incorrect outcomes on split arrivals.

Order is reported for the observed attempt only. No packet scheduling, transport interception or automatic retry is used. Synthetic tests cover both orders and split timing. They cannot establish a live order or prove same-frame arrival.

Every process writes its clear marker after checking both notices have expired. Each reads all three markers before acknowledging with `clearConsumed`. Guests wait for all three acknowledgements before stopping. The host checks the active night and listen server across departures. The original split control c6151b59 remains replayable by exact manifest digest as inconclusive only. The subsequent bcba303d trial had a single payout in frame 2329 but failed during departure before this barrier existed. It is not a passing trial.

## Closed preview evidence

Offline replay of `delivery-contention-4bc6283629534508bb71c2c531b22c28` passed. Guest B (player 4) arrived before A (player 5) in host frame 2588 at network time 13.132277997 s. Before A's handler, Raptor 21 was already absent and the host ledger held one receipt. Cash rose from $100 to $212 and quota credit from 0 to 112 ($90 plus $22 contract bonus). All three peers observed “Launched 1 specimen” for B and “Launch in progress” for A, then both notices cleared. One destroy broadcast reached three observers. Each guest recorded one destroy. All three acknowledged clearance and completed slotless cleanup. This proves only the observed B-first order on loopback.

Run `9a1e66fa` failed despite all three clearance acknowledgements. B exited without a final report and the launcher aborted the other peers. B's log recorded a native Unity allocator overflow and crash dump before local player startup. The crash report log matches the first 46,272 bytes of B's log. The dump predates B's later command and does not establish the cause of the exit. The passing repeat leaves that failure unresolved.
