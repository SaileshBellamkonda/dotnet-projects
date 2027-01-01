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
([section 4.7](#47-connect-retry-and-the-session-pool)): when its slot is refused because idle pooled connections of the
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
  be renewed, that the store lapsed, or that is held when the coordinator is disposed), the lease marks itself lost: it poisons the session (no logout, no cleanup writes to a device that
  another holder may already own), aborts the transport once and logs the loss. `LostToken` is the token of the
  coordinator's lease. A session reference the caller kept fails on its next use
  with a connection error; `Session` and `GetCapabilityAsync` throw a `DeviceConnectionException` with fixed text
  (failure kind `ConnectFailed`, retriable). The lease must still be disposed; that closes what is left and releases
  the slot without writing to the device. Operations that should stop when the lease is lost take a token linked with
  `LostToken`. The lease of the default in-process coordinator cannot be lost; that of a coordinator over a lease store can.
- **Governance.** A filter and an approval hook see the open; no command policy is asked about it, because it carries no command. Nothing of what the caller does with the
  session afterwards is judged by any of them, exactly as the commands inside `ExecuteAsync` are not judged again. A rule that must judge every command
  belongs where every command passes, and that is the session: a session write gate is given to every session the client opens,
  a leased one included, and judges the text the caller sends on it ([section 4.11](04f-approval-actor-and-write-gate.md#411-the-session-write-gate)). A refusal by
  the gate after the lease was handed out is not audited; the event of the opening was written when the lease was returned.
  The connection guards were asked when the lease was opened ([section 4.12](04g-connection-guard-dry-run-and-fleet.md#412-the-connection-guard)).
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
  device printed it. The SSH package offers `ISshChannelProvider` (exec and direct-TCP channels on the
  connection of the lease; the channel types are public types of `NetTiller.Protocol.Ssh`; a channel beyond
  `SshOptions.MaxConcurrentChannels` fails at once with `DeviceBusyException`) and `IFileTransferProvider` (the SCP
  transfer); the exec channel and the shell share the one connection of the lease, and so does the SCP exchange of a
  platform that accepts further channels on its shell connection ([section 6](06-file-transfer.md#6-file-transfer)).
- **Channels without the protocol package.** A package that needs a byte stream on a connection that another package
  opened asks the lease for `IDeviceChannelProvider` (namespace `GoldBull.NetTiller.Core.Endpoints`), so it references
  `NetTiller.Core` only. 🧪 The contract is experimental: using it is a compile error until the project opts in with
  `GBNP0005` ([section 7.4](07b-platform-notes-and-experimental-drivers.md#74-experimental-drivers)).

  ```csharp
  IDeviceChannelProvider? provider = await lease.GetCapabilityAsync<IDeviceChannelProvider>(ct);   // null: nobody offers it
  if (provider is null) return;
  await using IDeviceChannel channel = await provider.OpenAsync(DeviceChannelRequest.ForCommand("show version"), ct);
  using StreamReader reader = new(channel.Stream, leaveOpen: true);
  string output = await reader.ReadToEndAsync(ct);
  ```

  A request is for one command (`ForCommand`), a named service of the device (`ForService`) or a TCP connection that
  the device opens (`ForForward`). `Capabilities` says which kinds the connection can open and how many at once. A kind
  that it cannot open fails with `DeviceUnsupportedException`, and a channel beyond the number with
  `DeviceBusyException`. The SSH package provides the contract on the connection of the lease, with the same channel
  budget as `ISshChannelProvider`. It has these limits:

  - ⚠️ `Service` channels are refused: the SSH library behind the transport offers none.
  - ⚠️ A lost connection makes reads and writes throw `DeviceConnectionException`.
  - A `Forward` channel half-closes: after `CompleteWritingAsync` the answer can still be read.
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
that counts its slots for the health checks ([section 10.6](10c-health-and-audit.md#106-health-checks)). The last registration wins, whether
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
is still listed, it takes the place of that record without a finding ([default groups](02a-layering-and-feature-model.md#default-groups)).

The older way still works and is kept: an `IDeviceLeaseCoordinator` registered in the service collection **before**
`AddNetTiller` (the default is added with `TryAdd`, so it is never created and never replaces yours). A later
`UseLeaseCoordinator` replaces that one too. A registration in the service collection **after** `AddNetTiller` with
`AddSingleton` is also the one the container uses (the last registration wins), but it leaves the default registered
beside it, and one with `TryAddSingleton` is ignored. `UseLeaseCoordinator` removes the default, so prefer the builder
method. The feature log sees only the builder methods. A replacement made directly in the service collection is not
recorded, does not settle a reported problem and leaves the default listed in the catalog although the container uses
the replacement, so use `UseLeaseCoordinator` when packages select coordinators too.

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
    .UseInMemoryLeaseStore();   // package NetTiller.Leasing.InMemory
    // or .UsePostgreSqlLeaseStore(), package NetTiller.Leasing.PostgreSQL
    // or .UseLeaseStore<MyStore>(), .UseLeaseStore(sharedStore) or .UseLeaseStore(owner, provider => new MyStore(...))
```

`UseLeaseStore<T>()`, `UseLeaseStore(store)` and `UseLeaseStore(owner, factory)` of `NetTiller.Core`, and
`UseInMemoryLeaseStore()` and `UsePostgreSqlLeaseStore()` of the two lease packages, remove every registration of `IDeviceLeaseStore`
and `IDeviceLeaseCoordinator`, whoever made it, and register the store and a coordinator over it, so the store and the
coordinator are one choice of the container, made once. The later of `UseLeaseCoordinator<T>()` and a store verb wins,
and the same selection from two builders is reported as a problem like any other selection of the seam. A package that
brings a store of its own writes its verb as one call of the form with a factory, which records the owner it is given:
the full name of the assembly that supplies the verb (`UseLeaseStore<T>()` and `UseLeaseStore(store)` record
`GoldBull.NetTiller.Core`). The key of the selection is the name of the type the factory is declared to return, so
declare it to return the store type itself. The container disposes a store it created, by type or by factory, and the
coordinator with it, which cancels the `LostToken` of every lease still held and stops its heartbeat. The leases lapse by
their time-to-live, as a holder may still be connected. A store you pass as an instance is yours, so
two containers can share one, as two workers do. The coordinator is built from the store, the `TimeProvider` and the
logger of the container, and the client still reaches it through the wrapper that counts the slots for the health checks.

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
  time-to-live. Disposing the coordinator loses every lease that is still held, under either policy, because nothing renews
  it afterwards.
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
  `LeaseStoreUnavailable` ([section 11.4](11b-conventions-failures-and-options.md#114-failure-taxonomy)) while the store is down, and a probe goes on.
- **Logs.** Three Warning events of the block of the leases (6101 `LeaseStoreUnavailable`, 6102 `LeaseRenewalFailed`, 6103
  `LeaseReleaseFailed`) carry the bounded type name of the exception, never its text; 6101 and 6102 carry the failure policy as well, and 6103 the type name only
  ([section 10.3](10a-instruments-and-logging.md#103-logging)). The error type of the telemetry is `lease_store_unavailable`.

`InMemoryLeaseStore` is the first store and the reference for every other. It is in the package
`NetTiller.Leasing.InMemory` (namespace `GoldBull.NetTiller.Leasing.InMemory`; the package references `NetTiller.Core`
only), and the feature log records its selection under the owner `GoldBull.NetTiller.Leasing.InMemory`. It is not redundant with the
in-process coordinator: that coordinator counts with semaphores, ignores the time-to-live and the failure policy and
cannot lose a lease, while a coordinator over this store honours all three, which makes it the testable model of a store
that lives elsewhere (a database, a cache) and the way to test code that handles a lost lease. Its limit is local to the
store instance, so two service providers that share one instance limit the sessions together. It keeps time on the
monotonic timestamp of the `TimeProvider` it is built with (the container passes its own, so the store and the
coordinator agree on the time), a key exists only while a grant of it is held, and grants that lapsed are dropped on a
sweep that runs at most once a minute.

**The PostgreSQL lease store.** `PostgreSqlLeaseStore` keeps the leases in a PostgreSQL database, so that the session limit
of a device holds across every worker process that uses the database. It is in the package
`NetTiller.Leasing.PostgreSQL` (namespace `GoldBull.NetTiller.Leasing.PostgreSQL`), and the feature log records its
selection under the owner `GoldBull.NetTiller.Leasing.PostgreSQL`. Run the scripts of `database/postgresql/core` and then
of `database/postgresql/nettiller` on the database, and grant the role of the application the
[routines of the schema](../database-setup.md#routine-privileges). Then register an `NpgsqlDataSource` and select the
store:

```csharp
builder.Services.AddNpgsqlDataSource(connectionString);   // package Npgsql.DependencyInjection
builder.Services.AddNetTiller("NetTiller")
    .UseSshProtocol("NetTiller:Ssh")
    .UsePostgreSqlLeaseStore();
```

`UsePostgreSqlLeaseStore("leases")` uses the data source registered with that service key. The verb reads the data source
from the container and never builds a connection string. The store does not dispose it.

| Store | Verb | The limit holds across | Time that decides expiry |
|---|---|---|---|
| `InMemoryLeaseStore` | `UseInMemoryLeaseStore` | the service providers that share the instance | the `TimeProvider` of the store |
| `PostgreSqlLeaseStore` | `UsePostgreSqlLeaseStore` | every worker process that uses the database | the clock of the database |

- ℹ️ Each call takes a connection, runs one routine in a `READ COMMITTED` transaction of its own and commits it. The
  fencing tokens come from one sequence of the database.
- ⚠️ A worker that dies keeps its slots until the time-to-live of its leases ends.
- ℹ️ A claim whose commit fails, as when the connection is lost at that point, is released again on a new connection before
  the failure is reported. When that release fails too, the slots are free when the time-to-live ends.
- ⚠️ While the database is down, a call that changes a device is refused with a `DeviceLeaseStoreException`, and a call
  that only reads goes on under the limit of its own process, as for any store.
- ⚠️ The schema is checked on the first use, not when the host starts, and the coordinator reports a missing or old schema
  only as a store that could not be reached. `EnsureSchemaAsync` shows the reason
  ([the lease store check](../database-setup.md#the-nettiller-lease-store)).

Stores for Redis, Consul, etcd or SQL Server are on the roadmap
([section 17.6](17-design-guarantees.md#176-capabilities-not-yet-implemented)), each as a package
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
repository test kit, `NetTiller.TestKit` (contract suites, `docs/dev/nettiller/testing.md`). The suite tests the store side only; how
a coordinator waits belongs to the suite of the coordinator, and what it does with the time-to-live, the failure policy
and a lost lease is the contract of that coordinator, which its own tests pin
(section 13.2 of `docs/dev/nettiller/testing.md`).

**Checking a coordinator.** `LeaseCoordinatorContractScenarios` in `NetTiller.Testing` holds 29 framework-neutral
scenarios of the contract above (capacity, case-insensitive keys, the first capacity wins while the key is held, bounded
and infinite waits, no wait, a cancelled wait holds nothing, several slots granted together with no half-hold, fencing
tokens that increase per key and are unique under concurrency, a lease released once, a null or invalid request). Supply
an `ILeaseCoordinatorContractHarness` and run them, or derive `LeaseCoordinatorContractTests` of the test kit
(contract suites, `docs/dev/nettiller/testing.md`). The scenarios leave out what is particular to one coordinator (the text of a busy
message, how many devices it tracks, the order of tokens across different keys). In the repository they run against the
in-process coordinator and against the coordinator over a minimal lease store of the tests of `NetTiller.Core`; the three
scenarios that pin what the in-process coordinator does with a time-to-live, a failure policy and a lost token apply to
the first only.

#### Endpoint leases

The endpoint model leases a connection of a protocol that is not a command line, such as a management API of a device.
The protocol packages that ship are `NetTiller.Protocol.RestConf`
([chapter 19](19-restconf.md)) and `NetTiller.Protocol.NetConf` ([chapter 22](22a-netconf.md)). `IDeviceOperationRunner` opens endpoint leases and runs typed operations on them.
🧪 A few parts stay experimental (`GBNP0003`): the `Endpoint` properties of `DeviceEndpointLease`, `DeviceOperationScope` and
`DeviceCapabilityContext`, the lease group names of `EndpointLeaseGroups`, `UpdateEndpointProtocol` with
`EndpointProtocolOptions`, and `RemoveEndpointProtocol`.

A protocol is a `DeviceEndpointDescriptor`, registered per credential domain with `AddEndpointProtocol`
(`UpdateEndpointProtocol`, `RemoveEndpointProtocol`) and read through `IDeviceEndpointRegistry`. A
`DeviceEndpointRequest` names the target, the descriptor and a `DeviceEndpointConnect` delegate of the protocol package,
which connects and returns a `DeviceEndpointConnection`.

| | `DeviceSessionLease` | `DeviceEndpointLease` |
|---|---|---|
| Holds | a command-line session | the object that the delegate connected (`Connection<T>()`) and its `DeviceEndpointInfo` |
| Common members (`IDeviceLeaseHandle`) | the lease does not implement the interface | `Identity`, `FenceToken`, `LostToken`, `GetCapabilityAsync`, disposal |
| Filtering | the operation filters see the open, not what the caller then does on the session | the operation filters see the open and then every `RunAsync` and every stream on the lease |
| Redacted output (`RedactCommandOutput`) | no facility is handed out | every `GetCapabilityAsync` throws `DeviceUnsupportedException` |

**The runner.** `AddNetTiller` registers one `IDeviceOperationRunner` for each credential domain, keyed like the client.

| Method | What it does |
|---|---|
| `OpenEndpointAsync(request)` | Opens a lease through the operation pipeline as an `Open`: filters, approval hooks and audit see it, and the connection guards are asked (purpose `Endpoint`). |
| `RunAsync(lease, spec, work)` | Governs one typed operation and runs `work` on the lease. |
| `RunAsync(request, spec, work)` | The same, with a lease that is opened for the operation and disposed after it. |
| `OpenStreamAsync(lease, spec, open, options)` | 🧪 Governs one subscription and returns a stream of its events. |
| `ProbeAsync(request)` | A connection test that returns a `DeviceProbeResult`. It never reuses a pooled connection and goes on when the lease store fails. |

A `DeviceOperationSpec` names the operation and its `Access`
([typed operations](04f-approval-actor-and-write-gate.md#typed-operations) says how each governance feature judges it).
`work` gets a `DeviceOperationScope`, which has the `Endpoint`, `Connection<T>()` for the object that the delegate
connected, `GetCapabilityAsync`, `IsDryRun`, a logger and a `TimeProvider`:

```csharp
IDeviceOperationRunner runner = provider.GetRequiredService<IDeviceOperationRunner>();
DeviceOperationSpec spec = new()
{
    Name = "config.set",
    Access = DeviceOperationAccess.Write,
    Writes = [new DeviceWriteIntent { Kind = WriteKind.Operation, Text = DeviceIntentText.Create("echo", "set", "/system/name") }],
};
DeviceOperationOutcome<string> outcome = await runner.RunAsync(request, spec, async (scope, token) =>
{
    scope.NoteWriteSent();   // before the first byte that can change the device
    return await scope.Connection<MyConnection>().SetAsync(token);   // MyConnection: the type of the protocol package
}, ct);
```

After `NoteWriteSent`, a failure of `work` says that the state of the device is not known (`DeviceStateImpact`), so
read it before you repeat the operation. A lost lease ends a running operation with a `DeviceConnectionException`.

**Event streams.** 🧪 A stream is one long-lived operation whose result is a series of events. `OpenStreamAsync`,
`DeviceEventStream<TEvent>`, `DeviceStreamOptions` and `DeviceStreamOverflowPolicy` are experimental (`GBNP0004`,
[section 7.4](07b-platform-notes-and-experimental-drivers.md#74-experimental-drivers)). The spec has the access
`Subscribe` and a `Summary`, and no dry run. The `open` delegate gets the scope and a token and returns the events as an
`IAsyncEnumerable<TEvent>`:

```csharp
DeviceOperationSpec watch = new()
{
    Name = "interfaces.watch",
    Access = DeviceOperationAccess.Subscribe,
    Summary = "Watch interface state",
};
await using DeviceEventStream<string> stream = await runner.OpenStreamAsync(
    lease,
    watch,
    (scope, token) => ValueTask.FromResult(scope.Connection<MyConnection>().Watch(token)),   // Watch: IAsyncEnumerable<string>
    new DeviceStreamOptions { Capacity = 1024, IdleTimeout = TimeSpan.FromMinutes(5) },
    ct);
await foreach (string change in stream.ReadAllAsync(ct))
{
    Handle(change);
}
```

- ⚠️ A stream is one audited operation. The command policies, the approval hooks and the operation filters run once, at
  the open; single events are not checked, redacted or audited. A filter sees one long call.
- The audit gets a `Started` event at the open, whether or not the audit fails closed, and the outcome when the events
  end ([section 10.7](10c-health-and-audit.md#107-audit-events)).
- The events arrive whether or not they are read. The buffer holds `Capacity` events: 256 by default, at most 65536
  (`DeviceStreamOptions.MAX_CAPACITY`). When it is full, `OverflowPolicy` decides. `Fail`, the default, ends the stream
  with `DeviceOutputLimitExceededException`. `DropOldest` drops the oldest event and counts it in `DroppedCount`; event
  9003 logs the count at Debug when the stream ends.
- `IdleTimeout` (none by default) ends a stream that gets no event for that long with `DeviceReadTimeoutException`.
- The stream has one reader: `ReadAllAsync` runs once. Canceling its token ends the read and leaves the stream open,
  while canceling the token of `OpenStreamAsync` ends the stream.
- Disposing the stream stops the source, and the events in the buffer can still be read. `Completion` tells how the
  stream ended.
- A lost lease ends the stream with `DeviceConnectionException`. Disposing the lease first ends its streams. A lease whose
  stream overflowed, failed, was canceled or was lost is not pooled.
- A stream takes no slot of its own: several streams on one lease share the slot of the lease. To limit streams apart
  from other work, open their leases with a `PoolGroup` (lease keys, below).
- ⚠️ The source has to stop when its token is canceled. One that ignores it holds the disposal of the stream and of the
  lease with no time limit.

`OpenEndpointAsync` and `ProbeAsync` write only the connect span. The health of each protocol is a `ProtocolHealth` in
the health snapshot ([section 10.6](10c-health-and-audit.md#106-health-checks)).

**Lease keys.** A lease takes one slot of the key `identity` for the group `session` (`EndpointLeaseGroups.Session`) and
of `identity#group` for any other group. The group is the `PoolGroup` of the request, else the `LeaseGroup` of the
descriptor, else the key of the protocol. The group `session` shares the slots of the command-line sessions and has the
capacity `MaxConcurrentSessionsPerDevice`. Any other group has the entry of `Capacity` in
[the endpoint pool options](03-options.md#endpoint-pools) for the group, else the one for the protocol, else the
`DefaultCapacity` of the descriptor. As for every
lease key, the first live claim fixes the capacity, so give protocols that share a group the same one. The wait for a
slot ends after `SessionAcquireTimeout`, and `FailOpenOnLeaseStoreFailure` selects what a lease store that is down means.

**Reuse.** A request with `Reuse = true` keeps its connection when the lease is disposed and hands it to the next request
with the same identity, protocol, device type, group and credential fingerprint. A descriptor with
`GuardEveryOperation` refuses `Reuse`. RESTCONF is such a protocol: its lease group is its key `restconf`, its default
capacity 4, and a lease it opens is never pooled ([section 19.7](19-restconf.md#197-leases-and-capacity)). NETCONF does
not guard every operation: its lease group is `netconf-tls` with capacity 1, its reads reuse a session and its writes and held
sessions are never pooled ([section 22.10](22b-netconf-governance-and-operations.md#2210-leases-capacity-and-session-reuse)).

- ⚠️ The pool key does not include the connect delegate. A caller can get a connection that another delegate opened.
- ⚠️ A pooled connection has no maximum lifetime. It closes when it has been idle for `PoolIdleTimeout`, or for the
  `IdleTimeout` of the request that last used it, is no longer alive or loses its lease.
- ℹ️ An idle connection still holds its slot. A request that needs the slot closes it first. The pool keeps at most 256
  idle connections.
- ℹ️ Idle pooled command-line sessions and idle endpoint connections give up their slots to each other, in any credential
  domain of the container. In the group `session` they share the slots of a device. Idle connections of another process
  that shares a lease store cannot be asked. They keep their slots until their idle time ends, and a request can end with
  `DeviceBusyException` until then.

**One identity per device.** The identity is `DeviceTarget.DeviceKey`, or `host:port` when there is none. A device that is
reached by more than one protocol therefore counts as several devices for slots, circuit breaker and lockout: give all
its targets the same `DeviceKey`. When an endpoint lease opens for a host that already has one under another identity,
and the new one has no device key, Core logs warning 6105 once per process and host. It sees endpoint leases only, not
command-line sessions.

**Channel carriers.** A descriptor with `Carrier = Channel` runs over a connection of the session protocol of the domain.
The delegate gets an `IDeviceChannelProvider` in its context, or `null` when that protocol offers none (warning 6104).

### 4.7 Connect retry and the session pool

Both are off by default and cost nothing when off: the client reads only `MaxAttempts` of the retry policy, and no pool
object, timer or state exists. The connect retry is a seam of the credential domain ([the seams](02b-seams-and-a-host.md#the-seams)) whose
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
  it is asked again before every repeat ([section 4.12](04g-connection-guard-dry-run-and-fleet.md#412-the-connection-guard)). The policy of the package does not
  repeat the refusal of a guard (a `DeviceBusyException`, or the authentication failure of the kind `LockoutGuard`). The
  guards that `NetTiller.Resilience` ships are described in
  [section 4.20](04h-governance-packages.md#420-the-connection-guards-of-nettillerresilience).
- **Telemetry.** With the policy of the package every repeat is an event of the connect span
  (`nettiller.connect.retry`), is counted by `nettiller.session.connect.retries` and is logged at Debug (14000,
  `ConnectRetrying`) ([section 10](10a-instruments-and-logging.md#10-telemetry-and-logging)). A policy of your own emits none of these unless its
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
  `MaxConcurrentSessionsPerDevice`. A pooled call that has to connect first closes the idle sessions that its own client
  holds for the device. Any call that needs a slot while idle connections of the device are pooled, in the pool of any
  client or of the endpoint requests of the container, asks for the slot without waiting and, when that is refused, closes
  them and asks again with the usual wait. A session that comes back while a call asks for a slot of its device is closed,
  not pooled. A session that a call is using is never closed this way. With a limit of 1 and two credential sets that
  alternate, the pool never hits and each call closes the other session and connects again.
- **Lost leases.** A pooled session whose lease is lost is never handed out again. An idle one is closed at once. One that
  a call holds is closed when the call gives it back. The call is not cancelled.
- **Limits.** `SessionPoolMaxIdleSessions` idle sessions (the one idle longest is closed to make room),
  `SessionPoolIdleTimeout` (keep it below the VTY idle timeout of the devices), `SessionPoolMaxLifetime` counted from
  the connect however often the session is reused. One timer on the client's `TimeProvider`, created when the first
  session is pooled, sweeps expired sessions at half the idle timeout (clamped to 1 to 30 s) and closes at most 16 per
  sweep. A sweep that fails is logged as a Warning (6002, the type name only) and the next one runs on schedule.
- **Disposal.** Disposing the client closes every idle session with the usual close bound and waits for a sweep that is
  closing sessions at that moment; a call that holds a session at that moment closes it when it gives it back. Calls after the disposal still work and keep nothing.
- **Transcripts.** A pooled session keeps one transcript for all the calls that use it
  ([section 10.5](10b-tracing-and-transcripts.md#105-session-transcripts)).
- **Telemetry.** `nettiller.session.pool.hits`, `.misses`, `.evictions` and `.discards`; idle pooled sessions count as
  open in `nettiller.session.active` ([section 10](10a-instruments-and-logging.md#10-telemetry-and-logging)).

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
  registered ([section 10.7](10c-health-and-audit.md#107-audit-events)), its approval filter when an approval hook is registered
  ([section 4.9](04f-approval-actor-and-write-gate.md#49-approval-hooks-and-command-policies)), and then your filters in registration order, the first one
  outermost. Any `IAuditSink` brings the audit filter, the chain sink of `AddHashChainedAudit` included, and any
  `IApprovalHook` brings the approval filter, the hook of `AddCallbackApproval` included, so both run before every filter
  of yours whatever the order of the calls. `AddOperationFilter<T>()` registers an implementation once and
  `RemoveOperationFilter<T>()` takes it out. A filter can also be registered directly as an `INetTillerOperationFilter`
  singleton.
- **Scope.** Filters are shared by every credential domain, called concurrently, and must keep per-call state in
  `DeviceOperationContext.Items` or in locals. The context carries the `Kind` (`SendCommand`, `SendCommands`,
  `SendConfig`, `GetConfig`, `TransferFile`, `TestConnection`, `Execute`, `DetectDeviceType`, `Open`), `Host`, `Port`,
  `DeviceType`, `Identity`, `DeviceKey`, `CredentialDomain` (the service key), `TransportName`, `CommandCount`, `Actor`
  (the `OperationActor` the client resolved for the call, or `null` for an anonymous caller, [section 4.10](04f-approval-actor-and-write-gate.md#410-the-actor-of-a-call))
  and `ApprovalReasonCodes` (what the command policies want approved, [section 4.9](04f-approval-actor-and-write-gate.md#49-approval-hooks-and-command-policies)).
  It carries no credential, no command text and no output, and a filter must not fetch them from anywhere else to log
  them.
- **What a filter does not see.** The commands of `ExecuteAsync` and of a leased session; see
  [section 4.6](#46-open-sessions-leases-and-capabilities). The batch and configuration steps and activities of the
  product run inside `ExecuteAsync`, so a filter sees them as the kind `Execute`
  ([section 4.9](04f-approval-actor-and-write-gate.md#49-approval-hooks-and-command-policies), **The product's own steps and activities**). A rule that has to
  judge that text belongs in a session write gate, which is asked inside the session
  ([section 4.11](04f-approval-actor-and-write-gate.md#411-the-session-write-gate)).
- **Audit.** To record what was done, register an audit sink instead of writing a filter that logs: it receives one event
  without free text for every operation, a refusal by your own filters included ([section 10.7](10c-health-and-audit.md#107-audit-events)).
- **Approval and command policy.** To approve or refuse an operation by the context (a change window, a ticket, a kill
  switch) register an approval hook, to judge the commands of a client call register a command policy, and to judge the exact
  text a session writes, wherever the session came from, register a session write gate; all three fail closed and refuse
  with a fixed message ([section 4.9](04f-approval-actor-and-write-gate.md#49-approval-hooks-and-command-policies), [section 4.11](04f-approval-actor-and-write-gate.md#411-the-session-write-gate)).
  A filter cannot judge a command: the context carries none.
- **Ready-made checks.** The optional governance packages ([section 4.15](04h-governance-packages.md#415-optional-governance-packages)) supply
  `AddCallbackApproval` (an approval hook, [section 4.18](04h-governance-packages.md#418-callback-approval)), `AddPolicyEngine` (a command policy
  and a session write gate, [section 4.16](04h-governance-packages.md#416-the-policy-engine)), `AddDangerousCommandLists` on the drivers scope (a
  command policy and a session write gate, [section 4.17](04h-governance-packages.md#417-dangerous-command-lists)) and `AddHashChainedAudit` (an
  audit sink, [section 4.19](04h-governance-packages.md#419-the-hash-chained-audit)).
- **Rate limits.** No filter is needed to limit how often a device is connected to: `AddTokenBucket`, `AddCircuitBreaker`
  and `AddLockoutGuard` of `NetTiller.Resilience` add connection guards, which judge each attempt to connect and not each
  operation ([section 4.20](04h-governance-packages.md#420-the-connection-guards-of-nettillerresilience)).

### 4.9 Approval hooks and command policies

Moved to [Sessions and governance: approval, actor and write gate](04f-approval-actor-and-write-gate.md#49-approval-hooks-and-command-policies).

### 4.10 The actor of a call

Moved to [Sessions and governance: approval, actor and write gate](04f-approval-actor-and-write-gate.md#410-the-actor-of-a-call).

### 4.11 The session write gate

Moved to [Sessions and governance: approval, actor and write gate](04f-approval-actor-and-write-gate.md#411-the-session-write-gate).

### 4.12 The connection guard

Moved to [Sessions and governance: connection guard, dry run and fleet runner](04g-connection-guard-dry-run-and-fleet.md#412-the-connection-guard).

### 4.13 Dry run

Moved to [Sessions and governance: connection guard, dry run and fleet runner](04g-connection-guard-dry-run-and-fleet.md#413-dry-run).

### 4.14 The fleet runner

Moved to [Sessions and governance: connection guard, dry run and fleet runner](04g-connection-guard-dry-run-and-fleet.md#414-the-fleet-runner).
