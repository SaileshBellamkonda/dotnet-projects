# NetTiller — Sessions and governance

### 4.6 Open sessions, leases and capabilities

`INetTillerClient` connects, runs and disconnects in one call. `INetTillerDeviceClient` does the first part of such a
call and hands the open session to the caller: for work that does not fit one call (several steps with decisions in
between, a session shared with a protocol client, a lease that outlives one method). The client registered by
`AddNetTiller` implements both interfaces and both resolve to the same instance (and, with a service key, to the same
keyed instance), so a lease and a one-shot call to one device count against the same session limit.

```csharp
INetTillerDeviceClient devices = provider.GetRequiredService<INetTillerDeviceClient>();   // keyed: GetRequiredKeyedService<INetTillerDeviceClient>("lab")

await using DeviceSessionLease lease = await devices.OpenAsync(target, new DeviceOpenOptions { Enable = true }, ct);

CommandResult version = await lease.Session.SendCommandAsync("show version", cancellationToken: ct);
// ISshChannelProvider is a type of the SSH package (namespace GoldBull.NetTiller.Protocol.Ssh)
ISshChannelProvider? channels = await lease.GetCapabilityAsync<ISshChannelProvider>(ct);   // null when no package offers it
```

**Pipeline.** An open goes through the same steps as every other call: the target is resolved and checked before
anything is opened (thrown by the call itself, before a task exists), the credentials are looked up, the operation
filters run (it is one operation, `DeviceOperationKind.Open`), a slot of the device is taken from the
`IDeviceLeaseCoordinator` (waiting up to `SessionAcquireTimeout`), the session is opened under the connect retry policy
of the domain, and the privileged mode is entered when asked for. The open is recorded as a connect operation by the
telemetry (one connect span). It never takes part in the session pool
([section 4.7](#47-connect-retry-and-the-session-pool)): when its slot is refused because idle pooled sessions of the
device hold it, the client closes them and asks again, and the leased session is closed, not pooled, when the lease
ends.

`DeviceOpenOptions`: `Enable` (default `true`: when a secret is configured and the platform has a privileged mode, the
session is in it when `OpenAsync` returns; `false` leaves the session in the mode the login ended in) and `LeaseTtl`
(`null` = `DeviceLeaseRequest.DefaultTtl`, 5 minutes; must be positive; only a coordinator that keeps its leases in a store
uses it, the store lapses a lease that is not renewed within it).

**`DeviceSessionLease`.** `Session`, `Identity` (the device key, else `host:port`: the key under which the sessions of
the device are counted; not a metric tag), `FenceToken` (greater than the token of every earlier grant for the same
device; the in-process coordinator grants tokens of 1 or more, and `0` is only for a lease that a coordinator over a store granted under
the limit of the local process because its store was down, `FailOpen`, see **The lease store** below), `LostToken`, `GetCapabilityAsync<T>(ct)` and `DisposeAsync()`.

- **Ownership.** The caller disposes the lease on every path. Until then it holds a slot and an open connection.
  `DisposeAsync` runs once (a second call from any thread returns at once), never throws, and releases in this order:
  stop watching the lost token, close the session (bounded by `SessionCloseTimeout`, abandoned after that; an operation that still runs is drained first, see `DeviceSession.DisposeAsync`), dispose
  the facilities (newest first, each bounded), release the slot. After disposal `Session` and `GetCapabilityAsync`
  throw `ObjectDisposedException`; `Identity`, `FenceToken` and `LostToken` stay readable. Disposing the client or the
  container closes the sessions the pool keeps; it does not end leases that callers hold, so a host stops its callers
  before it stops the container.
- **Cancellation.** The token passed to `OpenAsync` ends the open (waiting for a slot, the connect); a cancelled open
  holds nothing. The lease does not retain the token.
- **A lost lease.** When the coordinator cancels the `LostToken` of the lease it granted (a lease in a store that could not
  be renewed, or that the store lapsed), the lease marks itself lost: it poisons the session (no logout, no cleanup writes to a device that
  another holder may already own), aborts the transport once and logs the loss. `LostToken` is the token of the
  coordinator's lease. A session reference the caller kept fails on its next use
  with a connection error; `Session` and `GetCapabilityAsync` throw a `DeviceConnectionException` with fixed text
  (failure kind `ConnectFailed`, retriable). The lease must still be disposed; that closes what is left and releases
  the slot without writing to the device. Operations that should stop when the lease is lost take a token linked with
  `LostToken`. The lease of the default in-process coordinator cannot be lost; that of a coordinator over a lease store can.
- **Governance.** A filter and an approval hook see the open; no command policy is asked about it, because it carries no command. Nothing of what the caller does with the
  session afterwards is judged by any of them, exactly as the commands inside `ExecuteAsync` are not judged again. A rule that must judge every command
  belongs where every command passes, and that is the session: a session write gate is given to every session the client opens,
  a leased one included, and judges the text the caller sends on it ([section 4.11](#411-the-session-write-gate)). A refusal by
  the gate after the lease was handed out is not audited; the event of the opening was written when the lease was returned.
  The connection guards were asked when the lease was opened ([section 4.12](#412-the-connection-guard)).
- **A failing open releases everything it took** (the connection, then the slot) before the failure reaches the
  caller; a filter that fails after the open succeeded, or runs it twice, cannot leave a lease behind except the
  returned one.
- **Capabilities.** `GetCapabilityAsync<T>` returns the facility a package offers on the connection of this lease: the
  first registered provider (`IDeviceCapabilityProvider<T>`, added with `AddCapabilityProvider` on the capabilities
  scope) that answers with a value serves the lease, the instance is created once and returned again, the lease owns it
  and disposes it. A provider is given a `DeviceCapabilityContext`: `DeviceType`, `Transport` (the `TransportDescriptor`
  of the protocol, whose `Key` names it), `DeviceTransport` (the open connection) and `GetCapabilityAsync` for other
  facilities of the same lease. `null` means no package offers it. A provider failure is a `NetTillerException` with
  fixed text; a cancellation passes through. With `NetTillerOptions.RedactCommandOutput` on, a lease hands out no
  facility: `GetCapabilityAsync` throws a `DeviceUnsupportedException`, because a facility could return text as the
  device printed it. The SSH package offers `ISshChannelProvider` (exec, subsystem and direct-TCP channels on the
  connection of the lease; the channel types are public types of `NetTiller.Protocol.Ssh`; a channel beyond
  `SshOptions.MaxConcurrentChannels` fails at once with `DeviceBusyException`) and `IFileTransferProvider` (the SCP
  transfer); the exec channel and the shell share the one connection of the lease, and so does the SCP exchange of a
  platform that accepts further channels on its shell connection ([section 6](06-file-transfer.md#6-file-transfer)).
- **Registration.** An application that registered its own `INetTillerClient` (a fake) keeps it; asking such a
  container for `INetTillerDeviceClient` then throws `InvalidOperationException` unless the application registered that
  service too.

**The lease coordinator.** Every connection asks an `IDeviceLeaseCoordinator` for the right to hold sessions of a
device before it connects. `AcquireAsync(DeviceLeaseRequest, ct)` returns a `DeviceLease` (`Key`, `Slots`,
`FenceToken`, `LostToken`, `DisposeAsync`). The request has `Key` (the device identity, at most 512 characters,
compared ignoring case), `Slots` (1 by default; a file transfer on a platform that cannot carry the file channel on
the shell connection needs 2), `Capacity` (from `MaxConcurrentSessionsPerDevice`; the first request for a key fixes it
while sessions hold or wait for the key), `WaitTimeout` (from `SessionAcquireTimeout`), `Ttl` and `FailurePolicy`
(`FailClosed` default, or `FailOpen`; for coordinators that depend on a shared store). The contract: the slots of one
request are granted together or not at all, a wait is bounded and ends with a `DeviceBusyException`, a cancelled wait
holds nothing, and a lease is released once. The default `InProcessDeviceLeaseCoordinator` counts the sessions of its
service provider: one semaphore per device key, a table entry only while someone holds or waits (no unbounded growth),
waits measured on `TimeProvider`, a lease that cannot be lost (`Ttl` and `FailurePolicy` have no effect). It is one
singleton per service provider, shared by all credential domains, because the VTY lines belong to the device and not
to a domain. To share the limit between processes, keep the leases in a store (`UseLeaseStore`, below) or replace the
coordinator with your own.

**Registering a coordinator.** `UseLeaseCoordinator<T>()` (the container creates the singleton; `T` needs a public
constructor) and `UseLeaseCoordinator(coordinator)` (your instance, which the container does not dispose) on the
builder replace the in-process default, whether a verb of a package calls them or the host does. The
coordinator is one per container, so a keyed builder registers the same single coordinator and no domain has one of its
own; the in-process default is then not created, and every client still reaches the coordinator through the wrapper
that counts its slots for the health checks ([section 10.6](10-telemetry-and-logging.md#106-health-checks)). The last registration wins, whether
it replaces the default, a coordinator the host registered, or an earlier call, as `UseCredentialProvider` and
`UseCustomProtocol` do. The verb records the selection in the feature log (the `lease-coordinator` seam, scope of the whole
container, the name of the type as the key). A selection that takes the place of an earlier one is *information*; one that
is made from another builder than the earlier one, for example the default builder and then a keyed one, is a *problem*
that is reported with fixed text among the validation failures of `NetTillerOptions` (`ValidateOnStart` fails the host
start; otherwise the first use of the client throws an `OptionsValidationException`), and the container keeps the last
registration: `NetTiller feature problem on the seam 'lease-coordinator' (key '<type>'): The selection belongs to the whole
container, but it was made from two different builders, so the later one replaced the earlier one. Make the selection
from one builder only.` Select the coordinator from one builder and the order of the calls settles nothing. The same
coordinator selected twice from one builder is the same information. A selection by the host after a package replaces
the earlier one, and the catalog records the replacement.

**The default.** The in-process coordinator is a default group of `NetTiller.Core`: `AddNetTiller` provides it when nothing holds
the place, `RemoveDefaults()` leaves it, and no verb removes it, so the way to replace it is to select another coordinator or a
lease store (a store is chosen by replacing the coordinator with one that keeps its leases in it).
The catalog lists it (the `lease-coordinator` seam, the key `InProcessDeviceLeaseCoordinator`) as the choice of the library
and not as the selection of a builder, so the first selection of a coordinator by the host, from the default builder or from a
keyed one, replaces it with no finding and is not a selection from two builders. A coordinator registered in the service
collection before `AddNetTiller` keeps the place and is not listed. `UseInProcessLeases()` selects the in-process coordinator
again after a package or the host selected another one, with the rules of `UseLeaseCoordinator<T>()`; called while the default
is still listed, it takes the place of that record without a finding ([default groups](02-projects-and-packages.md#default-groups)).

The older way still works and is kept: an `IDeviceLeaseCoordinator` registered in the service collection **before**
`AddNetTiller` (the default is added with `TryAdd`, so it is never created and never replaces yours). A later
`UseLeaseCoordinator` replaces that one too. A registration in the service collection **after** `AddNetTiller` with
`AddSingleton` is also the one the container uses (the last registration wins), but it leaves the default registered
beside it, and one with `TryAddSingleton` is ignored; `UseLeaseCoordinator` removes the default, so prefer the builder
method. The feature log sees only the builder methods: a replacement made directly in the service collection is not
recorded, does not settle a reported problem and leaves the default listed in the catalog although the container uses the
replacement, so use `UseLeaseCoordinator` when packages select coordinators too.

```csharp
public static class ContosoLeaseBuilderExtensions
{
    public static INetTillerBuilder UseContosoLeases(this INetTillerBuilder builder) =>
        builder.UseLeaseCoordinator<RedisLeaseCoordinator>();   // one for the whole container
}

services.AddNetTiller("NetTiller").UseSshProtocol("NetTiller:Ssh").UseContosoLeases();
```

**The lease store.** A coordinator that limits the sessions of several processes needs a place where the leases live. That
place is an `IDeviceLeaseStore` (namespace `GoldBull.NetTiller.Core.Connections`), and a coordinator that keeps its leases in
it ships with `NetTiller.Core`. The store decides capacity where the shared state lives, so the decision is atomic, and it
never waits: `TryAcquireAsync(DeviceLeaseClaim)` answers at once with a `DeviceLeaseAcquisition` that is granted (a
`DeviceLeaseGrant`) or busy, `RenewAsync(grant)` extends a grant and answers `false` when it lapsed, was released or went to
another holder, and `ReleaseAsync(grant)` is idempotent and never frees the slots of a later holder. A grant lasts for its
time-to-live counted on the clock of the store, which alone decides expiry. The first claim for a key that finds it free fixes
the capacity while any grant of the key is held, the slots of one claim are granted together or not at all, a claim for more
slots than the capacity gets the capacity, and every grant gets a fencing token of at least 1 that is greater than the token of
every earlier grant of the key and different for every grant held at the same time (a store never gives the token 0: it marks only the lease
that a coordinator grants under the limit of its process when its store is down). A claim that is `null`, or that `DeviceLeaseClaim.Validate` reports as invalid, is refused before anything is taken, and
a call with a token that is already cancelled ends with the cancellation before it changes anything.

```csharp
services.AddNetTiller("NetTiller").UseSshProtocol("NetTiller:Ssh")
    .UseInMemoryLeaseStore();   // package NetTiller.Leasing.InMemory; or .UseLeaseStore<MyStore>() / .UseLeaseStore(sharedStore)
```

`UseLeaseStore<T>()` and `UseLeaseStore(store)` of `NetTiller.Core`, and `UseInMemoryLeaseStore()` of the package
`NetTiller.Leasing.InMemory`, remove every registration of `IDeviceLeaseStore` and `IDeviceLeaseCoordinator`, whoever
made it, and register the store and a coordinator over it, so the store and the coordinator are one choice of the
container, made once: the later of `UseLeaseCoordinator<T>()` and a store verb wins, and the same selection from two
builders is reported as a problem like any other selection of the seam. A package that brings a store of its own writes
its verb on the public feature operations, registers the store and adds the coordinator over it with the public
`services.AddStoreBackedCoordinator()`. The container disposes a store it created, and the coordinator with it, which
stops the heartbeat of every lease still held; a store you pass as an instance is yours, so two containers can share
one, as two workers do. The coordinator is built from the store, the `TimeProvider` and the logger of the container, and
the client still reaches it through the wrapper that counts the slots for the health checks.

The coordinator over a store behaves like this:

- **Waiting.** The store never waits, so the coordinator does: after a busy answer it waits for a release in this process or
  for a poll of the store (250 milliseconds, doubling to 2 seconds, sooner when the store says when asking again can help), and
  asks again until `WaitTimeout` runs out (`DeviceBusyException`) or the caller cancels. The key is trimmed and folded to upper
  case, so devices whose keys differ only in case share their slots. All waiting is measured on the `TimeProvider`.
- **Calls that never return.** A claim is given what is left of the wait limit of the request, but never less than five
  seconds, and a release at most five seconds; a call that runs out of time is abandoned after its token is cancelled, and a
  late grant that nobody holds is released when it arrives. A renewal is not bounded, so a store applies timeouts of its own to
  its connections.
- **The heartbeat.** Each lease is renewed at a third of its time-to-live. A store that answers `false` has lapsed the grant, so
  the lease is lost under either failure policy, and `LostToken` is cancelled once (**A lost lease**, above). A renewal that
  throws is repeated at the next beat; a lease that fails closed is lost once no renewal has worked within its time-to-live, a
  lease that fails open is never lost by a failing renewal. A release that fails does not make the disposal throw: the slots lapse by their
  time-to-live.
- **A store that fails.** Any exception of the store other than the cancellation of the caller means that the store is
  unavailable. With `DeviceLeaseFailurePolicy.FailClosed` the request fails at once with a `DeviceLeaseStoreException`, whose
  message is the fixed text *The lease store could not be reached, so no lease was granted.* and which has no inner exception
  (the exception of a store can name hosts or credentials); its failure kind is `LeaseStoreUnavailable`, it is retriable, and
  the device was not contacted (`DeviceStateImpact.None`). With `FailOpen` the request is granted a lease under the limit of the
  local process with the fencing token 0, which is older than any real grant, so a downstream that fences rejects it; two
  processes can then both hold the device while the store is down, which is the trade of that policy. An answer that
  contradicts its status (none at all, granted with no grant, a grant with no slot, no time-to-live or a token below 1) counts as an
  unavailable store.
- **What the client asks for.** The client chooses `FailOpen` for the calls that only read (`GetConfigAsync`,
  `TestConnectionAsync` and `DetectDeviceTypeAsync`) and `FailClosed` for every other call: a command can be any command, and a
  configuration send, a file transfer, an `ExecuteAsync` operation and a session the caller opens and holds can change the device.
  A product step or activity that runs a command or a configuration therefore fails with the error code
  `LeaseStoreUnavailable` ([section 11.4](11-workflow-steps.md#114-failure-taxonomy)) while the store is down, and a probe goes on.
- **Logs.** Three Warning events of the block of the leases (6101 `LeaseStoreUnavailable`, 6102 `LeaseRenewalFailed`, 6103
  `LeaseReleaseFailed`) carry the bounded type name of the exception, never its text; 6101 and 6102 carry the failure policy as well, and 6103 the type name only
  ([section 10.3](10-telemetry-and-logging.md#103-logging)). The error type of the telemetry is `lease_store_unavailable`.

`InMemoryLeaseStore` is the first store and the reference for every other. It is in the package
`NetTiller.Leasing.InMemory` (namespace `GoldBull.NetTiller.Leasing.InMemory`; the package references `NetTiller.Core`
only), and the feature log records its selection under the owner `GoldBull.NetTiller.Leasing.InMemory`. It is not redundant with the
in-process coordinator: that coordinator counts with semaphores, ignores the time-to-live and the failure policy and
cannot lose a lease, while a coordinator over this store honours all three, which makes it the testable model of a store
that lives elsewhere (a database, a cache) and the way to test code that handles a lost lease. Its limit is local to the
store instance, so two service providers that share one instance limit the sessions together. It keeps time on the
monotonic timestamp of the `TimeProvider` it is built with (the container passes its own, so the store and the
coordinator agree on the time), a key exists only while a grant of it is held, and grants that lapsed are dropped on a
sweep that runs at most once a minute. **No store that crosses processes ships**: the stores for PostgreSQL, Redis,
Consul, etcd or SQL Server are on the roadmap ([section 17.6](17-design-guarantees.md#176-capabilities-not-yet-implemented)), each as a package
`NetTiller.Leasing.<Store>`.

**Checking a store.** `LeaseStoreContractScenarios` in `NetTiller.Testing` (namespace
`GoldBull.NetTiller.Testing.Contracts`) holds 24 framework-neutral scenarios of the store contract (a free key, no room
and no waiting, capacity, a claim for more slots than the capacity, both slots or none, the capacity that the first
claim fixes while a grant is held, keys that do not interfere, fences that increase and are unique under concurrency, no
claim beyond the capacity, a lapse after the time-to-live with a greater fence, a cancelled token, a null or invalid
claim, renewal before and after the lapse, after another holder took the slots and of a released grant, and release that
frees the slots, is idempotent and never frees a successor's slots). Supply an `ILeaseStoreContractHarness` (the store,
the clock its grants expire on, and the capabilities `IsSharedAcrossProcesses` and `ExpiresInRealTime`) and run
`LeaseStoreContractScenarios.All` from any test framework, or derive the xunit adapter `LeaseStoreContractTests` of the
repository test kit, `NetTiller.TestKit` ([contract suites](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/testing.md#contract-suites)). The suite tests the store side only; how
a coordinator waits belongs to the suite of the coordinator, and what it does with the time-to-live, the failure policy
and a lost lease is the contract of that coordinator, which its own tests pin
([section 13.2](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/testing.md#132-test-doubles-nettillertestkit-and-testnettillercoretestdoubles)).

**Checking a coordinator.** `LeaseCoordinatorContractScenarios` in `NetTiller.Testing` holds 29 framework-neutral
scenarios of the contract above (capacity, case-insensitive keys, the first capacity wins while the key is held, bounded
and infinite waits, no wait, a cancelled wait holds nothing, several slots granted together with no half-hold, fencing
tokens that increase per key and are unique under concurrency, a lease released once, a null or invalid request). Supply
an `ILeaseCoordinatorContractHarness` and run them, or derive `LeaseCoordinatorContractTests` of the test kit
([contract suites](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/testing.md#contract-suites)). The scenarios leave out what is particular to one coordinator (the text of a busy
message, how many devices it tracks, the order of tokens across different keys). In the repository they run against the
in-process coordinator and against the coordinator over a minimal lease store of the tests of `NetTiller.Core`; the three
scenarios that pin what the in-process coordinator does with a time-to-live, a failure policy and a lost token apply to
the first only.

### 4.7 Connect retry and the session pool

Both are off by default and cost nothing when off: the client reads only `MaxAttempts` of the retry policy, and no pool
object, timer or state exists. The connect retry is a seam of the credential domain ([the seams](02-projects-and-packages.md#the-seams)) whose
repeating policy is in the package `NetTiller.Resilience`; the session pool is part of `NetTiller.Core`.

#### Connect retry

`NetTiller.Core` makes **one** attempt to connect. `NetTiller.Resilience` repeats the **connect step** of a call after a
transient failure:

```csharp
using GoldBull.NetTiller.Resilience;

services.AddNetTiller("NetTiller")
    .UseSshProtocol("NetTiller:Ssh")
    .UseConnectRetryPolicy(static options => options.MaxAttempts = 3, validateOptionsOnStart: true);
```

`UseConnectRetryPolicy(configure?, validateOptionsOnStart)` selects the policy of the package for the credential domain
of the builder (the seam `connect-retry-policy`, owner `GoldBull.NetTiller.Resilience`; a domain never falls back to the
policy of another one). `UpdateConnectRetry(configure)` changes its options; call it after the selection, because
without one it is a start-up problem (the options are changed all the same, and the finding says so). The options are
`ConnectRetryOptions`, named options of the credential domain
(the name is the service key; the default domain uses the unnamed options). The package binds no configuration section:
set them in the callback, or bind them with `services.Configure<ConnectRetryOptions>(...)`. They are read once, when the
client of the domain is first resolved; an invalid value fails their validation then, or at application start with
`validateOptionsOnStart`.

| `ConnectRetryOptions` | Default | Meaning |
|---|---|---|
| `MaxAttempts` | 1 | The most tries of the connect step, the first included, from 1 to 8. The default never repeats, so raise it. |
| `InitialDelay` | 500 ms | The wait after the first failed attempt: zero or more, at most `MaxDelay`. |
| `MaxDelay` | 10 s | The longest wait, before the jitter shortens it; at most 5 minutes. |
| `JitterPercent` | 50 | The largest share of a wait that is cut off at random, from 0 to 100. |

- **What is repeated.** Only the connect step: opening the connection and preparing the session, in every client call
  that opens a session (the probe, detection and `OpenAsync` included). The connections of a file transfer are made
  once. A command, a configuration line and a file transfer are never repeated, because none of them is safe to repeat
  blindly.
- **What counts as transient.** A `NetTillerException` whose `IsRetriable` is `true` and whose `FailureKind` is
  `ConnectFailed` or `ConnectTimeout` (read from the first NetTiller failure of an aggregate or of the inner exceptions;
  a failure of a library under NetTiller is classified by the failure classifiers of the container and is not transient
  when none knows it). A rejected login, a rejected host key, an unsupported request, a prompt that was not found and a read that timed
  out are never repeated: the first repeats a login that can lock the account, the others do not change by waiting. A
  cancellation is never repeated.
- **When.** After a failed attempt the call waits `InitialDelay`, doubled for each further attempt, at most `MaxDelay`,
  and shortens each wait by a random share of up to `JitterPercent` percent (never lengthens it), so that callers that
  failed together do not return together. The wait is measured on the `TimeProvider` of the client and ends at once when
  the call is cancelled. The device slot stays held during the waits, so a retry never queues behind other callers. The
  worst case of a call is `MaxAttempts` times `ConnectionTimeout` plus the waits.
- **The policy.** The client keeps the loop; an `IConnectRetryPolicy` (`MaxAttempts`, `IsTransient(exception)`,
  `DelayAfter(attempt, failure)`) only answers its questions, holds no state about a call and must not throw. With
  `MaxAttempts` of 1 only that property is read. `UseConnectRetryPolicy<T>()` selects a policy of your own, a
  singleton, for the credential domain.
- **The observer.** A policy can also implement `CreateObserver(telemetry, deviceType, span, logger)`, which returns
  `null` by default. It is called once for each call whose `MaxAttempts` is above 1, and
  `IConnectRetryObserver.Retrying(ConnectRetry)` of the result is called before each wait. `ConnectRetry` is a read-only
  struct (`Attempt`, `MaxAttempts`, `Delay`, `Failure`), not a record, so its text is only the type name: the failure can
  carry the words of a device. The client guards both hooks: an exception other than the cancellation of the caller is
  swallowed, so a hook never fails a connect or replaces its failure.
- **Connection guards.** A connection guard is asked before every attempt and told how each ended, so with the retry on
  it is asked again before every repeat ([section 4.12](#412-the-connection-guard)). The policy of the package does not
  repeat the refusal of a guard (a `DeviceBusyException`, or the authentication failure of the kind `LockoutGuard`). The
  guards that `NetTiller.Resilience` ships are described in
  [section 4.20](04d-governance-packages.md#420-the-connection-guards-of-nettillerresilience).
- **Telemetry.** With the policy of the package every repeat is an event of the connect span
  (`nettiller.connect.retry`), is counted by `nettiller.session.connect.retries` and is logged at Debug (14000,
  `ConnectRetrying`) ([section 10](10-telemetry-and-logging.md#10-telemetry-and-logging)). A policy of your own emits none of these unless its
  observer does.

#### Session pool

`NetTillerOptions.SessionPoolEnabled` keeps sessions open between calls. The options of the pool are the `SessionPool*`
members of `NetTillerOptions`, set from configuration or with `UpdateSessionPool(options => ...)` on the builder (the
callback receives the `NetTillerOptions` of the domain; the values are read once, when the client is first resolved, and
an invalid one fails the validation). The pool is internal and cannot be replaced.

A pooled session shares the **shell** between callers with the same device, the same credentials and the same Enter sequence (a call that resolves another one gets a session of its own, [Enter sequence](03-options.md#enter-sequence)): the current
directory and variables of a Linux shell, a terminal setting, the privileged mode. Use the pool for devices whose connect is slow (some platforms need several
seconds per session) and whose commands leave nothing behind.

- **Which calls.** `SendCommandAsync`, `SendCommandsAsync` and `SendConfigAsync`. `ExecuteAsync` (caller code may
  leave anything in the shell), the probe, configuration retrieval, detection, file transfer and `OpenAsync` never use
  the pool.
- **The key.** Device identity (upper-cased), device type and a keyed hash of the credentials (user name, password,
  secret, private key, key path, passphrase). Two calls share a session only when all of them are equal.
- **When a session goes back.** After a call that ended well or that the session write gate refused, when the session is
  ready, its transport is alive, its shell state is known, it is at a user or privileged prompt (not in a configuration
  mode, not in a candidate), it wrote no configuration line that still waits for a commit, it is younger than `SessionPoolMaxLifetime`, no other call waits for a slot of that device, and the pool is not disposed.
- **Staged lines.** A session that wrote configuration lines which still wait for a commit is closed instead of going
  back, so a later call never takes it over and commits them. Closing drops the lines where the candidate is private to
  the session. A shared candidate (`juniper_junos`, `paloalto_panos`) keeps them on the device: a later commit still
  applies them, and a send with `DiscardCandidateOnError` refuses to run while they are pending. Lines that a caller
  types with `SendCommandAsync` are not tracked.
- **Reuse.** A pooled session that is past its idle time or its lifetime, or whose channel the device closed while it was
  idle, is stale: the sweep (see **Limits**) or the next call that would take it, whichever comes first, evicts it (an
  eviction, not a failed health check). Every reuse of any other session starts with a health check: Enter, and a prompt
  within one second. A session that fails it is poisoned, closed and counted. The call then takes another pooled session
  of its key, or connects anew.
- **Device slots.** A pooled idle session keeps the slot it was opened with, so it counts against
  `MaxConcurrentSessionsPerDevice`. A pooled call that finds the slots of its device taken by idle sessions of other
  credentials closes them; a call that does not use the pool asks for its slot without waiting and, when that is
  refused and the pool holds idle sessions of the device, closes them and asks again with the usual wait. A session
  that a call is using is never closed this way. With a limit of 1 and two credential sets that alternate, the pool
  never hits: it closes and reconnects each time.
- **Limits.** `SessionPoolMaxIdleSessions` idle sessions (the one idle longest is closed to make room),
  `SessionPoolIdleTimeout` (keep it below the VTY idle timeout of the devices), `SessionPoolMaxLifetime` counted from
  the connect however often the session is reused. One timer on the client's `TimeProvider`, created when the first
  session is pooled, sweeps expired sessions at half the idle timeout (clamped to 1 to 30 s) and closes at most 16 per
  sweep. A sweep that fails is logged as a Warning (6002, the type name only) and the next one runs on schedule.
- **Disposal.** Disposing the client closes every idle session with the usual close bound and waits for a sweep that is
  closing sessions at that moment; a call that holds a session at that moment closes it when it gives it back. Calls after the disposal still work and keep nothing.
- **Transcripts.** A pooled session keeps one transcript for all the calls that use it
  ([section 10.5](10-telemetry-and-logging.md#105-session-transcripts)).
- **Telemetry.** `nettiller.session.pool.hits`, `.misses`, `.evictions` and `.discards`; idle pooled sessions count as
  open in `nettiller.session.active` ([section 10](10-telemetry-and-logging.md#10-telemetry-and-logging)).

### 4.8 Operation filters

An `INetTillerOperationFilter` wraps every operation of the client: the place to check, record, time or refuse an
operation without touching the engine. Every member of `INetTillerClient` and `INetTillerDeviceClient` that reaches a
device goes through the filters; they cannot be skipped.

```csharp
internal sealed class ChangeWindowFilter(ILogger<ChangeWindowFilter> logger) : INetTillerOperationFilter
{
    public async ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
    {
        // Execute is the kind of the batch and configuration steps of the product (section 4.9, The product's own steps and activities).
        if (context.Kind is DeviceOperationKind.SendConfig or DeviceOperationKind.Execute && DateTime.UtcNow.Hour is < 2 or >= 4)
        {
            throw new InvalidOperationException("Configuration changes are allowed from 02:00 to 04:00 UTC only.");
        }

        long started = Stopwatch.GetTimestamp();
        try
        {
            return await continuation(cancellationToken);
        }
        finally
        {
            logger.LogInformation("{Kind} on {DeviceType} took {Elapsed}", context.Kind, context.DeviceType, Stopwatch.GetElapsedTime(started));
        }
    }
}

services.AddNetTiller("NetTiller").UseSshProtocol("NetTiller:Ssh").ConfigureGovernance(governance => governance.AddOperationFilter<ChangeWindowFilter>());
```

- **Position.** The client checks the request first (a refused request costs no connection), then runs the filters,
  then takes the device slot, connects, runs the operation and releases. Code before `continuation` runs before the
  slot is requested; code after it runs after the connection is released; an exception that leaves `continuation` is
  the failure of the operation. A filter may throw to refuse an operation, return without calling `continuation`, or
  call it more than once (a retry: each call runs the slot, the connection, the operation and the release again, and
  opens another connection).
- **Order.** From the outside, the client runs its telemetry filter (always), its audit filter when an audit sink is
  registered ([section 10.7](10-telemetry-and-logging.md#107-audit-events)), its approval filter when an approval hook is registered
  ([section 4.9](#49-approval-hooks-and-command-policies)), and then your filters in registration order, the first one
  outermost. Any `IAuditSink` brings the audit filter, the chain sink of `AddHashChainedAudit` included, and any
  `IApprovalHook` brings the approval filter, the hook of `AddCallbackApproval` included, so both run before every filter
  of yours whatever the order of the calls. `AddOperationFilter<T>()` registers an implementation once and
  `RemoveOperationFilter<T>()` takes it out. A filter can also be registered directly as an `INetTillerOperationFilter`
  singleton.
- **Scope.** Filters are shared by every credential domain, called concurrently, and must keep per-call state in
  `DeviceOperationContext.Items` or in locals. The context carries the `Kind` (`SendCommand`, `SendCommands`,
  `SendConfig`, `GetConfig`, `TransferFile`, `TestConnection`, `Execute`, `DetectDeviceType`, `Open`), `Host`, `Port`,
  `DeviceType`, `Identity`, `DeviceKey`, `CredentialDomain` (the service key), `TransportName`, `CommandCount`, `Actor`
  (the `OperationActor` the client resolved for the call, or `null` for an anonymous caller, [section 4.10](#410-the-actor-of-a-call))
  and `ApprovalReasonCodes` (what the command policies want approved, [section 4.9](#49-approval-hooks-and-command-policies)).
  It carries no credential, no command text and no output, and a filter must not fetch them from anywhere else to log
  them.
- **What a filter does not see.** The commands of `ExecuteAsync` and of a leased session; see
  [section 4.6](#46-open-sessions-leases-and-capabilities). The batch and configuration steps and activities of the
  product run inside `ExecuteAsync`, so a filter sees them as the kind `Execute`
  ([section 4.9](#49-approval-hooks-and-command-policies), **The product's own steps and activities**). A rule that has to
  judge that text belongs in a session write gate, which is asked inside the session
  ([section 4.11](#411-the-session-write-gate)).
- **Audit.** To record what was done, register an audit sink instead of writing a filter that logs: it receives one event
  without free text for every operation, a refusal by your own filters included ([section 10.7](10-telemetry-and-logging.md#107-audit-events)).
- **Approval and command policy.** To approve or refuse an operation by the context (a change window, a ticket, a kill
  switch) register an approval hook, to judge the commands of a client call register a command policy, and to judge the exact
  text a session writes, wherever the session came from, register a session write gate; all three fail closed and refuse
  with a fixed message ([section 4.9](#49-approval-hooks-and-command-policies), [section 4.11](#411-the-session-write-gate)).
  A filter cannot judge a command: the context carries none.
- **Ready-made checks.** The optional governance packages ([section 4.15](04d-governance-packages.md#415-optional-governance-packages)) supply
  `AddCallbackApproval` (an approval hook, [section 4.18](04d-governance-packages.md#418-callback-approval)), `AddPolicyEngine` (a command policy
  and a session write gate, [section 4.16](04d-governance-packages.md#416-the-policy-engine)), `AddDangerousCommandLists` on the drivers scope (a
  command policy and a session write gate, [section 4.17](04d-governance-packages.md#417-dangerous-command-lists)) and `AddHashChainedAudit` (an
  audit sink, [section 4.19](04d-governance-packages.md#419-the-hash-chained-audit)).
- **Rate limits.** No filter is needed to limit how often a device is connected to: `AddTokenBucket`, `AddCircuitBreaker`
  and `AddLockoutGuard` of `NetTiller.Resilience` add connection guards, which judge each attempt to connect and not each
  operation ([section 4.20](04d-governance-packages.md#420-the-connection-guards-of-nettillerresilience)).

### 4.9 Approval hooks and command policies

Two seams in `GoldBull.NetTiller.Core.Governance` decide whether a call may go on, beside the operation filter
([section 4.8](#48-operation-filters)) and the audit sink ([section 10.7](10-telemetry-and-logging.md#107-audit-events)); a third, the session write gate,
judges the text a session writes ([section 4.11](#411-the-session-write-gate)). All are off until one is
registered, shared by every credential domain, kept once by type (the callback form of `AddCommandPolicy` is the exception: it adds one policy per call, see **Several policies** below), and **fail closed**: whatever goes wrong while deciding is a
denial. A denial by a hook, a policy or a gate is always a `DeviceUnsupportedException` (failure kind `Unsupported`, so there is no new failure kind and
the workflow and Durable Task layers classify it as before) whose message is fixed text with a **reason code** and
nothing else: never the host, a command, a line or a pattern. A denial is audited as `Denied`, with the reason code
([section 10.7](10-telemetry-and-logging.md#107-audit-events)); the refusal for an actor that could not be determined (`actor.failed`, [section 4.10](#410-the-actor-of-a-call)) is raised while the context of the call is made, before any audit path exists, and writes no event, like a refusal by the pre-flight.
A connection guard also fails closed, but it refuses a connect with other exception types
([section 4.12](#412-the-connection-guard)). The optional packages that implement these seams are listed in
[section 4.15](04d-governance-packages.md#415-optional-governance-packages).

| | Approval hook (`IApprovalHook`) | Command policy (`ICommandPolicy`) |
|---|---|---|
| Decides on | The context of the operation: `Kind`, `Host`, `DeviceType`, `CredentialDomain`, `Actor` and the rest of `DeviceOperationContext` (no command text) | The commands or configuration lines of the request, with a `PolicyContext`: the `Kind`, the device, the credential domain, the transport and the actor |
| Answers with | `ApprovalDecision`: allow, deny, or allow and confirm the reason codes under which a policy asked for approval | `CommandPolicyDecision`: allow, deny, or require approval |
| Asked | In the pipeline, in a filter that runs first among the filters, for **every** kind of operation | Before the pipeline, next to the pre-flight, for the members that send a command of the caller |
| A denial is | An audited operation (`Denied`, with the reason code) with a failed span | A refusal before the operation exists: no span, no filter and no hook, and one `Denied` audit event when a sink is registered; the refused call is a faulted task |
| Registered with | `AddApprovalHook<T>()`, `AddApprovalHook(hook)` | `AddCommandPolicy(Action<CommandPolicyOptions>)`, `AddCommandPolicy<T>()`, `AddCommandPolicy(policy)` |
| Bound | `NetTillerOptions.ApprovalTimeout` for each hook | None: a policy is synchronous and must not block |

```csharp
internal sealed class ChangeWindowHook(TimeProvider time) : IApprovalHook
{
    public ValueTask<ApprovalDecision> RequestAsync(DeviceOperationContext context, CancellationToken cancellationToken)
    {
        // Execute carries the batch and configuration steps of the product, so a change window that leaves it out leaves the workflow push open.
        bool write = context.Kind is DeviceOperationKind.SendConfig or DeviceOperationKind.TransferFile or DeviceOperationKind.Execute;
        bool open = time.GetUtcNow().Hour is >= 2 and < 4;
        return ValueTask.FromResult(write && !open ? ApprovalDecision.Deny("change-window.closed") : ApprovalDecision.Allow());
    }
}

services.AddNetTiller("NetTiller").UseSshProtocol("NetTiller:Ssh")
    .ConfigureGovernance(governance => governance
        .AddApprovalHook<ChangeWindowHook>()
        .AddCommandPolicy(policy =>
        {
            policy.AllowPatterns.Add("^(show|ping|traceroute) ");   // only read commands ...
            policy.DenyPatterns.Add("running-config.*password");     // ... and never this one (deny wins)
        }));
```

**Approval hook.**

- **Contract.** `ValueTask<ApprovalDecision> RequestAsync(DeviceOperationContext context, CancellationToken cancellationToken)`.
  The hook is a singleton, called concurrently, and decides on what the context holds. It sees every `DeviceOperationKind`,
  reads and probes included; `context.CredentialDomain` says which domain the call belongs to. A hook that wants to
  gate only writes tests `context.Kind`.
- **Position and order.** The pipeline is, outermost first: the telemetry filter, the audit filter (when an audit sink is
  registered), the approval filter (when a hook is registered), then the filters you registered in registration order. So a
  denied operation never reaches a slower filter of yours, and a denial is an audited operation with a failed span: the
  audit sink writes `Denied` with the reason code of the hook, no failure kind and no text of the reason. The hook runs before the device slot
  is requested and before any connection, so a denial opens nothing and holds nothing. The credentials are resolved before the pipeline, as for every operation.
  An upload that a session write gate has to admit is asked about by the approval filter before the first hook, so an approver
  is never asked about an upload that the gate refuses ([section 4.11](#411-the-session-write-gate)).
- **Several hooks.** Every hook is asked in registration order; the first denial wins and the hooks after it are not asked.
  A hook added through a keyed builder serves every domain, and a verb that is called from the builder of each domain and creates
  its hook anew each time registers it once.
- **Approving what a policy asked for.** A command policy can ask for approval instead of denying (**Asking for approval** below).
  The hook reads the reason codes in `context.ApprovalReasonCodes` (distinct, in the order the policies asked; empty when none did)
  and confirms those it approves with `ApprovalDecision.Approve(codes)`, which allows and fills `ApprovedReasonCodes`. The call
  goes on only when every hook allows it **and** every hook confirms every code asked: a code that one hook does not confirm is
  not approved, and a confirmed code that nobody asked for grants nothing. `ApprovalDecision.Allow()` confirms nothing, so a hook
  that allows everything cannot approve such a request, which is refused as an audited operation with
  `policy.approval-unconfirmed` (*The request needs an approval that no approval hook confirmed (reason code:
  policy.approval-unconfirmed). Nothing was sent to the device.*). A hook that adapts an external approval system must confirm
  exactly the codes that system approved and only codes it knows: echoing every code it is shown approves what nobody reviewed.
- **Fail closed.** A hook that throws (at once, or in its task), answers `null`, cancels itself, or has not answered within
  `ApprovalTimeout` denies: `approval.failed` and `approval.timeout`. The timeout is measured on the injected `TimeProvider`
  with a linked cancellation token, never on the wall clock, and each hook has the whole time (the worst case for *n* hooks is
  *n* times the timeout, so a caller's own timeout must allow for it). The token a hook receives is cancelled at the timeout and
  when the caller cancels, but a hook that ignores it is given up on all the same once it has returned its task, and what it
  returns or throws later is read and dropped. The timeout cannot interrupt a hook that blocks its calling thread before it
  returns the task (a blocking call, sync-over-async): nothing is forwarded to the device meanwhile, but the caller waits as long
  as the hook blocks, so a hook must return at once and do its I/O asynchronously. What the hook threw is never in the message,
  never chained and never logged (it may quote a host or a ticket).
- **Cancellation of the caller is not a denial.** If the caller cancels while a hook is deciding, the call ends with the
  `OperationCanceledException` it always did. A token that is already cancelled ends the call before the hook is asked.
  Only a fatal `OutOfMemoryException` is not caught.
- **Limits.** `ExecuteAsync` is one operation: the hook is asked once for the whole call, not for what the delegate does. What
  a caller does on an open session (`OpenAsync`) is not asked at all; the hook sees the open ([section 4.6](#46-open-sessions-leases-and-capabilities)).
  The batch and configuration steps of the product are such a call: they reach the hook as the kind `Execute` with a
  `CommandCount` of 0 (**The product's own steps and activities**, below). A rule that has to reach what those calls write belongs
  in a session write gate ([section 4.11](#411-the-session-write-gate)).

**Command policy.**

- **Contract.** `CommandPolicyDecision Evaluate(PolicyContext context, IReadOnlyList<string> commands)`: synchronous, no
  device. The commands are single lines of printable text; the list is empty for a batch or a configuration send
  with no line (and no chosen configuration mode command), and the policy is asked then too, because it may refuse a kind as a whole.
  There is no adapter for another signature: a policy of your own takes the context.
- **What a policy sees.** The `PolicyContext` is an immutable record, built once for each call, after the
  target is resolved and the request has passed the pre-flight and before the credentials are looked up, so it holds no credential and no command
  text. It carries `Kind` (the client member), `Host` and `Port` (the ones the connection will use), `DeviceType` (the registry key
  of the platform, for example `cisco_ios`), `Identity` and `DeviceKey` of the device, `CredentialDomain`, `TransportName`,
  `CommandCount`, `Actor` and `ApprovedReasonCodes` (empty when a policy is asked, because the approval comes later; the write gate of the same call sees the approved codes). That is what a rule needs to treat a platform, a site, a credential domain or a caller differently; the
  reference policy judges the text alone and ignores it. The actor is asserted by the caller and not verified ([section 4.10](#410-the-actor-of-a-call)),
  so a rule on a role is as strong as the code that names the actor. Create a context with an object initializer, never
  positionally: members are added over time, and `with` derives a variation in a test. `ToString` prints the kind and the device type only.
- **Where it is asked.** In `NetTillerClient`, **right next to the pre-flight** and before the credentials, the filters, the
  hooks, the lease and the connection, for: `SendCommandAsync` (`SendCommand`, one command), `SendCommandsAsync`
  (`SendCommands`), `SendConfigAsync` (`SendConfig`, the lines, preceded by the `ConfigOptions.ConfigModeCommand` the caller
  chose when `EnterConfigMode` is on, because that command is the first text typed to the device) and `GetConfigAsync` when the
  caller chose the command (`ConfigRetrievalOptions.Command`, kind `GetConfig`; the built-in command of a platform is not the
  caller's and is not shown, and neither is the command that enters configuration mode when the caller chose none).
  So a denied command opens no connection, takes no lease, reaches no filter or hook, and is in no log line: the
  context of an operation deliberately holds no command text, and the policy is the one place before the session that sees it (the
  session write gate sees the exact text inside the session, [section 4.11](#411-the-session-write-gate)). The refusal is
  audited all the same: when a sink is registered, the client writes one `Denied` event for the refused request (the reason
  code, the device, the actor and no command text) before the refusal reaches the caller, so the refused call is a faulted
  task and not a synchronous throw, and a sink that fails never changes the refusal. A malformed
  request (a line break inside a command, a null command) is refused by the pre-flight first and the policy never sees it, and
  writes no event.
- **Reference policy** (`AddCommandPolicy(Action<CommandPolicyOptions>)`):
  - **Semantics.** Each command is judged alone, and one command that fails denies the whole request before anything is
    sent. A command matching any `DenyPatterns` entry is denied (`policy.denied`). Otherwise an empty `AllowPatterns` allows
    everything (*deny-list mode*), while a non-empty one allows only a command that matches one of its entries
    (*allow-list mode*; any other is denied with `policy.not-allowed`). **Deny wins over allow.**
  - **Matching.** A pattern is *searched* for anywhere in the command, so anchor it with `^` and `$` to match the whole
    command (`^show ` allows commands that start with `show `; the unanchored `show` also matches `configure terminal ; show`).
    Spaces and tabs around the command are trimmed first, so a leading blank cannot slip past an anchored pattern. Matching
    ignores case and uses the invariant culture unless `IgnoreCase` is `false`.
  - **Linear time.** Patterns run on the linear-time engine (`RegexOptions.NonBacktracking`), so a crafted command cannot make
    one run long. A pattern the engine cannot run (a lookaround, a back reference, an atomic group, a conditional) is refused;
    there is no fallback to the backtracking engine.
  - **Checked when added.** The callback runs at once and the patterns are compiled in the `AddCommandPolicy` call. A pattern
    that is null, empty or white space, has more than 1024 characters (the bound of the configuration rules, [section 5](05-configuration-utilities.md#5-configuration-utilities)),
    is not a regular expression, or is not runnable on the linear-time engine is refused with an `ArgumentException` whose
    message is fixed text that never repeats the pattern (a pattern can name a host or a secret) and has no inner exception;
    nothing is registered. A later change to the lists changes nothing.
- **Your own policy.** `AddCommandPolicy<T>()` or `AddCommandPolicy(policy)`; one of each type is kept. It sees the
  configuration lines exactly as the caller wrote them, and these can hold secrets: it must not log them.
- **Several policies.** They are asked in registration order, **all must allow**, and the first denial wins. Each call of the
  callback form adds one more policy (two calls with different patterns are the intersection of the two).
- **Asking for approval.** `CommandPolicyDecision.RequireApproval(reasonCode)` (default code `policy.approval-required`) is
  neither an allowance nor a refusal by itself. It sets `RequiresApproval`, and a decision with that flag is never `Allowed`,
  whatever order the two members were set in, so a reader that does not know the flag refuses it. It does not stop the chain:
  the later policies are still asked and a denial still wins. When none denies, the client notes the distinct codes on
  `DeviceOperationContext.ApprovalReasonCodes`, and the approval hooks must confirm them (above). With no approval hook
  registered the request is refused next to the pre-flight with `policy.approval-unavailable` (*The request needs an approval
  and no approval hook is registered (reason code: policy.approval-unavailable). Nothing was sent to the device.*). Once the
  hooks have confirmed, the codes are on `PolicyContext.ApprovedReasonCodes` for the write gates of the same call. A session
  that is reused shows the next call neither the requested nor the approved codes of the earlier one.
- **The list is copied.** `SendCommandsAsync` and `SendConfigAsync` copy the caller's list when the call starts, and the
  checks, the policies and the send all use the copy, so a caller that changes its list while a hook holds the approval changes
  nothing that is sent.
- **Fail closed.** A policy that throws, or answers `null`, denies with `policy.failed`; what it threw is neither in the
  message nor chained, because it may quote the command. Only a fatal `OutOfMemoryException` is not caught.
- **The limit.** A policy is asked only about the four client members named above. A caller-defined operation (`ExecuteAsync`)
  and the commands a caller sends on an open session (`OpenAsync`) do not pass it, and neither do the lines the engine adds itself
  (the commit, the save, the exit of a mode, the built-in command that enters configuration mode) nor a file transfer; the exact
  text of those paths is judged by a session write gate, which sits in the session
  ([section 4.11](#411-the-session-write-gate)). `NetTiller.Core` ships the contracts and the reference policy; the policy engine and
  the dangerous command lists of the optional packages each register a policy **and** a write gate over the same rules, so the
  rules also reach `ExecuteAsync`, a leased session and the steps and activities of the product (the engine's also an upload
  request; [section 4.15](04d-governance-packages.md#415-optional-governance-packages)). A policy judges text, so it is not an authorization system (a device
  accepts abbreviations and aliases a pattern may not expect): keep the authorization of the device (AAA, command sets) in force.
- **The product's own steps and activities.** The workflow steps and the Durable Task activities `Command/SendBatch` and
  `Config/Send` run everything they send (the batch, or the guard, the lines and the rollback) inside `ExecuteAsync`, and so
  do the workflows and orchestrations built on them: `Device/RunCommands`, `Fleet/RunCommands`, `Config/Push`, `Fleet/Push`
  and `Port/Down`. For these calls **the command policy is never asked**, and an approval hook and an audit sink see the kind
  `Execute` with a `CommandCount` of 0, not `SendCommands` or `SendConfig`. The steps that use the typed members of the client
  are governed as described above: `Command/Send` (`SendCommand`), `Config/Save` and `Config/Commit` (`SendConfig` with no
  line), `Config/Get`, the file steps, `Connection/Test` and `Device/Detect`. So with `DenyPatterns` holding `^reload`,
  `Command/Send` of `reload` is refused with `policy.denied` and `Command/SendBatch` of `reload` is not, and a hook that gates
  only `SendConfig` and `TransferFile` lets the workflow push through. A change window or a read-only mode that must cover
  the product's own steps gates `Execute` too (as `ChangeWindowHook` does, which then gates the read-only batches as well) and
  accepts that it cannot tell a read from a write there. A rule that has to judge what the steps type belongs in a session write
  gate: every session the client opens carries the gates of the container, so the batch, the guard, the lines and the rollback of
  these steps pass the gate at the session entries they use, with the kind, the text and the context of the call, and no change
  to the steps is needed ([section 4.11](#411-the-session-write-gate)).

**Reason codes.** A code is 1 to 64 characters of lowercase ASCII letters and digits, starting with a letter, with a single
`.`, `-` or `_` between two runs of them (`change-window.closed`, `ticket_missing`); a code outside that grammar is refused
with an `ArgumentException` when the decision is created, so a hook or a policy cannot put free text into a refusal by
accident. The refusal reads *The operation was refused by the approval hook (reason code: `code`). Nothing was sent to the
device.* for a hook, *The request was refused by the command policy (reason code: `code`). Nothing was sent to the device.*
for a policy, and *The write was refused by the session write gate (reason code: `code`). None of its text was written to the device.*
for a gate ([section 4.11](#411-the-session-write-gate) gives the other texts of a gate, for a write refused after earlier ones).

| Code | From | Meaning |
|---|---|---|
| `approval.allowed`, `approval.denied` | `ApprovalDecision.Allow()`, `Deny()` | The defaults of the two helpers; a hook usually names its own code |
| `approval.timeout` | The client | The hook did not answer within `ApprovalTimeout` |
| `approval.failed` | The client | The hook threw, answered `null`, or cancelled itself |
| `policy.allowed`, `policy.denied` | `CommandPolicyDecision.Allow()`, `Deny()`; the reference policy | A command matched a deny pattern (`policy.denied`) |
| `policy.not-allowed` | The reference policy | Allow-list mode, and the command matched no allow pattern |
| `policy.failed` | The client | The policy threw or answered `null` |
| `policy.approval-required` | `CommandPolicyDecision.RequireApproval()`; a require-approval rule of the policy engine that names no code | A request for approval, not a refusal |
| `policy.approval-unavailable` | The client | A policy asked for approval and no approval hook is registered |
| `policy.approval-unconfirmed` | The client | A hook allowed the call but not every code asked was confirmed by every hook |
| `governance.timeout` | The client | A session write gate or a connection guard did not answer within `GovernanceCallTimeout` ([section 4.11](#411-the-session-write-gate)) |
| `gate.failed` | The client | A session write gate threw or answered `null` ([section 4.11](#411-the-session-write-gate)) |
| `actor.failed` | The client | The `IActorProvider` threw; the refusal reads *The actor of the request could not be determined (reason code: actor.failed). Nothing was sent to the device.* It is raised before the pipeline and writes no audit event ([section 4.10](#410-the-actor-of-a-call)) |
| `guard.failed` | The client | A connection guard threw or answered `null`; this one is a refusal of a connect and not a denial ([section 4.12](#412-the-connection-guard)) |

The optional packages add codes of their own, with the same grammar:

| Code | Package | Meaning |
|---|---|---|
| The code of the rule, or `policy.denied` / `policy.approval-required` | Policy engine ([4.16](04d-governance-packages.md#416-the-policy-engine)) | A rule denied, or asked for approval |
| `policy.approval-mixed` | Policy engine | The commands of one request need approval under different codes |
| `policy.approval-not-granted` | Policy engine (write gate) | A write needs approval under a code that was not approved for the call |
| `policy.timeout` | Policy engine | A rule pattern did not finish within `MatchTimeout` |
| `deny-list.dangerous-command` | Dangerous command lists ([4.17](04d-governance-packages.md#417-dangerous-command-lists)) | A command is on the list of the platform |
| `ratelimit.exhausted`, `ratelimit.saturated`, `ratelimit.failed` | Token bucket ([4.20](04d-governance-packages.md#420-the-connection-guards-of-nettillerresilience)) | A refusal of a connect |
| `circuit-breaker.open` | Circuit breaker | A refusal of a connect |
| `lockout.active` | Lockout guard | A refusal of a connect (`ConnectionRefusal.LockedOut`) |

The codes of the guards are refusals of a connect and not denials: they come as a `DeviceBusyException` or a
`DeviceAuthenticationException` ([section 4.12](#412-the-connection-guard)).

**What is logged.** A denial logs nothing: it is the exception, the `Denied` audit event and, for a hook, the failed span, and none of
them carries a command, a pattern, a host value or the text of a hook. The exception is a gate or guard call that exceeds
`GovernanceCallTimeout`, which logs the Warning 11020 ([section 10.3](10-telemetry-and-logging.md#103-logging)).

### 4.10 The actor of a call

Governance needs to know who is asking: a policy that treats an operator and a viewer differently, an audit event that says who
made the call. The **actor** is the identity and the roles that a caller asserts for a call. It is **asserted, not verified**:
NetTiller takes it from the caller, from an ambient scope or from the host, and does not check it, so a rule on a role is as
strong as the code that names the actor, and authorization stays with the host and the device.

`OperationActor` (namespace `GoldBull.NetTiller.Core.Governance`) is an immutable record built with `new OperationActor(id, roles)`:

| Member | Meaning |
|---|---|
| `Id` | The identity of the caller, for example a user name or the name of a service account. 1 to 128 UTF-16 code units (a character outside the basic plane counts as two) |
| `Roles` | The roles the caller asserts, in the order given; each 1 to 64 code units, at most 16, copied when the actor is created. Empty when none |

The text of an actor ends up in places that must stay free of free text (the audit event), so it is bounded and checked **when the
actor is created**: no control character, no format character (a zero-width or bidirectional control, which can make two
identities look alike or reorder a log line), no private-use character, no line or paragraph separator, no surrogate without its
partner, and no white space at either end of the identity or of a role. Letters of any script and characters outside the basic
plane are accepted, but a text that needs a zero-width joiner or non-joiner (some Persian and Indic words, emoji sequences) is
refused with the other format characters. A value outside these rules is refused with an `ArgumentException` whose message is
fixed text that never repeats the value (a `null` identity is an `ArgumentNullException`). Two actors are equal when their
identities are equal and their roles are equal in the same order, by ordinal comparison, so the case matters; that is what keeps
the equality of a `DeviceTarget` that carries an actor meaningful. `ToString` prints the identity only.

**Where the actor comes from.** The client resolves it **once for each call**, after the target is resolved and the request has passed the pre-flight, before
the credentials are looked up and before the policies are asked (a request that the pre-flight refuses never asks the provider). The first source that has an actor wins and the later ones are
not asked:

1. `DeviceTarget.Actor`, an init-only member of the target (in-process data like `Credentials`, never serialized by the workflow layer).
2. The ambient `ActorScope`: `ActorScope.Begin(actor)` makes the actor the current one for the code that runs inside the scope,
   including the code it awaits and the tasks it starts; `ActorScope.Current` reads it. Scopes nest, the innermost one is current,
   and disposing it makes the nearest scope that is still open current again. The scope lives in an `AsyncLocal`, so start it in
   the method that makes the call, or in one of its callers, and dispose it there with a `using`: a value set inside an `async`
   method that has already returned to its caller is not visible to that caller. A task that is not awaited keeps the actor it
   started with, and a call that begins after the scope ended sees none. The scope does not cross a process or a worker boundary.
3. The `IActorProvider` of the container (`UseActorProvider<T>()` or `UseActorProvider(provider)` on the builder, one for the
   container, shared by every credential domain): `OperationActor? GetActor()`. It is asked only when the target and the scope
   name nobody.

With none of them the actor is `null`: the caller is anonymous (a policy may still refuse anonymous callers).

```csharp
// A host that knows the caller: the provider reads the identity and the roles of the current request.
internal sealed class RequestActorProvider(IHttpContextAccessor accessor) : IActorProvider
{
    public OperationActor? GetActor() =>
        accessor.HttpContext?.User is { Identity.Name: { Length: > 0 } name } user
            ? new OperationActor(name, user.FindAll("role").Select(static claim => claim.Value))   // the roles are the claims of the caller
            : null;
}

services.AddNetTiller("NetTiller").UseSshProtocol("NetTiller:Ssh").UseActorProvider<RequestActorProvider>();

// Code that holds the identity itself names it for the calls it makes.
using (ActorScope.Begin(new OperationActor("ops-bot", ["operator"])))
{
    await client.SendCommandAsync(target, "show version", cancellationToken: ct);
}

// Or on one target.
DeviceTarget target = new("core-sw1.example.net") { Actor = new OperationActor("alice", ["viewer"]) };
```

**The provider.** It is a singleton that is called from any thread and on the path of every operation, so it must be safe for
concurrent calls, synchronous, and must not block. Returning `null` means the caller is anonymous. A provider that **throws**
fails the call, before anything is opened: the client refuses the request with a `DeviceUnsupportedException` whose message is
fixed text with the reason code `actor.failed` (*The actor of the request could not be determined (reason code: actor.failed).
Nothing was sent to the device.*), and what the provider threw is neither chained nor logged, because it may quote a name or a
token. The refusal is raised while the context of the call is made, before the policies and the pipeline, so it writes no audit event. Every member of the client asks, not only those that send a command of the caller, as soon as the request has passed the pre-flight (a malformed request is refused first and never asks the provider): a command, a batch (an empty one too),
a configuration send or read, a caller-defined operation, the detection of the device type, the opening of a session, a file
transfer and the health probe `TestConnectionAsync`. A provider that cannot answer outside a request, because it reads the
identity of the current request, therefore refuses an empty batch like any other call, and makes a health probe throw a
`DeviceUnsupportedException` instead of returning a failed probe result.

**Where the actor travels.** The one resolved actor is on the `DeviceOperationContext` of the call (`Actor`), so the approval
hooks and the filters see it; on the `PolicyContext` that the command policies receive and that the session write gate and the
connection guard are given as the operation of the call; and in the audit event as `Actor`, the identity only (the roles are not
recorded, [section 10.7](10-telemetry-and-logging.md#107-audit-events)). Every policy, hook and filter of one call sees the same actor.

**The product's own steps and activities** carry no caller identity on their requests, and neither the workflow engine nor the
Durable Task Framework hands one to the worker that runs them, so they are attributed only through the provider: one that returns
a constant identity of the worker, or one that looks the caller up where the step runs. `ActorScope` and `DeviceTarget.Actor` do
not reach a step that runs later on another worker.

### 4.11 The session write gate

A command policy ([section 4.9](#49-approval-hooks-and-command-policies)) judges the text of a client call before the call starts.
It cannot judge what a caller types on a session it holds (`ExecuteAsync`, `OpenAsync`), and the batch and configuration steps
and activities of the product run inside `ExecuteAsync`, so no policy is asked for them. An `ISessionWriteGate` closes that
gap at the one place that knows the exact text: **the session**. It is asked before the session writes text of its caller, so a
read-only mode, a deny list of dangerous commands or a change window can also cover a leased session and the steps of the product,
with no change to either.

**Whose text it is.** Every write of a session has an *origin*, decided where the text enters the session, by the member that
the caller invoked, and carried with the write down to the one place that writes to the transport. The origin is internal to
the engine (there is no public type for it); what a host sees is its effect, and the rule is simple: **a gate is asked about
the text of the caller, and about nothing the engine writes by itself.** A scan of the sources of `NetTiller.Core`
(`SessionWriteSourceScanTests`) keeps every write on that one path: only the session context writes to the transport that a
session holds, and only the members that receive text from a caller name the origin of a caller.

| Origin | Text |
|---|---|
| The caller | A command (`SendCommandAsync`, or the command a caller names for a configuration read), a configuration line, the configuration-mode command the caller chose, raw text passed to `WriteAsync`, and the two device-changing steps the engine takes for the caller: a commit and the save of a send. The client also asks about the request of an upload (below) |
| The engine | The login and the enable secret, the Enter that opens the session or finds the prompt, the lines of a driver hook, the built-in command that enters configuration mode and the lines that leave a mode, the answers to a pager or a question, the probes of detection, the logout, the commands of a file transfer, and the default command of a configuration retrieval |

A driver hook writes through the driver surface, which is always engine text. A text that a caller chose and that a hook places on
a line (the configuration-mode command, the comment of a commit) is therefore judged where the caller hands it to the session,
as a write of its own, before the engine writes it.

**What is asked.** The gate is asked at every entry of `DeviceSession` that hands text of the caller to the device, **before**
anything is written for the entry and before the clock of the operation starts (the time a gate takes is not part of the
duration of a command):

| Entry | `WriteKind` (value) | Text |
|---|---|---|
| `SendCommandAsync`; a configuration read with a command of the caller | `Command` (0) | The command, without white space at its end while `CommandOptions.AppendEnter` is on (the default), verbatim when it is off |
| The lines of `SendConfigAsync` | `ConfigLine` (1) | The line, without white space at its end |
| The configuration-mode command the caller chose (`ConfigOptions.ConfigModeCommand`, or the argument of `EnterConfigModeAsync`) | `ConfigModeCommand` (2) | The command, without white space at its end |
| `CommitAsync`; the commit of a send with `CommitAfter` | `Commit` (3) | The comment of the commit, or empty |
| `WriteAsync` | `Raw` (4) | The text exactly as it will reach the device |
| The save of a send with `SaveAfter` | `Save` (5) | Empty |
| An upload: `TransferFileAsync` with the direction `Put` (asked by the client, not by a session) | `FileTransfer` (6) | `Put <remote path>` |

The text is what the session writes, without the line terminator that the engine appends (it depends on the platform and the
transport, and the engine does not show it), so a gate that judges the text judges what reaches the device; a gate cannot match on wire
bytes. The numeric values are fixed. `WriteKind` is separate from `DeviceOperationKind` on purpose: the batch and
configuration steps run as one caller-defined operation (`Execute`) that counts no command, so the kind of the operation cannot
tell a command from a configuration line, and a gate that lets only reads through needs to.

**Uploads.** An upload changes the device, so the client asks the gate about it once for the call, with one write of the kind
`FileTransfer` and the text `Put <remote path>`; a download is never asked about. The path is the file system and the path joined
when the plan of the request names a file system (the request or its path gives one); otherwise it is the `RemotePath` as the
caller wrote it. The gate is asked before the device slot is taken: with an approval hook registered, by the approval filter
before the first hook, so an approver is never asked about an upload that the gate refuses (the plugin filters run after the
approval filter); without a hook, when the operation starts, after the plugin filters. A refusal is asked again on every attempt,
so a filter that retries the call cannot slip past it, and it is recorded once, as a `Denied` audit event. An allowance covers the
whole transfer: the commands that carry it out (existence, hash and free-space checks, staging, the final move, the deletes) are
engine text. The hooks have not answered when the gate is asked, so `PolicyContext.ApprovedReasonCodes` is empty for an upload.

**What is not asked (ungated).** The text the engine writes by itself: the login, the enable secret, the pager keys, the Enter,
the built-in command that enters configuration mode, the lines that leave a mode, the probes of detection, the logout, the
secrets, **the default command of a configuration retrieval** (a gate that denies everything must not break `GetConfigAsync`),
**the commands that carry out a file transfer** (the upload request itself is asked, above) and a download. The limits below are
by design, and a host that needs them closed closes them itself:

- *The text of an upload.* It is not canonicalised (`..`, `//`, `/./` and the case of letters stay as written), and it does not
  always name the file the device writes. A relative Linux path that names no file system stays `Put <path>` while the device writes
  it under the default directory `/var/tmp`, so a rule on `Put /var/tmp/` does not match it, and a Cisco file system that is
  detected on the device is unknown before the connection, so one file can reach the gate under two texts. A prefix rule has to
  allow for the forms a caller can use.
- *The file channel.* The bytes of a transfer go over a channel of their own (SCP, for example) that is not a session, so only the
  upload request passes the gate.
- *Raw capability channels.* The transport handed to a capability provider (`DeviceCapabilityContext.DeviceTransport`) is
  host-trusted code that opens channels on the connection behind it (an SSH exec channel, a file channel), and what such a
  channel carries is not written by the session, so it has no origin and no gate.
- *The details of a commit.* The text of a `Commit` write is the comment. What else the commit does is given in
  `GatedWrite.Commit` (below) only as far as the code that commits fills it in.

A session that was built by hand (`DeviceSession.CreateAsync`) is governed only when its author sets
`DeviceConnectionOptions.WriteGate`; a session that the client opens always carries the gate of its container.

**A configuration send: the whole list first, then each line.** The gate is asked about **the whole list** before the first
line is written: the configuration-mode command of the caller, every line, the commit when the send commits (text: its comment)
and the save when it saves, in the order the session would write them, as one request. A line that is denied therefore leaves the
device untouched, and no line, not even the configuration-mode command, reaches it. A send with no line, no configuration-mode
command of the caller, no commit and no save writes only engine text, so there is nothing to judge and the gate is not asked
(a request holds at least one write). The gate is then asked about **each line again as it is written**, as the last guard
behind the pre-check, which matters for a gate that decides on state (a budget of writes, a change window that closes). A denial
at that point is reported after the session has left configuration mode and, where the send asked for it, discarded the
candidate; the lines before it stay written (`ConfigLinesSent`) unless that cleanup discarded them. The refused line was never
written, so it counts as no commit even when it reads like one. The exception says what is left on the device (below), and its
`DeviceStateImpact` is what a rejected line on the same platform would report (`None` for the first line, otherwise what the
driver says the device still holds of the lines before it). When that cleanup fails, the session no longer vouches for the shell.

**Fail closed.** A gate that **throws** or **answers `null`** denies the write with the reason code `gate.failed`; what it threw is
neither in the message nor chained, because it may quote the text. A fatal `OutOfMemoryException` is not caught. The **cancellation
of the caller is never a denial**: it reaches the caller as the `OperationCanceledException` it is, and a gate that cancels itself
while the caller has not is a gate that failed and denies. A denial reaches the caller as a `DeviceUnsupportedException` (failure
kind `Unsupported`) whose message is fixed text with the reason code and nothing else, and **the session stays usable** with its
shell state still known. There are four texts:

> The write was refused by the session write gate (reason code: `code`). None of its text was written to the device.

> A configuration line was refused by the session write gate (reason code: `code`). The lines before it had been written to the device, but the cleanup of the send left the device without any of them, so nothing of this send is applied.

> A configuration line was refused by the session write gate (reason code: `code`). The lines before it had already been written to the device, so the change may be partly applied: read the device configuration before retrying it or rolling it back.

> A command was refused by the session write gate (reason code: `code`). The commands before it in the same batch had already run on the device, so the device may have changed: read its state before repeating the batch.

| Text | When | `DeviceStateImpact` |
|---|---|---|
| First | Nothing of the refused write, and no earlier line of its send, reached the device | `None` |
| Second | A configuration line after earlier lines, and the cleanup left none of them on the device | `None` |
| Third | A configuration line after earlier lines that may remain | `Changed` or `Unknown` |
| Fourth | A command refused after commands of the caller, or anything that changes the device, ran on the session in the same operation | `Unknown` |

The note behind the fourth text is made by commands of the caller and by whatever changes the device (a configuration line,
a commit, a save, a raw write, a command of a file transfer that changes the device), so a command refused after any of them
reports `Unknown`. A refused configuration line, commit, save, raw write or configuration-mode command reports only what its
own send wrote, so what ran before it never makes it `Unknown`. The note belongs to the session instance and is cleared when an
operation of the client begins on it, so a pooled session starts clean.

**Several gates, and the wait.** Gates are asked in registration order, all must allow, and the first denial wins and stops the
chain; the container hands the sessions one composite when more than one is registered. The wait for a gate ends at the
cancellation of the caller even when the gate does not observe its token (the gate is abandoned and a failure it ends with later
is read and dropped). By default **the engine sets no time bound of its own**: a gate that hangs while the caller never cancels
holds the write, and with it the session and the device slot. A gate must be quick and must not block its calling thread. It
receives texts that can hold a secret and must not log them.

**A time bound for gates and guards.** `NetTillerOptions.GovernanceCallTimeout` bounds every `ISessionWriteGate.EvaluateAsync` and
`IConnectionGuard.EvaluateAsync` call that the clients of a credential domain make. It is off (`null`) by default; when set it is
at least one millisecond and at most `int.MaxValue` milliseconds. Each call, so each gate of a chain, has the whole time, measured
on the `TimeProvider` of the client with a timer armed immediately before the gate or guard is called. A call that has not answered
when it expires is abandoned (its late answer or failure is ignored) and refused, failing closed, with the reason code
`governance.timeout`:

- a write that a gate has not judged is not made, and the refusal is audited as `Denied` with that code;
- an attempt that a guard has not judged is not connected: it is a `DeviceBusyException` like any other refusal by a guard, and is
  audited as `Failed` with the failure kind `DeviceBusy` and no reason code ([section 4.12](#412-the-connection-guard)).

One Warning is logged for each expiry (11020 `GovernanceCallTimedOut`, [section 10.3](10-telemetry-and-logging.md#103-logging)), and the cancellation of the
caller wins over the expiry. The bound cannot interrupt a gate or guard that blocks its calling thread: it cannot be abandoned
while it blocks, and an answer it then returns as already completed is taken, so it must return at once and do its I/O
asynchronously. It does not bound `IConnectionGuard.ObserveAsync` (that has `SessionCloseTimeout`), and a session that was built
by hand and given a gate is not under it. Keep the value above what a healthy gate or guard needs, including one that asks a
remote policy service.

**What a gate is given.** `WriteGateRequest` is a sealed class with init-only members (not positional, so a member can be added
without breaking a gate); `GatedWrite` is a `readonly record struct` (a long list allocates one array and no object per line). Both
print nothing but their type or kind, because the text can carry a secret.

| Member | Meaning |
|---|---|
| `WriteGateRequest.Writes` | The pending writes, at least one, in the order the session writes them (`IReadOnlyList<GatedWrite>`): one for a command, a raw write, the configuration-mode command or a commit; the whole list for the pre-check of a send; one line for the last guard; one for an upload |
| `WriteGateRequest.DeviceType` | The registry key of the platform, for example `cisco_ios`. Always set |
| `WriteGateRequest.Operation` | The `PolicyContext` of the client call that the session is serving (device, credential domain, actor, approved reason codes), whatever its kind, `Execute` and the opening of a session included; `null` when no client call is running on the session, as for a hand-built one. A gate must not take a missing operation for a denial or for an approval on its own: whether an unattributed write is allowed is the rule of the host |
| `GatedWrite.Kind`, `GatedWrite.Text` | What the write is and the text, as the table above describes; `Text` is never `null` |
| `GatedWrite.Commit` | A `CommitDetail?` with what a commit does beyond its comment; `null` for every other kind of write and for a commit that has nothing to say |

`CommitDetail` is a record with `Label`, `Replace`, `Confirmed` (a trial commit; also true whenever `ConfirmDelay` is set),
`ConfirmDelay` and `PartialScope` (the parts of a partial commit; empty when there is none). Two details are equal when all five
are, and `ToString` prints the type name only. `CommitAsync` passes the `ConfirmDelay` of its `CommitRequest`; the commit options
of the drivers fill the rest (IOS XR: label, replace and confirm time; Junos: trial and its delay; PAN-OS: the partial scope).
The commit of a send with `CommitAfter` carries no detail.

**A refusal is audited.** The session notes the reason code of a refusal on the operation of the call, and the audit records the
call as `Denied` with that code once, whatever came of the call afterwards: a step of the product that catches the refusal of one
write and goes on still leaves a `Denied` event. A refusal after a lease from `OpenAsync` was handed out is not audited: the
event of the opening was written when `OpenAsync` returned the lease ([section 10.7](10-telemetry-and-logging.md#107-audit-events)).

```csharp
// A read-only mode for every session: only show commands pass, on a client call, on a leased session and inside the steps.
internal sealed class ReadOnlyGate : ISessionWriteGate
{
    public ValueTask<CommandPolicyDecision> EvaluateAsync(WriteGateRequest request, CancellationToken cancellationToken)
    {
        foreach (GatedWrite write in request.Writes)
        {
            bool read = write.Kind == WriteKind.Command && write.Text.StartsWith("show ", StringComparison.OrdinalIgnoreCase);
            if (!read)
            {
                return ValueTask.FromResult(CommandPolicyDecision.Deny("mode.read-only"));
            }
        }

        return ValueTask.FromResult(CommandPolicyDecision.Allow());
    }
}

services.AddNetTiller("NetTiller").UseSshProtocol("NetTiller:Ssh")
    .ConfigureGovernance(governance => governance.AddSessionWriteGate<ReadOnlyGate>());
```

**Registering.** `AddSessionWriteGate<T>()` and `AddSessionWriteGate(gate)` on `IGovernanceBuilder`, and `RemoveSessionWriteGate<T>()` and
`RemoveSessionWriteGate(gate)`. It is **opt-in**: no gate is registered by default, a container without one asks nothing, and
`NetTiller.Core` ships the contract and no gate (the sample has one, `LoopbackWriteGate`). The policy engine and the dangerous
command lists of the optional packages register a gate of their own with their verbs ([section 4.15](04d-governance-packages.md#415-optional-governance-packages));
such a gate is an internal type, so a host does not hand it to `DeviceConnectionOptions.WriteGate` and cannot name it in
`RemoveSessionWriteGate<T>`. A gate is a singleton shared by every credential domain and by all callers, so it must be safe for
concurrent calls; it is kept once by type, whichever overload and whichever builder added it, and the verb records itself on the
`governance` seam for the whole container under the owner of NetTiller.Core, with the key `session-write-gate.<type name>`; a call
from the builder of a credential domain is information that it applies to every domain. Removing a gate that is not there is
information, not a problem.

**A gate judges text; it is not authorization.** A device accepts abbreviations and aliases that a rule may not expect, and raw
writes can be split below any text rule, so keep the authorization of the device (AAA, command sets) in force.
**A dry run goes through the gate** exactly as a real send does
([section 4.13](#413-dry-run)). The session write gate scenarios of `NetTiller.TestKit` check the contract above for any
implementation, and the scenarios of `NetTiller.Testing` do the same for an audit sink, an approval hook and a command policy
([section 13.2](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/testing.md#132-test-doubles-nettillertestkit-and-testnettillercoretestdoubles)).

### 4.12 The connection guard

An `IConnectionGuard` decides, for **every attempt to connect** to a device, whether the attempt may be made, and learns how it
ended: the plug-in point for a rate limit, a circuit breaker or a **lockout guard** that stops a wrong password from being tried
again and again until the account is locked. The operation filter, the approval hook and the command policy judge a call; a guard
judges an attempt, so with a connect retry policy in force ([section 4.7](#47-connect-retry-and-the-session-pool); `NetTiller.Core`
alone makes one attempt) it is asked once for each repeat of one call.

**Where it is asked.** In the client, at the places where it opens a connection, **after it has taken the lease of the device and
before the transport is created**: the connect of every call (commands, configuration, reads, caller-defined operations,
detections, probes and the sessions that a caller holds open), the shell of a file transfer, and the connection that carries its
bytes (the file channel). A transfer on a platform that carries the file channel on the connection of the shell opens one
connection only, because an exec channel on an open connection is not a connect. The guard is placed in the client and not in
the session factory, so it also guards a factory that the application replaced and a factory of a test. A session that a caller
builds by hand is not a connect of the client and is not guarded, and a session that the pool hands out again is not a connect
either.

**What a guard is given.** `ConnectionAttempt` (a sealed class with init-only members) carries:

| Member | Meaning |
|---|---|
| `Operation` | The `PolicyContext` of the call: the device (`Identity`, `DeviceKey`, `Host`, `Port`), the `DeviceType`, the `CredentialDomain`, the kind of call (probes and detections included) and the `Actor` |
| `Number`, `MaxAttempts` | The number of the attempt from 1, and the most the connect retry allows (1 when the connect is not repeated) |
| `Purpose` | `ConnectionPurpose.Session` (a session with a shell: the commands of a call, a probe, a detection, a lease a caller holds, the shell of a transfer) or `FileChannel` (the connection that carries the bytes of a transfer; a guard that counts connections tells the two apart) |
| `CredentialFingerprint` | An opaque text that lets a guard tell credentials apart without seeing them |

The fingerprint is a keyed hash of the user name, the password, the enable secret, the private key, the path of a private key file
and its passphrase, made by the same recipe as the hash that tells the credentials of a pooled session apart, but under a key of
its own, and it is computed whether or not the client keeps a session pool. The key is random, held in memory and shared by every
credential domain of the process, and it never leaves it: equal credentials give equal fingerprints in every domain for as long as
the process runs, a changed secret gives another one, and the text cannot be matched to a password offline. A key file that is
replaced in place keeps its path and so its fingerprint. The fingerprint is not stable across restarts, so a guard keeps it in
memory or hashes it again before it stores it, and it must not log it. The type prints no member.

**The two members.**

- `ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken)` decides.
  `ConnectionGuardDecision.Allow()` lets the attempt run; `ConnectionGuardDecision.Deny(reasonCode, refusal)` refuses it. The
  reason code has the grammar of the code of a policy decision (lowercase letters and digits, single `.`, `-` or `_` between
  runs, at most 64 characters, refused with an `ArgumentException` otherwise), and it is the only thing a refusal tells the caller.
- `ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome)` is told how an attempt that the guard
  allowed ended. It takes **no cancellation token, on purpose**: it also reports a cancellation and must run to the end after the
  caller has canceled, because a guard that missed it would keep whatever it reserved for the attempt (a token, the single probe of
  a half-open breaker). It is called exactly once for every guard that allowed the attempt, and it must not throw.

`ConnectionAttemptOutcome` (a record) says what happened and never why in words:

| Member | Meaning |
|---|---|
| `Result` (`ConnectionAttemptResult`) | `Connected` (0); `Failed` (1), the attempt reached the connect and it failed; `Cancelled` (2), the caller canceled while a later guard decided or while the connect ran, so nothing is known about what the device would have answered; `NotAttempted` (3), the guard allowed the attempt but a later guard refused it, so give back what you reserved |
| `FailureKind` | The `NetTillerFailureKind` of the failure when `Result` is `Failed` and the exception is classified (a NetTiller exception, or one that a failure classifier of the container knows); otherwise `null` |
| `IsDeviceRefusal` | `true` when the failure is a `DeviceAuthenticationException` with `IsDeviceRefusal` set, found in the exception or in the exceptions it wraps. This is the only failure that a lockout guard counts: a secret that could not be resolved, a login that timed out and a refusal by another guard are not |

**Refusals.** `ConnectionRefusal` says why a guard refuses, and decides the exception the client raises; the exception has fixed
text that holds the reason code and nothing else, and **no transport is created** (the lease is released):

| `ConnectionRefusal` | Exception | When |
|---|---|---|
| `Busy` (0, the default of `Deny`) | `DeviceBusyException`, kind `DeviceBusy`, retriable. *The connection was refused by a connection guard (reason code: `code`). No connection was opened to the device.* | The device, or the client, is not to be connected to now: a rate limit is used up, a circuit is open, a quota is spent. The connect retry does not repeat it |
| `LockedOut` (1) | `DeviceAuthenticationException` with the failure kind `LockoutGuard`, not retriable, and `IsDeviceRefusal` `false` on it, because the device was not contacted. *The connection was refused by a connection guard to protect the account from a lockout (reason code: `code`). The device was not contacted.* | Connecting would go on using credentials that the device refused, and could lock the account |

A probe (`TestConnectionAsync`) reports a refusal as data, like any other failure to connect. The `error.type` tag of the
telemetry for a lockout refusal is `lockout_guard` and its outcome tag stays `auth`, because the exception is an authentication
exception ([section 10.1](10-telemetry-and-logging.md#101-core-instruments)). An audit event records a refusal by a guard as **`Failed`** with the
classification `DeviceBusy` or `LockoutGuard`, not as `Denied`: a connection guard is an availability control and not a decision
about a request ([section 10.7](10-telemetry-and-logging.md#107-audit-events)).

**Several guards.** They are asked in registration order, all must allow, and **the first refusal stops the chain**: the guards after
it are not asked, and the guards that had allowed the attempt are told `NotAttempted` (or `Cancelled` when the caller canceled).
Otherwise the connect runs, and every guard that allowed it is told how it ended; the exception of a failed connect and the session
of a successful one are unchanged whatever the guards do.

**Fail closed.** A guard that **throws** or **answers `null`** refuses the attempt with the reason code `guard.failed` and
`ConnectionRefusal.Busy`; what it threw is neither in the message nor chained. That is a safety net and not a way to refuse: a guard
that means to refuse returns `Deny`. The cancellation of the caller is never a refusal: it reaches the caller as the
`OperationCanceledException` it is, and the wait for a decision ends at that cancellation even when the guard ignores its token.
By default the engine sets **no time bound** on a decision, so a guard that hangs while the caller never cancels holds the attempt
and the device slot; `NetTillerOptions.GovernanceCallTimeout` ([section 4.11](#411-the-session-write-gate)) adds one, and an expiry
refuses the attempt as `Busy` with the reason code `governance.timeout`. A guard that calls another service must be quick and not
block its calling thread.

**Telling the guards.** The client starts every `ObserveAsync` of a chain in registration order and waits for all of them together,
at most as long as `NetTillerOptions.SessionCloseTimeout` **in total and not for each** (`GovernanceCallTimeout` does not apply to
it). A guard that throws, is canceled or has not answered at the bound is logged once as the Warning 11010
`ConnectionGuardObserveFailed` (the type of the exception, never its text, [section 10.3](10-telemetry-and-logging.md#103-logging)); the outcome of the
attempt, the session that was opened and the exception that is on its way to the caller are not changed.

**`IsDeviceRefusal`.** `DeviceAuthenticationException` also reports a secret that could not be resolved, a user name or credential
that is not configured, a login that did not finish in time, a device that closed the connection during the login and an
expired password, none of which means that the device said no. `IsDeviceRefusal` is `false` by default and is set only where an attempt
reached the device and the device refused the credentials it was given: the SSH server refused them (every authentication failure
of the SSH library, a keyboard-interactive responder included), a login dialog was refused or asked for the credentials again,
a firewall's login dialogue was not accepted. A code that counts failed attempts toward a lockout limit counts only those.

```csharp
// A guard that keeps a device off limits while its maintenance window is closed (IMaintenanceWindow is illustrative).
internal sealed class MaintenanceGuard(IMaintenanceWindow window) : IConnectionGuard
{
    public ValueTask<ConnectionGuardDecision> EvaluateAsync(ConnectionAttempt attempt, CancellationToken cancellationToken) =>
        ValueTask.FromResult(window.IsClosed(attempt.Operation.Identity)
            ? ConnectionGuardDecision.Deny("maintenance.closed")                          // Busy: retriable, the device is not contacted
            : ConnectionGuardDecision.Allow());

    public ValueTask ObserveAsync(ConnectionAttempt attempt, ConnectionAttemptOutcome outcome) => ValueTask.CompletedTask;
}

services.AddNetTiller("NetTiller").UseSshProtocol("NetTiller:Ssh")
    .ConfigureGovernance(governance => governance.AddConnectionGuard<MaintenanceGuard>());
```

The sample has the other shape: `LoopbackConnectionGuard` counts, for each device and credential domain, the refusals by the device
for the credentials of the attempt (their fingerprint), clears the count when a connection is made, and answers
`ConnectionGuardDecision.Deny("sample.too-many-refusals", ConnectionRefusal.LockedOut)` after three in a row
([a third-party package: the sample](02-projects-and-packages.md#a-third-party-package-the-sample)).

**Registering.** `AddConnectionGuard<T>()` and `AddConnectionGuard(guard)` on `IGovernanceBuilder`, and `RemoveConnectionGuard<T>()` and
`RemoveConnectionGuard(guard)`. It is **opt-in**: `NetTiller.Core` ships the contract and no guard; `NetTiller.Resilience` ships a token
bucket, a circuit breaker and a lockout guard ([section 4.20](04d-governance-packages.md#420-the-connection-guards-of-nettillerresilience)). A guard is a singleton
shared by every credential domain and by all callers, so it must be safe for concurrent calls and keeps its state by device and
credential domain itself (`ConnectionAttempt.Operation` says which); it is kept once by type, and the verb records itself on the
`governance` seam for the whole container under the owner of NetTiller.Core, with the key `connection-guard.<type name>`. The
connection guard scenarios of `NetTiller.TestKit` check the contract above for any implementation, a rate limiter, a circuit breaker
or a lockout guard, each driven to its own refusal by its harness (the three guards of `NetTiller.Resilience` are checked with them;
[section 13.2](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/testing.md#132-test-doubles-nettillertestkit-and-testnettillercoretestdoubles)).

### 4.13 Dry run

`CommandOptions.DryRun` and `ConfigOptions.DryRun` (both `false` by default) plan a call and stop before the first write: the call
goes through everything that comes before it, returns the text that a real send would have written, and the device sees no text of
the caller.

```csharp
CommandResult plan = await client.SendCommandAsync(target, "show   version  ", new CommandOptions { DryRun = true }, ct);
// plan.IsDryRun == true, plan.PlannedText == "show   version", plan.Output == ""

ConfigResult change = await client.SendConfigAsync(target, ["hostname lab1", "interface Gi0/1   "], new ConfigOptions { DryRun = true }, ct);
// change.IsDryRun == true, change.PlannedLines == ["hostname lab1", "interface Gi0/1"], change.Committed == false
```

| | `CommandOptions.DryRun` | `ConfigOptions.DryRun` |
|---|---|---|
| What runs | The input checks; the write gate of the session, asked about the command exactly as for a real send; the command policies of the client, which refuse it before a session is opened. A gate or a policy that denies the command denies the dry run, with the same `DeviceUnsupportedException` | The request is checked as for a real send (`SendConfigAsync` runs the input checks, `SendConfigAsync` also refuses a change that would not persist); the gate is asked about the whole list, the configuration-mode command of the caller, the commit and the save included; the command policies judge the text before a session is opened. A gate or a policy that denies the send denies the dry run |
| What does not run | The Enter that finds the prompt is not written, nothing is read, the command is not typed: the state of the shell does not change | Configuration mode is not entered, no line is written, nothing is committed or saved, the candidate configuration is not read (`DiscardCandidateOnError` has nothing to discard), and `ConfigLinesSent` stays `0` |
| Result | `CommandResult.IsDryRun` is `true`; `PlannedText` holds the text a real send would have written, which is the text the gate was asked about: the command without the white space at its end while `AppendEnter` is on, as it was passed while it is off, in both cases without the line terminator; `Output` is empty | `ConfigResult.IsDryRun` is `true`; `PlannedLines` lists the configuration lines, in order, each as the gate was asked about it (no white space at its end, no line terminator); the configuration-mode command, the commit and the save are not lines and are not part of the list; `Output` is empty and `Saved` and `Committed` are `false` whatever `SaveAfter` and `CommitAfter` say |
| Without effect | `ParseOutput`, `FailedWhenContains` and `ReplyEndPattern`, because nothing is read | |

`PlannedText` and `PlannedLines` are `null` when the call sent its text. A batch (`SendCommandsAsync` with `DryRun`) plans every
command: the policies judge the commands as they do for a send, and each result is the planned one. A send that has nothing of the
caller to write (no line, no configuration-mode command of the caller, no commit, no save) is not shown to the gate, planned or
not.

**A dry run still opens a session** when it goes through the `INetTillerClient`: it takes a lease, passes the connection checks (the
connection guards, [section 4.12](#412-the-connection-guard)), logs in, and enters enable mode when a secret is configured, because the
client does that before the command runs. Those lines are the engine's and not the caller's, so a dry run is no way to avoid the
connection itself; to plan without a device, judge the text in the policy or the gate.

**The audit records a dry run as an operation of its kind**, with the count of its commands and `AuditEvent.IsDryRun` set. Every
event of a `SendCommandAsync`, `SendCommandsAsync` or `SendConfigAsync` call made with `DryRun` carries the flag, the `Denied` event
of a refused request included, so a trail tells a plan from a change ([section 10.7](10-telemetry-and-logging.md#107-audit-events)). A dry run that a caller
asks for on a session it holds (inside `ExecuteAsync` or `OpenAsync`) is not marked, because the event of that call stands for the
whole call. The approval hooks and the operation filters are asked as for a real send and cannot tell a dry run from a change:
`DeviceOperationContext` has no public marker for it. The `DryRun` input of the Port/Down workflow
([section 12.7](12-workflows.md#127-port-down-diagnosis-and-remediation-portdown)) is that workflow's own: it plans the bounce and does not set these options.

### 4.14 The fleet runner

`FleetRunner` (namespace `GoldBull.NetTiller.Core`) runs one operation on many devices with a bounded number of them in flight at
a time, and returns one result for every target, whatever became of it. `AddNetTiller` registers one for each credential domain, as
the `fleet-runner` default group: a singleton over the `INetTillerClient` of the domain and the `TimeProvider` of the container, resolved as
`FleetRunner`, or with `[FromKeyedServices(key)]` for a keyed domain. A runner the host registered for a domain is kept, and
`RemoveDefaults()` takes out the runner the group registered for the domain of that builder only; the group writes nothing to the
feature log. A runner can also be built over any client by hand (`new FleetRunner(client)`, with an optional `TimeProvider` for the
times in the results and for the limit of a target); it does not dispose the client, holds no state of a run, and can be shared and
start several runs. The workflow layer has a fleet executor of its own ([section 12.5](12-workflows.md#125-fleet-push-canary-waves-budget),
[section 12.9](12-workflows.md#129-the-planners-and-the-fleet-loop)) that does not use it.

```csharp
FleetRunner runner = provider.GetRequiredService<FleetRunner>();    // or new FleetRunner(client)

Func<DeviceTarget, DeviceSession, CancellationToken, Task<string>> operation =
    async (target, session, ct) => (await session.SendCommandAsync("show version", cancellationToken: ct)).Output;
FleetOptions options = new() { MaxDegreeOfParallelism = 8, PerTargetTimeout = TimeSpan.FromMinutes(2) };

IReadOnlyList<FleetResult<string>> results = await runner.RunAsync(
    targets,                                                              // IEnumerable<DeviceTarget>, read once before anything starts
    operation,
    options,
    cancellationToken);

foreach (FleetResult<string> failed in results.Where(static result => !result.Succeeded))
{
    logger.LogWarning("Target {Index} ended {Outcome} after {Duration}.", failed.Index, failed.Outcome, failed.Duration);
}

// Or read the results as the targets end; leaving the loop ends the run.
await foreach (FleetResult<string> result in runner.RunStreamingAsync(targets, operation, options, cancellationToken))
{
    Handle(result);
}
```

**What it does.** For each target the runner calls `INetTillerClient.ExecuteAsync<T>` once, so a target goes through everything a call
of the client goes through (the checks, the credentials, the filters, the slot of the device, the connection guards, the
connection with its write gate, the close), and the drivers come from the registry of the client: the runner names no driver and no
device type of its own. It adds the fleet: at most `MaxDegreeOfParallelism` targets in flight, an optional limit for each target,
and an option to stop starting targets after the first failure. A target that fails does not fail the run.

| Member | Meaning |
|---|---|
| `RunAsync<T>(targets, operation, options = null, ct)` | `Task<IReadOnlyList<FleetResult<T>>>`: the results in the order of the targets, when every target has one. An empty list gives an empty list |
| `RunStreamingAsync<T>(targets, operation, options = null, ct)` | `IAsyncEnumerable<FleetResult<T>>`: the results in the order the targets ended (`FleetResult<T>.Index` says which target). The run starts when the sequence is first enumerated, and every enumeration is a run of its own. A caller that stops reading, by leaving the loop or disposing the enumerator, ends the run: the targets in flight are cancelled, the others are never started, and the unread results are dropped |
| `operation` | `Func<DeviceTarget, DeviceSession, CancellationToken, Task<T>>`: the target, its open session and a token. It is called from several threads at the same time, for different targets, and from a thread of the pool, never on the thread that called the runner, so it has to be safe for that and has to observe its token |

A `null` list or operation is an `ArgumentNullException` and a `null` entry in the list an `ArgumentException`, both thrown by the call
itself before anything starts. A call for a target that fails, in the operation or before it (a target the client refuses, a
connection that cannot be made, a slot that does not become free), is reported in the result of that target: the task is faulted only
by a problem with the arguments or by a defect of the runner. The same device may appear more than once, and each entry is a target of
its own.

**`FleetOptions`** is an immutable record (derive a variation with `with`):

| Option | Default | Meaning |
|---|---|---|
| `MaxDegreeOfParallelism` | 16 | The most targets in flight at the same time. At least 1 (`ArgumentOutOfRangeException` otherwise) |
| `PerTargetTimeout` | `null` | The longest a single target may take, counted from the start of the call for the target, so it includes the wait for the slot of the device, the connection and the operation. Positive and at most `int.MaxValue` milliseconds. When it runs out the token of the call is cancelled and the target gets `TimedOut` **once its call has ended**, so the session is closed and the slot released before the next target takes the place; only the slow target is affected. A target whose operation ignores the token keeps its place until the operation returns |
| `StopOnFirstFailure` | `false` | Start no further target once a target has ended `Failed` or `TimedOut`: no target is started once that result is recorded, so none starts after a consumer has seen it. The targets that were started before go on to the end (the call of one of them can still reach the client a moment after the failure became visible), and the others end `Skipped` |

**`FleetResult<T>`** (a record) has `Index`, `Target`, `Outcome`, `Value`, `Error`, `StartedAt` (`null` when the target was never
started), `Duration` (zero when never started), `CloseCancelled` and `Succeeded`. `FleetOutcome` says how a target ended:

| `FleetOutcome` | `Value` | `Error` | Meaning |
|---|---|---|---|
| `Succeeded` | What the operation returned | `null` | The operation returned on the target. `CloseCancelled` says that the run was cancelled while its call was still ending (see below) |
| `Failed` | default | The exception | The target could not be resolved or reached, or the operation threw |
| `TimedOut` | default | A `TimeoutException` | The target did not finish within `PerTargetTimeout` |
| `Cancelled` | default | `null` | The run was cancelled before the operation for the target returned, whether the call had been started or not; also a call that ended badly at that moment (see below) |
| `Skipped` | default | `null` | The target was not started because an earlier target failed and `StopOnFirstFailure` was set |

**Devices and slots.** How many sessions one device takes is not the business of the runner: the client takes the slots from its
lease coordinator, so targets that name one device (the same address, or the same `DeviceTarget.DeviceKey`) share
`NetTillerOptions.MaxConcurrentSessionsPerDevice` of the credential domain, whatever the degree of parallelism is. A target that has to
wait for a slot waits inside the client, up to `SessionAcquireTimeout`, **and holds one of the places of the run while it waits**, so a
fleet with many targets for one device needs a longer wait or fewer places. No setting of the runner limits the sessions of a device.

**The session pool.** A run **never pools its sessions**. Each target opens one session, runs the operation on it and closes it, and the
slot is free again when the target ends: the call of the runner is `ExecuteAsync`, which does not take part in the pool of the client,
and `FleetOptions` has no pool setting. With `SessionPoolEnabled` off, the default, a run creates no pool object, starts no timer for a
pool and keeps no state between targets. With it on, the pool is neither used nor fed by the run; a session that earlier calls left
idle in the pool holds the slot of its device, and the client closes it when a target of the run is refused that slot, as it does for
every call that does not use the pool.

**Cancelling is not an error.** When the token of the run is cancelled, `RunAsync` and `RunStreamingAsync` give **every target that
has no result yet its result at once, without waiting for the sessions**: `Succeeded` when its operation had already returned,
otherwise `Cancelled`.

- The calls that were in flight are cancelled, and **each of them closes its session and releases its slot on its own**, as a cancelled
  call of the client does, bounded by `NetTillerOptions.SessionCloseTimeout`. The closes that are still running when the run returns
  finish in the background within that bound, and the leases are released; the run has nothing to throw about them, because the runner
  keeps reading the outcome of every call it started, so a call that fails after the run returned is read and dropped.
- Targets that were not started are never started after the cancellation. A token that is already cancelled gives a run in which
  every target is `Cancelled`; the streaming form goes on with a `Cancelled` result for every target without one, and ends.
- **A `Cancelled` target that has a `StartedAt` is not a promise that nothing happened on the device.** Its operation was running,
  or was cut short, and may have changed the device. A caller that runs operations that change devices treats such a target as
  unknown and checks the device.
- **A target whose operation had returned** while its call was still ending is `Succeeded`, with the value and `CloseCancelled`
  set. The flag covers everything between the return of the operation and the end of its call: the close of the session and the
  steps the client takes after the operation. The run does not wait for them, how they end is never reported, and the `Duration`
  of such a target ends at the cancellation. A call that had ended well but whose result was not yet recorded is `Succeeded`
  without the flag. A call that ended badly at that moment (the operation threw, a later step failed, or the call was cut short) is
  `Cancelled` with no value and no error, even when its operation had returned. Where the steps after the operation observe the
  token of the run, which of the three a target gets depends on whether its call ended before the run reported it, so one
  cancellation can report such targets differently.
- **What the flag does not say.** `Value` is what the operation returned as the run saw it. A host `INetTillerOperationFilter` can
  replace the value after the operation returned, fail after the cancellation or run the operation again, and the run reports none
  of that.
- To report a value after a cancellation the run keeps one slot of `T` for each target, on a streaming run too, until the target has
  its result.
