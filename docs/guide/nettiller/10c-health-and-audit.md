# NetTiller — Telemetry and logging: health checks and audit events

### 10.6 Health checks

The health feature has two parts, and neither needs ASP.NET Core or a generic host. `NetTillerHealth` of
`NetTiller.Core` keeps the counters, and `GetSnapshot` returns a bounded picture of what NetTiller has done in this
process. The `IHealthCheck` implementations that grade the same counters (and those of the session pool and the device
slots) for liveness and readiness probes, their options and their verbs are in the package `NetTiller.Health` (namespace
`GoldBull.NetTiller.Health`), which a host that wants the checks references. The package references `NetTiller.Core` and
the health check abstractions package only, which holds `IHealthCheck` and `HealthCheckRegistration` but not the
`HealthCheckService` or its builder, so it cannot add itself to a host's health check service: you add the
registrations.

```csharp
// using GoldBull.NetTiller.Health;   (package NetTiller.Health)
services.AddNetTiller("NetTiller").UseSshProtocol("NetTiller:Ssh").ConfigureObservability(observability => observability.AddHealthChecks());
services.AddNetTiller("NetTiller:Lab", serviceKey: "lab").UseSshProtocol("NetTiller:Lab:Ssh").ConfigureObservability(observability => observability.AddHealthChecks());

// IHealthChecksBuilder: Microsoft.Extensions.DependencyInjection; HealthCheckRegistration: Microsoft.Extensions.Diagnostics.HealthChecks
IHealthChecksBuilder checks = services.AddHealthChecks();
foreach (HealthCheckRegistration registration in NetTillerHealthChecks.CreateRegistrations([null, "lab"]))
{
    checks.Add(registration);
}

// ASP.NET Core (HealthCheckOptions: Microsoft.AspNetCore.Diagnostics.HealthChecks): liveness runs the tagged engine
// check only, readiness runs the rest.
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains(NetTillerHealthChecks.LIVE_TAG),
});
app.MapHealthChecks("/health/ready", new HealthCheckOptions
{
    Predicate = registration => registration.Tags.Contains(NetTillerHealthChecks.READY_TAG),
});
```

