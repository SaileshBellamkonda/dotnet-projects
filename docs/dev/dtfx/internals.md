# DTFx — internals

## Samples and tests

Samples are runnable demos and are not packaged. No project under `src/` may depend on one (an architecture test
enforces it).

| Path | What it is |
|---|---|
| `samples/Web/DTFx/Backend` | The Durable Task server: the storage API of a task hub over gRPC, from in-memory EF Core storage. |
| `samples/Web/DTFx/Frontend` | The LLL REST API and browser UI over the backend's task hub. |
| `samples/Web/NetTillerDTFxWorker` | A worker that hosts the NetTiller activities and orchestrations; the Durable Task counterpart of `samples/Web/NetTillerWorker`. |
| `test/samples/DTFx/Agents/{General,Test}` | The sample agents, as test projects: the cleanup orchestration, and keyed and retrying activity clients with the data and HTTP libraries. |

| Test project (folder) | Covers |
|---|---|
| `DTFx.Core.Tests` (`test/dtfx/Core`) | The activity runner (argument and date binding, generic methods, return types), the compatibility checks and the tracing tags; hermetic. |
| `DTFx.Activities.{Data,Http,Mail,Ssh}.Tests` (`test/dtfx/Activities/*`) | The four libraries, including their wire-format golden files. |
| `DTFx.Testing` (`test/dtfx/Testing`) | A shared library, not a test project: the `WireGolden` check and the activity doubles (`RecordingWorkerBuilder`, `CapturingLogger`, `TestMeterFactory`, `MeasurementCollector`). |
| `ServiceNow.DTFx.Tests` (`test/servicenow/DTFx`) | Contracts, planning, orchestrations with a replay harness, activities; one project for both `src` projects. |
| `NetTiller.DTFx.Tests`, `NetTiller.DTFx.Activities.Tests` (`test/nettiller/DTFx`) | The orchestrations with a replay harness, the planners, the contracts, the source gates, and the activities. |
| `NetTiller.Integration.DTFx.Tests` (`test/nettiller/Integration/DTFx`) | The integration tier on an in-process server and worker; traits `Docker`, `ContainerLab`, `Slow`, `Perf`. See [Docker-backed test tiers](../development-process.md#docker-backed-test-tiers). |

## The isolation rule

The Durable Task and Workflow project families never reference each other. The rule and the tests that hold it are in
[The two engines stay apart](../architecture.md#the-two-engines-stay-apart).

### 1. `DurableTask.Core` stays at the version the LLL packages require

`DTFx.Core` runs activities through `InternalMethodTaskActivity`, which subclasses the LLL `MethodTaskActivity` and
reaches its private converter field and its private `PrepareParameters` method by reflection. That is only safe on the
LLL release it was written against (`1.6.1`, which brings `DurableTask.Core` `3.7.0`). Do not raise `DurableTask.Core`
independently: the comment beside the LLL version in `Directory.Packages.props` says never to pin it to 3.8 or later
next to LLL 1.6.1, and the file deliberately has no `PackageVersion` for it. With
`CentralPackageTransitivePinningEnabled` one added entry would pin it solution-wide, so that absence is the only guard
on the `DurableTask.Core` version itself.
What the code checks is the LLL side: `AddAnnotatedActivitiesFromInterface` calls
`InternalMethodTaskActivity.EnsureCompatible()` first, and if the LLL binder no longer has the shape the class expects
(the private field, the private method, or its date and generic-argument binding), worker start-up fails with an error
that names what is missing. That catches an LLL upgrade, and `InternalMethodTaskActivityCompatibilityTests` covers each
check; it does not read the `DurableTask.Core` version. Raise the LLL version only together with a review of that
class.

### 5. The projects are not AOT compatible

The root `Directory.Build.props` forces `IsAotCompatible` to `false` for every project with a `DTFx` name segment
([architecture](../architecture.md#package-weight-budget)); `DTFx.Core` and the ServiceNow and
NetTiller DTFx project files repeat it. The reasons stated there: Castle DynamicProxy builds the activity and retry
clients at run time, the activity runner resolves methods reflectively and the LLL worker is patched through private
reflection, the Newtonsoft-based typeless converter runs through most of the product, and `DurableTask.Core` is not
trim-annotated. The native-AOT smoke host of NetTiller is kept from reaching any of it by `NetTillerAotSmokeRuleTests`.

### 7. Distributed-tracing correlation of the engine stays off

`DurableTask.Core` has a global correlation setting, `CorrelationSettings.Current.EnableDistributedTracing`. The LLL hosting
package pinned here (`1.6.1`) is not validated with it switched on, so it stays at its default and no code of the DTFx
projects, of the Durable Task layers of the products or of the samples names it. `DTFxTracingScanTests` fails on any mention
of the setting or of its settings type in code under `src/dtfx`, `src/nettiller/DTFx`, `src/servicenow/DTFx` and `samples`.
The NetTiller activities record their own spans and instruments (see the telemetry section of
[`nettiller/durable-task/governance-and-telemetry.md`](../../guide/nettiller/durable-task/governance-and-telemetry.md#telemetry)); that is how they are observed, not through the engine's correlation.

## 9. Testing

| Layer | What to use | Examples |
|---|---|---|
| Activity logic | Hermetic unit tests with fakes; run the registered activity through its JSON entry point, as the worker does | `DTFx.Core.Tests` (`ActivityRunner`), `DTFx.Activities.{Data,Http,Mail}.Tests` (`RecordingWorkerBuilder` records the registrations so the test can run the registered factories) |
| Wire format | `WireGolden` from `test/dtfx/Testing` | `AssertMatches(value, "Name")` compares the typeless JSON with `Goldens/Name.json`; `ReadGolden<T>("Name")` reads a stored entry back and checks it round-trips. Set `DTFX_GOLDEN_RECORD_DIR` to the source `Goldens` folder to record a file on purpose; the test then ends as skipped, so run it again without the variable. A project copies `Goldens\**` to the output directory. |
| DTO shape | Round-trip and shape tests | `DeviceDtoSerializationTests`, `OrchestrationDtoSerializationTests` |
| Orchestration | A harness on the real in-process engine (LLL EF Core in-memory storage and worker) with fake activities and the replay check | `NetTillerOrchestrationHarness`, `TicketDedupOrchestrationHarness`; timers and retries run in real time, so inputs expose milliseconds |
| Source rules | A gate that scans the sources with comments stripped | The two `SourceHygieneTests`; each gate checks that its own patterns match their samples, so an empty scan cannot pass |
| Whole stack | A server, a worker and a client in one process | `DtfxHost` (`NetTiller.Integration.DTFx.Tests`) over gRPC and EF Core; `DurableTaskTestHost` in the sample-agent tests |

`DTFx.Testing` is a plain library, not a test project; a test project that wants goldens references it. For the
integration hosts, raise the lock timeouts as constraint 3 describes.
