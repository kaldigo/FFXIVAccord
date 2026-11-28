# External automation requests

Accord remains the only owner of engine choice, saved automation intent, targeting and rotation permissions. External plugins can request automation on or off through the currently selected engine. They cannot select another engine or apply their own engine configuration while Accord is controlling it.

## Behaviour

- A request through the selected engine goes through Accord's existing on/off path. It does not directly start that engine. Existing PvP, noncombat-job, emergency-backup, settings verification, cast/queue and ownership gates still apply.
- A request through the other engine is acknowledged as ignored. It neither changes Accord's selected engine nor enables that engine. The existing ownership coordinator keeps the peer blocked.
- Repeated requests with the same engine/source/state do not save config or restart coordination. A user who switches automation off is not overridden by the caller's repeated on heartbeat. The caller must send off followed by on to express a new start.
- Engine selection/fallback remains exclusively Accord's existing user/availability decision. Requests never write AutomaticEngine or change selection.
- Valid legacy Wrath job/combo/rotation-setting writes are acknowledged without being applied while this endpoint is available. This prevents callers' automatic setup from replacing Accord's configured permissions and avoids setup retry loops. Lease validation and blacklist checks remain in place.
- With no Accord endpoint, adapters fall through to their original upstream IPC paths. Existing saved ownership recovery requirements after unloading a managed Accord installation are unchanged; this is not a bypass of the engine's ownership gate.

## Supported existing integrations

Wrath: SetAutoRotationState forwards the registering plugin's internal name after validating its lease. Readiness/state queries reflect whether Accord selected Wrath. Thus AutoDuty's All mode can probe engines without treating the blocked Wrath peer as ready; the query never changes Accord's engine choice. Settings setup remains Accord-owned.

RSR: ChangeOperatingMode, ChangeOperatingModeWithOverrides, AutodutyChangeOperatingMode and AutodutyChangeOperatingModeWithOverrides forward an on/off request. Off and TargetOnly request automatic execution off; Auto, Manual (manual target selection), AutoDuty, Henched and PvP request it on. Targeting/mode overrides are not imported: Accord's policies still apply. The private Accord ownership API starts/stops RSR directly, so these public IPC adapters do not recurse.

BOCCHI 4.3.0.0 uses Wrath's leased state setter or RSR's Henched/Off mode IPC. AutoDuty 0.0.0.400 uses the leased Wrath state setter and RSR's AutoDuty-with-overrides/Off-with-overrides IPC. Both routes are covered. Configure BOCCHI's backend to match Accord's selected engine; selecting a backend in BOCCHI does not select it in Accord. Movement/preset control remains with BOCCHI/AutoDuty and BossMod.

RSR's existing public mode IPC does not identify its caller. Its adapters therefore share the stable source name `RSR IPC`, including both AutoDuty start and stop endpoints. This prevents mismatched mode endpoints from being mistaken for separate on/off streams. For independently identified callers use the direct API below. This implementation does not intercept arbitrary chat commands, native UI clicks or unrelated IPC endpoints.

## Additive API

`Accord.ExternalAutomation.v1` is a `string -> string` JSON function. `Engine` identifies the engine through which a request arrived; it does not request selection.

```json
{"Command":"set","Engine":"Wrath","Source":"ExamplePlugin","Enabled":true}
```

Commands: `status`, `set`, `forget`. Engine is exactly `Wrath` or `Rsr`. Set requires a boolean Enabled and a nonblank Source of at most 128 characters. Forget clears that source's duplicate tracking without changing the automation preference. State tracking is bounded to 64 sources and resets when the selected engine changes.

Normal response fields: Success, Version (1), SelectedEngine, Accepted, Enabled (saved intent), Changed. Accepted is false for an inactive engine. Enabled is not a claim that the runner can execute immediately. Errors return Success=false and Error. Status reads require the framework thread; mutating worker-thread requests queue onto it and return Queued=true, which acknowledges delivery rather than execution.

Adapters never fall through into native independent execution when a present controller rejects or fails a request. Neither request adapter performs caller stack inspection or file writes. Accord records source, requested state, selected engine, acceptance and preference changes in Automation.ExternalRequest diagnostics.

## Validation and rollout

The client endpoint and transport run together in a fake IPC/framework harness, including the production Wrath state/readiness setters and settings guard. RSR tests execute the production mode-entry methods and transport. Tests cover inactive-engine requests, peer stops, manual overrides versus heartbeats, fresh edges, invalid input/leases, failed saves, off-thread dispatch, controller failure and standalone fallback. Existing paired engine/client checks remain required.

Install the matching Accord, Wrath and RSR adapters together for complete coverage; an older engine cannot forward its existing endpoints. In-game BOCCHI FATE/CE enable/disable and AutoDuty start/stop acceptance remains to be tested. No changes to their source or to BossMod are needed.