- `AddHealthChecks(Action<NetTillerHealthOptions>? configure = null)` on `IObservabilityBuilder` (reached with
  `ConfigureObservability`) registers the options validator, the four
  checks of the process and the check of the builder's credential domain. It is opt-in (no health check is a default group:
  `AddNetTiller` and `RemoveDefaults()` register and list none of the five), records itself in the feature log
  for the credential domain (seam `health-check`, owner `GoldBull.NetTiller.Health`), and is idempotent: a second call adds no copy
  of a check (the callback runs on every call). `RemoveHealthChecks()` takes the checks of the domain away again, and the
  checks of the process when no other domain holds them. Neither adds anything to a `HealthCheckService`.
  `AddFeatureHealthCheck<T>(owner, name, failureStatus, tags)` on the same scope adds a check of a package, and
  `FeatureHealthChecks.CreateRegistrations(services)` returns the registrations of the checks added that way, to be added to
  the health check service like the engine ones ([section 2](02a-layering-and-feature-model.md#severities-the-catalog-and-the-start-up-check)).
- `NetTillerHealthChecks.CreateRegistrations(credentialDomains, failureStatus)` returns the registrations to add: the
  four process checks and one check per distinct domain. `credentialDomains` holds the service key of each
  `AddNetTiller` registration and `null` for the default one; `null` as a whole means the default domain only.
  `failureStatus` is the status an unhealthy result is reported as (`HealthStatus.Unhealthy` when `null`); pass
  `HealthStatus.Degraded` for a check that must never fail a probe.
- A registration whose services are missing does not throw (the health check service would fail the whole report): its
  check reports the failure status with a fixed description that tells you to call `AddHealthChecks` in the observability
  scope of the builder of that credential domain ("The NetTiller health checks were not added for this credential domain;
  call AddHealthChecks in the observability scope of its builder.").
- The checks of the endpoint protocols of the device operation runner are experimental (`GBNP0003`) and have their own
  method, `NetTillerHealthChecks.CreateProtocolRegistrations(registries, failureStatus)`: one check for each protocol
  that an `IDeviceEndpointRegistry` lists, and one check for a protocol that several credential domains have. The
  protocols are known only once the container is built, so add these registrations where the health check options are
  configured, after `AddHealthChecks` in the observability scope:

```csharp
// HealthCheckServiceOptions: Microsoft.Extensions.Diagnostics.HealthChecks
services.AddOptions<HealthCheckServiceOptions>().Configure<IDeviceEndpointRegistry>((checks, registry) =>
{
    foreach (HealthCheckRegistration registration in NetTillerHealthChecks.CreateProtocolRegistrations([registry]))
    {
        checks.Registrations.Add(registration);
    }
});
```

| Check | Tags | Data keys | Descriptions (fixed text) |
|---|---|---|---|
| `nettiller-engine` | `nettiller-live`, `nettiller-ready` | `waiters`, `heldSlots`, `stalledSeconds`, `sessionsInUse` | Healthy: The engine can run operations. / Stalled: Callers wait for a device slot and no slot was granted or released within the stall limit. / Exhausted: The sessions held from the pool reached the limit. |
| `nettiller-pool` | `nettiller-ready` | `idle`, `inUse`, `hits`, `misses`, `evictions`, `discards`, `healthCheckFailures`, `windowReuses`, `windowReuseFailures` | Healthy: Pooled sessions answer the health check of a reuse. / Degraded: Many pooled sessions did not answer the health check of a reuse. / Failing: Most pooled sessions did not answer the health check of a reuse. |
| `nettiller-leases` | `nettiller-ready` | `devices`, `devicesAtCapacity`, `heldSlots`, `capacitySlots`, `waiters`, `granted`, `busyRejections`, `lostLeases`, `windowBusyRejections`, `windowLostLeases` | Healthy: Device slots are granted and released as designed. / Lost: Leases were lost within the window. / Busy: Callers gave up waiting for a busy device within the window. / Waiting: Many callers wait for a device slot. |
| `nettiller-closes` | `nettiller-ready` | `abandonedCloses`, `windowAbandonedCloses`, `activeSessions` | Healthy: Session closes finish within the close timeout. / Degraded: Some session closes were abandoned within the window. / Failing: Many session closes were abandoned within the window. |
| `nettiller-domain-<domain>` | `nettiller-ready` | `failing`, `lastSuccessAgeSeconds`, `lastFailureAgeSeconds` (the last two once such an event happened) | Healthy: The credential domain is not failing. / Degraded: The credential domain fails and has not succeeded for a while. / Failing: The credential domain fails and has not succeeded for a long time. |
| `nettiller-protocol-<key>` | `nettiller-ready` | `activeEndpoints`, `operations`, `failures`, `connectFailures`, `windowCalls`, `windowFailedCalls` | Healthy: The calls of the protocol are not failing too often. / Failing: Too many calls of the protocol failed within the window. |

**What each check judges.** All checks grade by what happened in a window (default 5 minutes), not by totals, so one
old event does not keep a check degraded and a process that has done nothing is healthy.

- **`nettiller-engine`** (liveness and readiness) says whether the engine can still run an operation. It is unhealthy
  when callers wait for a device slot and no slot has been granted or released anywhere for `GateStallAfter` (a gate
  that is stuck, for example a hold-and-wait between operations that each hold a slot), or, when `SessionsInUseLimit`
  is set, when the sessions held from the session pool reach it (sessions that are taken and never given back). A
  device that refuses, a pool that fails its checks and a busy device are not reasons to restart the process, so this
  check never reports them; the readiness checks do. `stalledSeconds` is `0` while nobody waits.
- **`nettiller-pool`** judges the share of failed reuses in the window. A reuse is a call that took a pooled session;
  it works when the session answers the health check of a reuse (Enter, and a prompt within one second) and fails when
  it does not, and that call connects anew. With at least `PoolMinimumReuses` reuses in the window the pool is
  degraded from `PoolFailureDegradedPercent` and unhealthy from `PoolFailureUnhealthyPercent`. A pool that is off, or
  idle, is healthy.
- **`nettiller-leases`** grades, worst first: leases lost in the window (`LeaseLostDegradedAt`,
  `LeaseLostUnhealthyAt`), acquisitions that gave up on a busy device in the window (`LeaseBusyDegradedAt`,
  `LeaseBusyUnhealthyAt`), and the callers waiting at the moment of the check (`LeaseWaitersDegradedAt`; degraded
  only). The result takes the worst of the three and its description names the cause (lost before busy before waiting
  when several are as bad). Held slots against capacity are reported but do not grade: a device with one session slot,
  the default, is full whenever it works. The slot probe made before idle pooled connections of a device are closed, for a
  command or for an endpoint request, is not counted as a busy rejection.
- **`nettiller-closes`** grades the closes abandoned in the window (`AbandonedClosesDegradedAt`,
  `AbandonedClosesUnhealthyAt`); an old abandoned close is forgotten once the window has passed.
- **`nettiller-domain-<domain>`** judges only a domain that is failing at the moment of the check: an operation of the
  domain failed within the window and no success followed it. Then it grades the time elapsed after the last success
  (for a domain that never succeeded, the time elapsed after the start of the process) against `DomainDegradedAfter`
  and `DomainUnhealthyAfter`. A domain whose last failure is followed by a success, or older than the window, is
  healthy, so an idle process is ready. A cancelled, a busy and an unsupported operation are not failures of the
  domain. The default domain is `default`; a key that is not a plain name (letters, digits and `_`, `-`, `.`, `:`, at
  most 64 characters), and a key beyond the first 32 domains, counts under `other`, so such keys share one check.
- **`nettiller-protocol-<key>`** judges the share of failed calls of one endpoint protocol in the window. A call is a
  typed operation, an open or a connection test of the device operation runner. With at least `ProtocolMinimumCalls`
  calls in the window the protocol is unhealthy from `ProtocolFailureUnhealthyPercent`. A cancelled, a busy and an
  unsupported call count in neither number. The counts are those of the process, so it says that a protocol fails, not
  which device; a probe of the runner tells whether one device answers. Command-line calls are not counted.

**Results.** Every result has a fixed description per state (the table above) and a data map of counts, durations in
seconds and flags. No host, user, credential, domain name, device key, device text or exception is part of a result.
An unhealthy grade is reported as the failure status of the registration. A check never throws: invalid options give
the failure status and the description *The health options are not valid.* (the options are validated when a check
runs, not at start-up, and the message of the validator names the option and its limits, never the value).

**Options.** `NetTillerHealthOptions` holds the thresholds. The four process checks and the protocol checks read the
options without a name (configure them with `AddHealthChecks` on the default registration or with
`services.Configure<NetTillerHealthOptions>`); the check of a credential domain reads the options named by its service
key and uses `Window`, `DomainDegradedAfter` and `DomainUnhealthyAfter` of them. The options are read on every run
through `IOptionsMonitor`. A batch that runs once a night wants a longer `Window` and `DomainDegradedAfter`.

| Option | Type | Default | Range | Read by | Meaning |
|---|---|---|---|---|---|
| `Window` | `TimeSpan` | 5 minutes | From 10 seconds to 1 hour | all checks | How far back the checks look for abandoned closes, pooled sessions that did not answer, busy rejections, lost leases and a failing credential domain. |
| `GateStallAfter` | `TimeSpan` | 1 hour | From 1 minute to 24 hours | `nettiller-engine` | How long callers may wait for a device slot while no slot is granted or released anywhere before the engine is reported unhealthy (the `nettiller-engine` check, which liveness probes use). |
| `SessionsInUseLimit` | `int?` | unset | At least 1, or `null` to leave the number unjudged | `nettiller-engine` | The number of sessions held from the session pool at which the engine is reported unhealthy. |
| `PoolMinimumReuses` | `int` | 10 | At least 1 | `nettiller-pool` | How many reuses of pooled sessions the window needs before the share of failed reuses is judged. |
| `PoolFailureDegradedPercent` | `int` | 25 | From 1 to 100 | `nettiller-pool` | The share of reuses, in percent, at which the pool is reported degraded. |
| `PoolFailureUnhealthyPercent` | `int` | 75 | From `PoolFailureDegradedPercent` to 100 | `nettiller-pool` | The share of reuses, in percent, at which the pool is reported unhealthy. |
| `LeaseWaitersDegradedAt` | `int` | 10 | At least 1 | `nettiller-leases` | The number of callers waiting for a device slot at which the leases are reported degraded. |
| `LeaseBusyDegradedAt` | `int` | 1 | At least 1 | `nettiller-leases` | The number of acquisitions that failed with a busy device within the window at which the leases are reported degraded. |
| `LeaseBusyUnhealthyAt` | `int` | 25 | At least `LeaseBusyDegradedAt` | `nettiller-leases` | The number of acquisitions that failed with a busy device within the window at which the leases are reported unhealthy. |
| `LeaseLostDegradedAt` | `int` | 1 | At least 1 | `nettiller-leases` | The number of leases lost within the window at which the leases are reported degraded. |
| `LeaseLostUnhealthyAt` | `int` | 3 | At least `LeaseLostDegradedAt` | `nettiller-leases` | The number of leases lost within the window at which the leases are reported unhealthy. |
| `AbandonedClosesDegradedAt` | `int` | 1 | At least 1 | `nettiller-closes` | The number of closes abandoned within the window at which the closes are reported degraded. |
| `AbandonedClosesUnhealthyAt` | `int` | 10 | At least `AbandonedClosesDegradedAt` | `nettiller-closes` | The number of closes abandoned within the window at which the closes are reported unhealthy. |
| `DomainDegradedAfter` | `TimeSpan` | 5 minutes | From 1 second to 30 days | `nettiller-domain-<domain>` | How long a credential domain may go without a success, while it fails, before it is reported degraded. |
| `DomainUnhealthyAfter` | `TimeSpan` | 15 minutes | From `DomainDegradedAfter` to 30 days | `nettiller-domain-<domain>` | How long a credential domain may go without a success, while it fails, before it is reported unhealthy. |
| `ProtocolMinimumCalls` | `int` | 10 | At least 1 | `nettiller-protocol-<key>` | How many calls of an endpoint protocol the window needs before the share of failed calls is judged. |
| `ProtocolFailureUnhealthyPercent` | `int` | 50 | From 1 to 100 | `nettiller-protocol-<key>` | The share of calls, in percent, at which the protocol is reported unhealthy. |

The window is counted in buckets of 10 seconds and includes the bucket that is running, so a window of five minutes
covers between 290 and 300 seconds.

| Item | Value | Meaning |
|---|---|---|
| `NetTillerHealth.MAX_CREDENTIAL_DOMAINS` | 32 | named credential domains the counters keep, besides `default` and `other` |
| `NetTillerHealth.BoundDomain(domain)` | - | the key under which a service key is counted |
| longest credential domain name | 64 | characters of letters, digits and `_`, `-`, `.`, `:`; any other name counts under `other` |
| default domain name | `default` | the unkeyed registration |
| overflow domain name | `other` | domains beyond the limit and names of another shape |
| rolling counter bucket | 10 seconds | the resolution of every window |
| rolling counter buckets | 360 | history kept: 3600 seconds (1 hour) |

**The snapshot.** `NetTillerHealth` is registered by `AddNetTiller` (one per service provider) and `GetSnapshot()`
returns a copy. The totals count from the start of the process and only go up (except `ActiveSessions`), so a monitor
derives rates from two snapshots. The members whose name ends in `Within`, and the window counts of `Leases`, count the
events of a window: `GetSnapshot(TimeSpan window)` sets it (rounded up to whole buckets of 10 seconds, at least one and
at most one hour), and `GetSnapshot()` takes the full hour. Each value is read atomically; the snapshot as a whole is
not a transaction, so a count and the failures within it can be one operation apart, and `ActiveSessions` can read
below zero for a moment.

| Property | Type | Meaning |
|---|---|---|
| `CapturedAt` | `DateTimeOffset` | Time the snapshot was taken, from the `TimeProvider` of the service. |
| `ActiveSessions` | `long` | Number of device sessions that are open. |
| `ConnectAttempts` | `long` | Number of connection attempts since the process started. |
| `ConnectFailures` | `long` | Number of connection attempts that failed (including canceled ones) since the process started. |
| `CommandRuns` | `long` | Number of operations run on open sessions since the process started. |
| `CommandFailures` | `long` | Number of operations that failed (including canceled ones) since the process started. |
| `AbandonedCloses` | `long` | Number of session closes that were abandoned because they did not finish within the close timeout. |
| `LastSuccessAt` | `DateTimeOffset?` | Time of the last successful connection or operation. |
| `LastSuccessByDomain` | `IReadOnlyDictionary<string, DateTimeOffset>` | Time of the last success of each credential domain (the service key a client was registered under, or `default`). |
| `LastFailureByDomain` | `IReadOnlyDictionary<string, DateTimeOffset>` | Time of the last failure of each credential domain that failed, under the same keys; a cancellation, a busy device and an unsupported request are not failures of a domain. |
| `StartedAt` | `DateTimeOffset` | Time the counters were created; a credential domain that never succeeded is measured from it. |
| `Pool` | `NetTillerPoolCounts` | `Idle`, `InUse`, `Hits`, `Misses`, `Evictions`, `Discards` and `HealthCheckFailures` of the session pool; all zero while the pool is off. |
| `Leases` | `NetTillerLeaseCounts` | `Devices`, `DevicesAtCapacity`, `HeldSlots`, `CapacitySlots`, `Waiters`, `Granted`, `BusyRejections`, `LostLeases`, `BusyInWindow`, `LostInWindow` and `SinceProgress` of the device slots. |
| `AbandonedClosesWithin` | `long` | Session closes abandoned within the window. |
| `PoolHitsWithin` | `long` | Reuses of pooled sessions that answered the health check, within the window. |
| `PoolFailuresWithin` | `long` | Pooled sessions that did not answer the health check of a reuse, within the window. |
| `ByProtocol` | `IReadOnlyDictionary<string, ProtocolHealth>` | One entry for each endpoint protocol that the device operation runner has used, keyed by the protocol key; empty in a host that only runs command-line calls. |

A `ProtocolHealth` holds `Protocol`, `ActiveEndpoints` (endpoint leases that callers hold), `ActiveStreams`
(streams of the runner that are open, from their start until their events end), `Operations` (typed operations, dry runs
included and refusals by a command policy left out), `Failures` (of those operations, canceled ones included),
`ConnectFailures` (failed connect steps),
`LastSuccess` and `LastFailure`, all since the process started, and `CallsWithin` and `FailedCallsWithin`, the calls of
the window that the protocol check judges. The protocols beyond the first 32 count together under `other`. The RESTCONF,
NETCONF, gNMI and SNMP packages register an endpoint protocol; the gNMI and SNMP packages have no working client yet.

**What health does not cover.** The state of an optional package is not graded: the hash-chained audit can report
`IAuditChainStatus.IsFaulted` or dropped records while every check, the feature catalog check included, stays healthy,
so a host that must know watches the status itself ([section
4.19](04h-governance-packages.md#419-the-hash-chained-audit)). The checks never connect to a device and never look at a
device's answer. They grade counters, so a device that is down shows up as failed operations in the instruments, in the
snapshot and, once a credential domain has no success, in the check of that domain. Counts are per process; a second
process has its own,
and the in-process lease coordinator sees only its own process. A device is never named, so there is no per-device
status. Health emits no log event and no instrument of its own: the instruments of
[section 10.1](10a-instruments-and-logging.md#101-core-instruments) and the snapshot are fed by the same calls.

### 10.7 Audit events

An `IAuditSink` receives one `AuditEvent` for every operation of the client, and one for every refusal by a command policy, an approval hook or a session write gate: what was
done to which device, by which route and for whom, when, for how long, and how it ended. It is the place to send an audit trail to
a log, a database or a queue, and it is off unless a sink is registered (`GoldBull.NetTiller.Core.Governance`;
`NetTiller.Governance.AuditChain` ships one, [section 4.19](04h-governance-packages.md#419-the-hash-chained-audit)). A request that the pre-flight refuses, and a call whose actor could not be determined, write no event.

```csharp
internal sealed class LogAuditSink(ILogger<LogAuditSink> logger) : IAuditSink
{
    public ValueTask WriteAsync(AuditEvent auditEvent, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("#{Sequence} {Kind} on {Identity} ({Domain}) for {Actor}: {Outcome} {FailureKind} {ReasonCode} in {Duration}",
            auditEvent.Sequence, auditEvent.Kind, auditEvent.Identity, auditEvent.CredentialDomain, auditEvent.Actor,
            auditEvent.Outcome, auditEvent.FailureKind, auditEvent.ReasonCode, auditEvent.Duration);
        return ValueTask.CompletedTask;
    }
}

services.AddNetTiller("NetTiller").UseSshProtocol("NetTiller:Ssh").ConfigureGovernance(governance => governance.AddAuditSink<LogAuditSink>());
```

| Member | Type | Meaning |
|---|---|---|
| `Timestamp` | `DateTimeOffset` | The UTC time the operation started, from the `TimeProvider` of the client |
| `Kind` | `DeviceOperationKind` | The client member that was called (`SendCommand`, `SendCommands`, `SendConfig`, `GetConfig`, `TransferFile`, `TestConnection`, `Execute`, `DetectDeviceType`, `Open`), or `Management` for a typed operation |
| `Host`, `Port` | `string`, `int` | The resolved endpoint the connection used |
| `DeviceType` | `string` | The resolved device type |
| `Identity` | `string` | The device key of the target when it has one, otherwise `host:port` |
| `CredentialDomain` | `string?` | The service key of the client, `null` for the default domain |
| `TransportName` | `string?` | `ssh`, `telnet`, the name of a transport a package adds, or `null` |
| `CommandCount` | `int` | How many command or configuration lines the call carried (never the lines); `0` for `Execute`, whose commands are the delegate's and are not counted |
| `IsDryRun` | `bool` | `true` on every event of a `SendCommandAsync`, `SendCommandsAsync` or `SendConfigAsync` call made with `DryRun`; `false` otherwise |
| `Outcome` | `AuditOutcome` | `Succeeded`, `Failed`, `Denied` (governance refused the call) or `Started` (the event that precedes a stream, and any other operation when the audit fails closed) |
| `FailureKind` | `NetTillerFailureKind?` | The classification of the first NetTiller failure in the exception that ended the operation (or the category that a failure classifier of the container gives an exception that is not a failure of NetTiller); `null` for a success, a denial (the reason is `ReasonCode`), an operation that has not begun, and an exception that nothing classifies (a refusal by a filter of the host, a cancellation) |
| `Sequence` | `long` | The number of the event, from one counter of the container (below); `0` for an event that no client created |
| `Actor` | `string?` | The `OperationActor.Id` of the call, `null` for an anonymous caller; asserted by the caller and not verified, and the roles are not recorded ([section 4.10](04f-approval-actor-and-write-gate.md#410-the-actor-of-a-call)) |
| `ReasonCode` | `string?` | Set only on a `Denied` event: the reason code of the first refusal of the call (`policy.denied`, `approval.timeout`, `gate.failed`, ...); `null` on every other event |
| `Duration` | `TimeSpan` | From `Timestamp` to the end of the operation; zero on a `Started` event |
| `Protocol`, `OperationName` | `string?` | The protocol key and the operation name of a typed operation of the device operation runner; `null` for a command-line call |
| `Access` | `DeviceOperationAccess?` | The access that a typed operation declared; `Write` for a configuration read with a command that the caller chose (`ConfigRetrievalOptions.Command`); `null` for every other command-line call |

- **No free text, by construction.** The event has no member that can hold a command, an output, a configuration line, the
  message of an exception or a secret. Its members are a time, enumerations, three numbers (the port, the count of lines and the
  sequence), one flag (`IsDryRun`), a duration, the five strings that name the device and the route to it (`Host`, `DeviceType`, `Identity`,
  `CredentialDomain`, `TransportName`; they come from the target of the call and the configuration, never from the device), and the
  strings that a grammar bounds: the `Protocol` and `OperationName` of a typed operation, the `Actor`, the one text that a caller supplies, which is validated when the actor is created (1 to
  128 characters, no control, format or private-use character, no white space at either end), and the `ReasonCode`, which can only
  hold a reason code (lowercase letters and digits with single separators, at most 64 characters; a value outside the grammar is
  refused when it is set). A failure is its classification, never its message. So "no secrets" needs no filter and no scrubbing,
  and a sink cannot leak what it was never given. A test pins the set of string members by reflection. The host and the identity
  name a device: treat the trail like an inventory.
- **The type is not positional.** The members are `init`-only, so a member can be added in a later release without breaking
  code that creates or copies events, and a consumer treats an enumeration value it does not know as an unknown value.
- **`Sequence`.** One counter for the container numbers the events of every credential domain, because the sinks are shared by
  every domain: a counter for each filter would give two domains the same numbers on one sink. A number is taken when the event is
  created, with an atomic increment, so no two events share a number and a number is greater than every number taken before it. It is
  **not the order in which a sink receives the events** (the sinks are called concurrently), it has **gaps** (an event that was
  created and then lost leaves one, and a gap is not a missing record), it starts at one in each container (each service provider: two containers in one process number their events apart) and does not survive a
  restart. A sink that needs the order sorts by it; a sink that needs a chain keeps its own index. It is a number, not a hash chain.
- **One event for every operation that reaches the pipeline, on every path.** The audit filter writes the event in a
  `finally`: for a result, for a failure of NetTiller, for a refusal by a filter of yours (an exception that is not one of
  NetTiller: `Failed`, no classification), and for a cancellation (`Failed`, no classification; the sink is given a token that
  is not the caller's, so a cancelled operation is recorded). `TestConnectionAsync` returns a failed probe as data, but the
  operation failed and is audited as `Failed` with the classification of the connection failure. These are not
  operations of the pipeline and write no event: a request that the **pre-flight** refuses before the pipeline (a null
  or invalid argument, a request the pre-flight rejects, a token that is already cancelled); an empty list of commands
  (it returns at once, and only a policy that refuses it writes an event, `Denied`); a provider of the actor that throws
  (`actor.failed`: the actor is resolved while the context of the call is made, before the policies and the pipeline);
  and a credential lookup that fails. What a caller does with a leased session after `Open` is not seen either, as for
  the filters ([section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)).
- **`Denied`: a refusal by governance is audited.** A call that a **command policy**, an **approval hook** or a **session write gate**
  refused is recorded as `Denied` with the reason code of the first refusal, whatever the call came to afterwards: the filter reads
  the note the refusal left on the context of the call and not the exception that left the operation, because a step of the
  product can catch the refusal of one write and go on, and the event is still written once, for the refusal that happened. The
  three controls share one bucket so that a trail is read for refusals in one place, and the reason code says which control refused
  and why; the event carries no command text. An upload that a write gate refuses is recorded the same way, once for the call
  ([section 4.11](04f-approval-actor-and-write-gate.md#411-the-session-write-gate), which also gives the texts of the refusals). A gate that does not answer within
  `GovernanceCallTimeout` refuses with the reason code `governance.timeout`, so the call is `Denied`; a guard that does not
  answer is a refusal by a guard (below): `Failed`, `DeviceBusy`, no reason code. A request that a command policy refuses never enters the pipeline (it is refused before
  the credentials are looked up, so it has no span and meets no filter or hook), and the client writes its event itself, through the
  same path, so it carries the numbering, the actor and the failure mode of the domain like every other event. Three refusals are
  **not** `Denied`: a connection guard that refuses a connect (an availability control, recorded as `Failed` with its classification,
  `DeviceBusy` or `LockoutGuard`), a failure of the device, and a refusal by a filter of a plugin. A refusal by a session write gate after
  a lease from `OpenAsync` was handed out is not audited either: the event of the opening was written when the lease was returned. The refusal for an actor that could not be determined (`actor.failed`) is not audited either: it is raised while the context of the call is made, before the policies and the pipeline, so there is no event for it ([section 4.10](04f-approval-actor-and-write-gate.md#410-the-actor-of-a-call)).
- **Position.** The client puts the audit filter behind its telemetry filter and in front of the approval filter and the
  filters you register, and builds it only when at least one audit sink is registered. The span of the operation is still
  current when a sink is called, and a refusal by an approval hook or by one of your filters is audited (a denial by a hook as
  `Denied` with the reason code of the hook; a refusal by a filter of yours as `Failed`, not classified).
- **Fail closed (`NetTillerOptions.AuditFailureMode`).** By default (`FailOpen`) the record is best effort. A credential domain that
  sets `FailClosed` records the **intent** first: before it opens a connection, takes a lease, asks an approval hook or runs the operation (the command policies, the actor and the lookup of the credentials come before it), the audit
  filter writes an `AuditOutcome.Started` event to every sink, and **when a sink cannot record it the operation is refused** with a
  `NetTillerException` of fixed text (*The operation was refused because its start could not be recorded in the audit trail (the audit
  fails closed). Nothing was sent to the device.*), whose `DeviceStateImpact` is `None` and which is not retriable; no event follows. A
  failing sink is one that throws, cancels itself or has not answered within `SessionCloseTimeout`. The event that records how an
  operation that did run ended stays best effort, as it is when the audit fails open. Two events are written for each operation, so
  this mode costs one more write of each sink; the `Started` event has a zero `Duration`, no `FailureKind` and a lower `Sequence` than the
  event that follows it, and a trail that holds a `Started` event with nothing after it for the same operation shows an operation that was
  interrupted, or one that was refused because the trail could not be written. A request that a command policy refuses writes only its
  `Denied` event. The mode belongs to a credential domain while the sinks are shared by all of them, so one sink can serve a domain
  that fails open and one that fails closed. **A domain that fails closed in a container with no audit sink fails the validation of
  its options** ([section 3](03-options.md#validation)), because the audit filter exists only when a sink is registered and the mode would do
  nothing.
- **A stream writes its start in either mode.** An event stream
  ([event streams](04e-sessions-leases-and-filters.md#endpoint-leases)) lasts, so the audit filter writes its `Started`
  event when it opens, also when the audit fails open; only a domain that fails closed refuses the stream when a sink
  cannot record it. The outcome follows when the events end. One pair of events covers the stream; single events are not
  audited. A stream that an approval hook refuses has `Started` and `Denied`, one that a command policy refuses `Denied`
  only.
- **A dry run is an operation of its kind.** A call that plans and does not write (`CommandOptions.DryRun`, `ConfigOptions.DryRun`) is
  recorded as an event of its kind, with the count of its commands, and `IsDryRun` set on every event of the call: `Succeeded`, `Failed`,
  `Denied` and the `Started` event of a domain that fails closed alike, so a trail tells a dry run from a change. A dry run that a caller asks
  for on a session it holds (inside `ExecuteAsync` or `OpenAsync`) is not marked, because the event of that call stands for the whole call
  ([section 4.13](04g-connection-guard-dry-run-and-fleet.md#413-dry-run)).
- **Contract of a sink.** An audit record is best effort and never part of the result of an operation, with one exception, the
  `Started` event of a domain that fails closed (above). A sink that throws, is cancelled or returns a task that never completes changes
  neither the result nor the exception of the operation. Every sink
  is started in registration order and awaited together under one bound, `SessionCloseTimeout`; the token a sink gets is
  cancelled at the bound, and a sink that has not completed its task then is not waited for any more. A sink that fails, is
  cancelled or misses the bound is logged once as Warning 11000 (`AuditSinkFailed`, the type of the exception, never its text)
  and its event is dropped; the late failure of an abandoned sink is read and dropped. The hash-chained audit reports a
  destination that fails by throwing, so such a failure is this Warning too; what it drops without a throw is only counted
  ([section 4.19](04h-governance-packages.md#419-the-hash-chained-audit)). A sink that answers at once costs no
  timer. The bound counts from the moment the sink has returned its task: a sink that blocks its calling thread before it
  returns it (a blocking call, sync-over-async) cannot be interrupted, delays the sinks after it, and holds the operation
  for as long as it blocks. A sink that cannot keep up should queue the event and return.
- **Domains and registration.** The sinks are shared by every credential domain (the domain is in the event), whichever
  builder adds them. One sink of each type is kept, so a verb that is called from the builder of each domain registers its sink
  once and writes each event once. A sink that the host registered directly as an `IAuditSink` singleton counts too. `AddAuditSink`
  records a feature of `NetTiller.Core`, and `RemoveAuditSink` removes the registrations of that implementation type whoever made
  them. The hash-chained audit registers its own internal sink and is removed with `RemoveHashChainedAudit()` only.
- **What it is not.** `NetTiller.Core` stores nothing: the trail is a stream of events that is not ordered across processes
  (`Sequence` numbers the events of one container and has gaps; it is not a chain), the actor is asserted by the caller and never
  verified, and the roles are not recorded. `AddHashChainedAudit` of `NetTiller.Governance.AuditChain` adds a sink that writes one
  record of a SHA-256 chain per event to a stream the host supplies, with a chain index of its own and no command text
  (format `/2` for typed operations and for a configuration read with a command of the caller)
  ([section 4.19](04h-governance-packages.md#419-the-hash-chained-audit)). The chain has no signature and no key, so records cut off the end, or an edit with
  the rest chained again, show only against a head that the host keeps elsewhere; a destination takes one writer, and an event that
  the sink drops leaves no trace in the file. Approving or refusing an operation is the job of an approval hook, a
  command policy or a write gate ([section 4.9](04f-approval-actor-and-write-gate.md#49-approval-hooks-and-command-policies), [section 4.11](04f-approval-actor-and-write-gate.md#411-the-session-write-gate)).
