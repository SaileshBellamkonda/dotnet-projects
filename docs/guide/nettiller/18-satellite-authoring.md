# NetTiller — Satellite authoring

## 18. Satellite authoring guide

A **satellite** is the engine layer that a pack outside NetTiller adds to its own pack core, so that a Workflow worker
runs the pack's steps and workflows, or a Durable Task worker its activities and orchestrations. The pack core is a
library on `NetTiller.Core` that supplies its drivers, protocols and other features with
[feature verbs](02a-layering-and-feature-model.md#the-feature-model), and it has no engine in its closure. A satellite builds on the public facade of
`NetTiller.Workflow.Steps` or `NetTiller.DTFx.Activities` and needs no `InternalsVisibleTo` grant. A pack writes one
satellite for each engine that it supports. NetTiller's own Durable Task activities and orchestrations are described in
[NetTiller on DTFx](durable-task/activities.md), and how an activity or an orchestration is written in
[the DTFx authoring guide](../dtfx/authoring.md).

### 18.1 Projects and references

For a pack `<Pack>` with the core `NetTiller.<Pack>`, where `<Engine>` is `Workflow` or `DTFx`:

| Project | Holds | References |
|---|---|---|
| `NetTiller.<Pack>.<Engine>.Abstractions` | The step or activity interface, the request and result types, the name and version constants. | The NetTiller contracts of the engine (`NetTiller.<Engine>.Abstractions`) and the engine. |
| `NetTiller.<Pack>.<Engine>` (optional) | Workflow or orchestration classes only, and no verb. | Contracts and the engine, never an implementation. |
| `NetTiller.<Pack>.Workflow.Steps`, `NetTiller.<Pack>.DTFx.Activities` | The implementations and the one verb. | Only the list below. |

A step or activity layer references the pack core, the pack's own abstractions and workflow or orchestration project,
the facade project (`NetTiller.Workflow.Steps` or `NetTiller.DTFx.Activities`), `NetTiller.<Engine>.Abstractions`, the
engine (`Workflow` or `DTFx.Core`), `NetTiller.Core` and foundation projects. It references nothing else: no project of
the other engine, no piece of another pack, no profiles or template package and none of NetTiller's own workflows or
orchestrations.

- The abstractions and the workflow or orchestration project reach neither `NetTiller.Core`, the pack core, nor a step
  or activity layer, directly or through a chain of references.
- No step or activity layer reaches a protocol package, because the host selects the session protocol. The exception
  is a pack whose core is a protocol package `NetTiller.Protocol.<X>`: `NetTiller.Protocol.<X>.Workflow.Steps` and
  `NetTiller.Protocol.<X>.DTFx.Activities` reference `NetTiller.Protocol.<X>` and no other protocol package. Every other
  engine project of such a pack is held to the rule of the bullet above.
- The pack name that leads the step and activity names is letters and digits, so a core with a dotted name writes its
  segments together: the pack of `NetTiller.Management.State` is `ManagementState`.

Inside this repository `test/architecture` checks the reference list for the step and activity layers of packs under
`src/nettiller` (the compliance pack, `src/nettiller/Management/Compliance`, is one), the body and protocol rules above
(the standalone guarantee, `docs/dev/nettiller/architecture.md`) and the folders. A pack keeps its `Workflow` and `DTFx` folders below the folder of its core
(`src/nettiller/<Pack>/Workflow`, `src/nettiller/<Pack>/DTFx`), never below `src/nettiller/Workflow` or
`src/nettiller/DTFx`, which hold NetTiller's own layers only. A package in another repository is not checked; follow the
same list there.

### 18.2 The verb

A layer has one verb on the worker builder of its engine: `AddNetTiller<Pack>Steps(this IWorkflowWorkerBuilder builder,
string? serviceKey = null)`, or `AddNetTiller<Pack>Activities` on `IDurableTaskWorkerBuilder`. This is the verb of the
workflow satellite of the sample:

```csharp
public static IWorkflowWorkerBuilder AddNetTillerSampleSteps(this IWorkflowWorkerBuilder builder, string? serviceKey = null)
{
    ArgumentNullException.ThrowIfNull(builder);

    _ = builder.Services
        .AddNetTiller(configure: null, serviceKey: serviceKey)
        .RequireFeature(FeatureSeams.SESSION_PROTOCOL, SampleTransportFactory.TRANSPORT_NAME);

    return builder.AddContributedSteps<ISampleSteps>(
        SampleStepsNames.PACK, SampleStepsNames.OWNER, serviceKey, static context => new SampleSteps(context));
}
```

1. `AddNetTiller(configure: null, serviceKey: serviceKey)` registers the client of the credential domain, which the
   facade needs. Name the arguments: the overload that takes a configuration section name makes a `null` literal
   ambiguous. The call binds nothing.
2. `RequireFeature` states what the pack needs from the domain
   ([the start-up check](02a-layering-and-feature-model.md#severities-the-catalog-and-the-start-up-check)). The contribution helpers add **no start-up
   check of their own**: contributed steps and activities get neither the parser check nor the driver check that
   `AddNetTillerSteps` and `AddNetTillerActivities` make.
3. The contribution call registers the work.

### 18.3 The contribution helpers

| Helper | Facade project | Registers | One registration for each |
|---|---|---|---|
| `AddContributedSteps<TSteps>(pack, owner, serviceKey, create)` | `NetTiller.Workflow.Steps` | Each `[Step]` method of the interface `TSteps`. | Worker builder, pack, service key and interface. |
| `AddContributedWorkflows(pack, owner, params IReadOnlyList<Type>)` | `NetTiller.Workflow.Steps` | Concrete classes that derive `WorkflowDefinition` and carry their own `[Workflow]` attribute. | Worker builder and class. |
| `AddContributedActivities<TActivities>(pack, owner, serviceKey, create)` | `NetTiller.DTFx.Activities` | Each `[Activity]` method of the interface `TActivities`. | Service collection, pack, service key and interface. |
| `AddContributedOrchestrations(pack, owner, params IReadOnlyList<Type>)` | `NetTiller.DTFx.Activities` | Concrete classes that derive `TaskOrchestration` and carry their own `[Orchestration]` attribute. | Service collection and class. |

- `TSteps` and `TActivities` are interfaces that themselves declare at least one attributed method. `create` is a
  `Func<DeviceStepContext, TSteps>` or a `Func<DeviceActivityContext, TActivities>`. The implementation is registered
  as a transient service, under the service key when there is one, with `TryAdd`: a registration of the host wins.
- A context holds the `Client` of the domain, the `Runner`, the `Services` of the container and the `ServiceKey`. It
  belongs to one resolution, and its runner holds the options and secrets that were read then. Do not keep either
  beyond the instance that `create` returns.
- A step or activity of a keyed domain runs under `<serviceKey>/<name>`. Workflows and orchestrations are registered
  under their name alone and reach devices through the steps or activities of the domain that their requests name.
- A repeat of a registration does nothing, and a class that is named twice is registered once. Two Workflow worker
  builders (two worker keys) are two scopes; each takes its own registration.
- The step and activity helpers register the options, their validator and the telemetry with `TryAdd` and **bind
  nothing**. The host binds `services.AddOptions<NetTillerStepOptions>(key).BindConfiguration("<section>:Steps")`
  (`NetTillerActivityOptions` and `<section>:Activities` for Durable Task; without the name for the default domain).
  Until it does, the defaults apply, `AllowRequestConnectionOverride = false` among them: a request can reach only the
  configured host until the host sets it to `true`.

The registrations of a host of the sample step, whose `NetTiller` section names the device type `loopback`, a host
and a port:

```csharp
services.AddNetTiller("NetTiller").UseSampleProtocol().AddSampleDriver();
services.AddOptions<NetTillerStepOptions>().BindConfiguration("NetTiller:Steps");
services.AddWorkflowWorker(worker => worker.AddNetTillerSampleSteps());
```

### 18.4 Names, versions and the owner

The shape of a name, the reserved first segments, the version form, the accepted service keys and the rules of one
owner for each pack and one name for each operation are in
[names that packages contribute to the engine layers](02a-layering-and-feature-model.md#names-that-packages-contribute-to-the-engine-layers). For the
helpers:

- `pack` is the first segment of every name that the call registers.
- `owner` is a constant that names the package; do not read it from `typeof(T).Assembly`. A pack has **one owner for
  each service collection**, across kinds and engines, so all satellites of a pack pass the same one: the full assembly
  name of the pack core. Both sample satellites pass `GoldBull.NetTiller.Sample`, and a host that adds both is accepted
  only because they agree.
- A blank service key is refused here; it does not mean the default domain as it does for `AddNetTillerSteps`. Pass
  `null`.
- A step or activity whose derived operation is that of one of NetTiller's own is refused: `Command/Send` derives
  `command.send`, so a pack named `Command` cannot use that name.
- A changed behaviour ships as a new version beside the released one, which stays registered while instances that use
  it are in flight ([section 12.2](12a-catalogue-replay-and-push-flow.md#122-replay-safety)).

### 18.5 Ownership, the feature log and policies

A contribution is **not a feature**. `Contributions` keeps records of its own for the service collection: it adds no
service and **writes nothing to the feature log**, so contributed names are not in `FeatureCatalog` and the start-up
line does not count them. The catalog holds what the verbs of the pack on the builders of the core record (drivers,
protocols, templates, governance and so on, [the feature model](02a-layering-and-feature-model.md#the-feature-model)), and `RequireFeature` states a
requirement without recording a feature. Use one owner constant for those verbs and for the contributions, which take
the same grammar, so that a clash message and a catalog entry name the same package.

The calls that a body makes through `context.Client` are governed like any client call: the operation filters,
approval hooks, command policies, session write gates, connection guards and audit sinks of the host apply
([section 4.9](04f-approval-actor-and-write-gate.md#49-approval-hooks-and-command-policies)). A pack that brings a policy of its own registers it with the
governance verbs of its pack core. The policy that the facade itself applies is the connection-override policy of the
domain, in `ResolveTarget` ([section 11.6](11b-conventions-failures-and-options.md#116-request-override-policy)).

### 18.6 Writing a body

A body gets its target from the runner, validates its request before it touches the device, and does the device work
inside `RunAsync`. From the sample step:

```csharp
DeviceStepRunner runner = context.Runner;
DeviceTarget target = runner.ResolveTarget(request.Connection);
string text = request.Text;
if (string.IsNullOrWhiteSpace(text) || text.Length > MAX_TEXT_LENGTH || text.Any(char.IsControl))
{
    throw runner.CreateFailure(SampleStepConstants.STEP_ECHO_NAME, target, DeviceErrorCodes.UNSUPPORTED, INVALID_TEXT, deviceMayHaveChanged: false);
}

return await runner.RunAsync(
    SampleStepConstants.STEP_ECHO_NAME,
    target,
    async token =>
    {
        CommandResult answer = await context.Client.SendCommandAsync(target, $"echo {text}", cancellationToken: token).ConfigureAwait(false);
        (string? output, bool truncated) = runner.BoundOutput(answer.Output);
        return new EchoStepResultV1 { Text = output ?? string.Empty, Truncated = truncated };
    },
    new DeviceStepRunOptions { ChangesDevice = false },
    cancellationToken).ConfigureAwait(false);
```

| Member of `DeviceStepRunner` and `DeviceActivityRunner` | Does |
|---|---|
| `ResolveTarget(connection)` | The credential-free target: the configured one, or the override of the request where `AllowRequestConnectionOverride` allows it. |
| `RunAsync(name, target, body, options)` | Runs the body (below). The step runner also takes the engine's `CancellationToken`, as a required last argument; the activity runner has none, because the Durable Task worker passes an activity no token. |
| `CreateFailure(name, target, code, message, deviceMayHaveChanged, cause)` | A logged `[NT:Code]` failure. `code` is a value of the closed `DeviceErrorCodes` set; the message is scrubbed and bounded, and only the type name of `cause` is kept. |
| `Scrub(text)` | Removes the secrets of the credential domain. |
| `SafeMessage(message)` | Scrubbed text on one line, at most 1,024 characters, with `[NT:` rewritten to `[NT.`. |
| `BoundOutput(text)` | Scrubbed text cut to `MaxOutputLength`, and whether it was cut. |

`name` is the name as the attribute declares it, without the service key; `RunAsync` and `CreateFailure` accept only a
name that the registration contributed. For the work passed to `RunAsync`, the runner guarantees:

- **A deadline**: `Timeout` of the run options, otherwise `StepTimeout` or `ActivityTimeout` of the domain; positive and
  at most 24 hours. A body that ignores its token is no longer awaited once `NetTillerOptions.SessionCloseTimeout` has
  passed after the deadline. It is abandoned, not stopped, and may still hold its session.
- **Mapped failures**: an exception of the body becomes a `[NT:Code]` reason (`StepFailureException` or
  `DurableTaskFailureException`) with a scrubbed, bounded message and no inner exception. A failure of that type that
  the body throws itself passes through unchanged. In a step, a cancellation by the engine surfaces as an
  `OperationCanceledException`, so that the work is delivered again.
- **The state of the device**: `ChangesDevice` is required. When it is `true`, a failure carries
  `[NT:Rollback=Unknown]` unless it says that it left the device untouched. With `CommitRequested`, an elapsed deadline
  is `CommitOutcomeUnknown` and not `Timeout`.
- **Telemetry**: instruments, span and failure log under the operation that the name derives. `Sample/Echo` is
  `sample.echo`, in `step.nettiller.sample.echo.*` or `activity.nettiller.sample.echo.*`; the span carries no name or
  version attribute.

The satellite keeps the rest:

- Take the target from `ResolveTarget`; never construct or copy a `DeviceTarget`.
- Raise your own failures with `CreateFailure`, or with `NetTillerFailure.Create` and a message from
  `runner.SafeMessage(...)`.
- Pass device text through `BoundOutput`, `Scrub` or `SafeMessage` before you return or log it.
- Validate the request before a device is touched, and keep credentials out of requests and results, which are stored
  in the history.
- Make steps and activities safe to run more than once.
- Register only through the helpers.

In this repository `test/architecture` scans the step and activity layers of packs (found by their names, under
`src/nettiller` and `samples`) for ways around the runner. Each of these is a finding: `new StepFailureException(`,
`new DurableTaskFailureException(` and `new DeviceTarget(`, also target-typed; a `with` that copies a device target, or
whose operand type the syntax does not tell; a `NetTillerFailure.Create` whose message is not exactly one call of
`SafeMessage` on a receiver (a bare `SafeMessage(...)` is a finding); a member named `SafeMessage` declared by the
satellite; and a target-typed `new(...)` with arguments where the syntax does not tell the type (write `new T(...)`).

### 18.7 Refusals and clashes

A name, pack, owner or service key that breaks the policy is an `ArgumentException`; a clash is an
`InvalidOperationException`. A workflow or orchestration class that is abstract, does not derive the engine's base type
or has no attribute of its own is an `InvalidOperationException` too; a contract that is not an interface or declares no
attributed method, and an empty list of classes, are an `ArgumentException`. A call that the policy or a check of the
helpers refuses registers and records nothing, and all classes of an `AddContributedWorkflows` or
`AddContributedOrchestrations` call are checked before any is registered. An error that comes from the engine itself can
leave part of a call registered (last column).

| Kind | Clash with another contribution | Clash with a registration that did not go through the helpers | What an engine error part way leaves |
|---|---|---|---|
| Step | At the call; the message names both packages. | At whichever call comes second; the engine's message names the package and "a registration that named no package". | The steps registered before it stay on the builder, unrecorded. |
| Workflow | At the call; both packages. | Only when the worker is built, with a message that names no package: the engine records no owner of a workflow. | The classes before it stay registered. |
| Activity | At the call; both packages. | One made before the call, by the host or NetTiller: at the call, "another package or by the host" (a service key in the message is shown as at most 64 printable characters). One made later is left to the engine. | The activities registered before it stay, unrecorded. |
| Orchestration | At the call; both packages. | As for an activity. | The classes before it stay registered. |

Such a registration error aborts the start of the host; a corrected retry in the same process is not promised, because
what stayed registered clashes with itself.

NetTiller's own Durable Task verbs repeat safely too: `AddNetTillerActivities` registers its activities once for each
service collection and service key, and `AddNetTillerOrchestrations` once for each service collection. A service key
with `/` is an `ArgumentException`, and `ActivityTimeout` is at most 24 hours.

### 18.8 Limits

- The helpers are a guard rail and not a sandbox. A body can still call the client with a target that it built, throw
  a failure of its own, return text that it did not scrub, or register with the engine's own methods.
- Work that is registered with the engine's own methods, without the facade, has no NetTiller deadline, no `[NT:]`
  reason and no scrubbing. `NetTillerFailure` is public, so a reason can be formatted by hand, but the classification of
  exceptions, the scrubbing and the deadline are internal to the facade projects.
- `Ssh` and `Sftp` are not reserved pack names, although step names such as `Ssh/ExecuteCommand` and `Sftp/Upload`
  exist. The name policy accepts such a pack, and a clash of names is found as the table of
  [section 18.7](#187-refusals-and-clashes) describes. The names of the RESTCONF pack (`RestConf/Get` and the other
  five, as steps and as activities) are in the same position: `RestConf` is not a reserved pack name, and the test that
  guards the reserved names accepts these six names by their exact names. The names of the NETCONF pack (eight steps and
  eight activities) are in the same position.

### 18.9 Worked example

The first-party satellites of a protocol package follow the same layout. These ship:

| Pack | Core | Satellite projects | Verb |
|---|---|---|---|
| `RestConf` | `NetTiller.Protocol.RestConf` | `NetTiller.Protocol.RestConf.Workflow.Abstractions`, `NetTiller.Protocol.RestConf.Workflow.Steps` | `AddNetTillerRestConfSteps` ([steps](11a-registration-and-step-catalogue.md#112-step-catalogue)) |
| `RestConf` | `NetTiller.Protocol.RestConf` | `NetTiller.Protocol.RestConf.DTFx.Abstractions`, `NetTiller.Protocol.RestConf.DTFx.Activities` | `AddNetTillerRestConfActivities` ([activities](durable-task/activities.md#activity-catalogue)) |
| `NetConf` | `NetTiller.Protocol.NetConf` | `NetTiller.Protocol.NetConf.Workflow.Abstractions`, `NetTiller.Protocol.NetConf.Workflow.Steps` | `AddNetTillerNetConfSteps` ([steps](11a-registration-and-step-catalogue.md#112-step-catalogue)) |
| `NetConf` | `NetTiller.Protocol.NetConf` | `NetTiller.Protocol.NetConf.DTFx.Abstractions`, `NetTiller.Protocol.NetConf.DTFx.Activities` | `AddNetTillerNetConfActivities` ([activities](durable-task/activities.md#activity-catalogue)) |

Two things differ from the rules of [section 18.1](#181-projects-and-references). The pack name is `RestConf`, not the
`ProtocolRestConf` that joining the segments of `NetTiller.Protocol.RestConf` would give, and its owner is the pack core assembly `GoldBull.NetTiller.Protocol.RestConf`, as the owner rule of
[section 18.4](#184-names-versions-and-the-owner) says. The satellite layers live in `src/nettiller/Protocol/RestConf/Workflow` and `src/nettiller/Protocol/RestConf/DTFx`,
below the folder of their core, and the step layer is the one that references the protocol package, which the exception
of section 18.1 allows. The NETCONF pack follows the same two rules in `src/nettiller/Protocol/NetConf`. Its orchestrations
are in `NetTiller.Protocol.NetConf.DTFx`, which references the activity contracts and not the protocol package
([NETCONF orchestration](durable-task/orchestrations.md#orchestrations)).

A NETCONF transaction is one step: a lock does not outlive the session that holds it, so a pack that works over a session must
not split lock, edit, commit and unlock over several steps.

Samples:

| Sample | Shows |
|---|---|
| `samples/NetTiller/ThirdPartyExtension` | The pack core ([the sample](02c-third-party-package-and-standalone-guarantee.md#a-third-party-package-the-sample)). |
| `samples/NetTiller/Workflow/ThirdPartyExtension` (`Abstractions`, `Steps`) | The `Sample/Echo` version `V1` step contract and `AddNetTillerSampleSteps`. |
| `samples/NetTiller/DTFx/ThirdPartyExtension` (`Abstractions`, `Activities`) | The `Sample/Echo` version `V1` activity contract and `AddNetTillerSampleActivities`. |

Both satellites use the pack `Sample` and the owner `GoldBull.NetTiller.Sample`, require the sample transport, and
build their body from `ResolveTarget`, `CreateFailure`, `RunAsync` (`ChangesDevice = false`) and `BoundOutput`.
Neither contributes a workflow or an orchestration. Their tests are under `test/nettiller/Samples`
(`FacadeSufficiencyTests`, `ContributedNamePolicyTests`). A package that registers work with an engine of its own,
without these facades, calls `Contributions.TryRegister` directly, as `AcmeContributionTests` does with the public
surface of `NetTiller.Core`.
