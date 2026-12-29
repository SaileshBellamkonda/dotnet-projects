# Web.NetTillerDTFxWorker — NetTiller on a Durable Task worker

A Durable Task Framework (DTFx) worker that hosts the NetTiller device **activities** (`NetTiller.DTFx.Activities`) and the
nine **orchestrations** (`NetTiller.DTFx`), plus a small hosted `SampleDriver` that starts orchestrations through the
DTFx `TaskHubClient` so you can watch them run. It is the Durable Task counterpart of
[`samples/Web/NetTillerWorker`](../NetTillerWorker/README.md), which hosts the same scenarios on the Workflow engine, and
of [`samples/Web/NetTiller`](../NetTiller/README.md), which uses the same NetTiller library without any engine. The
scenarios, the inventory, the credential domains and the options are the same; what differs is the engine: orchestrations
and activities instead of workflows and steps, and a Durable Task server (gRPC) instead of a Workflow store.

## What it proves

- The worker wiring: `AddDurableTaskWorker(worker => …)` with `AddNetTillerOrchestrations()` and one
  `AddNetTillerActivities(...)` call per credential domain (the default one and a keyed `lab` one), one
  `AddNetTiller(...).UseSshProtocol(...)` call per domain for the SSH transport, every vendor driver and template pack added
  once for both domains, and storage over gRPC against a Durable Task server (`AddDurableTaskServerStorageGrpc`).
- Two credential domains, each with its own `NetTillerOptions`, `NetTillerActivityOptions` and `SshOptions`, bound under the
  same name as the service key: the unnamed instance for the default activities, the instance named `lab` for the
  activities registered with `serviceKey: "lab"`. An inventory device with `"ServiceKey": "lab"` is routed to the `lab`
  activities (registered as `lab/NetTiller/Command/Send`, …) and therefore to the `lab` credentials.
- Orchestration inputs and history carry **no credentials**: a device (`DeviceTargetV2`) is a name, host, port, device
  type, service key, site, role and tags. Credentials come from the worker's options.
- Bounded results: command output is cut at `MaxOutputLength` (4096 here) and flagged `truncated`.
- Failure handling by error code: the orchestrations retry the read-only activities with a short backoff unless the error
  code is one a retry cannot fix (`AuthFailed`, `HostKeyRejected`, `Unsupported`, …); see
  [Failure behaviour](#failure-behaviour).
- Options validation at start-up: `NetTillerOptions`, `NetTillerActivityOptions` and `SshOptions` of every domain are
  validated when the host starts (`validateOptionsOnStart: true`), so a bad value stops the process before any
  orchestration runs.

## What is in it

| File | Shows |
|---|---|
| `Program.cs` | storage and the `TaskHubClient`, the two credential domains (one `AddNetTillerActivities` call and one `UseSshProtocol` call each, options bound and validated), the drivers (`AddDefaultDrivers`) and template packs (`AddDefaultTemplates`), the `linux` running-configuration command, the driver |
| `RestConf` switch in `Program.cs` | `Sample:RestConf:Enabled` (off) adds `UseRestConfProtocol("NetTiller:RestConf")` and `AddNetTillerRestConfActivities()`; see the section below |
| `NetConf` switch in `Program.cs` | `Sample:NetConf:Enabled` (off) adds `UseNetConfProtocol("NetTiller:NetConf")`, `AddNetTillerNetConfActivities()` and `AddNetTillerNetConfOrchestrations()`; see the section below |
| `appsettings.json` | placeholders only (`CHANGE_ME…`); options for both domains under `NetTiller` and `NetTiller:Lab`, their activity options under `NetTiller:Activities` and `NetTiller:Lab:Activities`, their SSH options (host key pins) under `NetTiller:Ssh` and `NetTiller:Lab:Ssh`; the `Sample` section |
| `inventory.json` | the static inventory: names, hosts, device types, `ServiceKey`, site, role, tags (documentation addresses `192.0.2.x`) |
| `Scenarios.cs` | the orchestration inputs (O2, O3, O4, O6) for the `linux` driver, built from the `*V2` contracts of `NetTiller.DTFx.Abstractions` |
| `SampleDriver.cs` | starts one orchestration through `TaskHubClient`, waits, logs the outcome, stops the host |
| `SampleInventory.cs`, `SampleOptions.cs` | inventory loading and the `Sample` options |

### Registration

`Program.cs` registers each credential domain with one `AddNetTillerActivities` call. It binds `NetTillerOptions` from the
section and `NetTillerActivityOptions` from `<section>:Activities` (both under the name of the service key), validates
them at start-up, and registers the Core client and the activities. It registers no output parser and no driver beyond the
generic one: the host chooses them, and a host that leaves out either one fails to start
([registration of the Durable Task activities](../../../docs/guide/nettiller/durable-task/activities.md#registration)):

```csharp
worker.AddNetTillerActivities(configurationSectionName: "NetTiller", validateOptionsOnStart: true);                         // default domain
worker.AddNetTillerActivities(configurationSectionName: "NetTiller:Lab", serviceKey: "lab", validateOptionsOnStart: true);  // "lab" domain
```

Name the argument. A single positional string, `AddNetTillerActivities("NetTiller")`, is the **service key**, not a
section name, and binds nothing.

The one-call overload does not hand back the Core builder, and `AddNetTillerActivities` adds no wire protocol, so the
drivers, the SSH transport and the template engine are added with separate `AddNetTiller` calls (registrations of the
same key are merged; nothing is bound or duplicated):

```csharp
services.AddNetTiller(configure: null)
    .ConfigureDrivers(drivers => drivers.AddDefaultDrivers().UpdateLinuxDriver(options => options.RunningConfigCommand = linuxRunningConfigCommand))
    .UseSshProtocol("NetTiller:Ssh", validateOptionsOnStart: true)                           // default domain
    .UseTextExtractTemplates(static templates => templates.AddDefaultTemplates());

services.AddNetTiller(configure: null, serviceKey: "lab")
    .UseSshProtocol("NetTiller:Lab:Ssh", validateOptionsOnStart: true);                      // "lab" domain
```

The driver registry and the template engine belong to the whole container, so the single `ConfigureDrivers` and
`UseTextExtractTemplates` calls serve both domains. `linuxRunningConfigCommand` is
`Sample:LinuxRunningConfigCommand`, `cat /etc/ssh/sshd_config` unless you set another. Without it the `linux` driver
has no "show configuration" command and `o4` ends `Unsupported`. Telnet is not added by this sample: a device that must be reached over Telnet needs the `NetTiller.Protocol.Telnet` package,
`UseTelnetProtocol()` in a keyed domain of its own and `TelnetOptions.Allow`.

Storage and the client are registered like this:

```csharp
services.AddDurableTaskServerStorageGrpc(options => options.BaseAddress = backend);   // IOrchestrationService / IOrchestrationServiceClient over gRPC
services.TryAddSingleton(serviceProvider => new TaskHubClient(
    serviceProvider.GetRequiredService<IOrchestrationServiceClient>(),
    new TypelessJsonDataConverter(),
    serviceProvider.GetService<ILoggerFactory>()));
```

`TypelessJsonDataConverter` is the wire format of the orchestration inputs and results; the driver deserializes the
orchestration output with the same converter. When the backend URL is loopback, the sample accepts the development
certificate of the backend; it never disables certificate validation for another address.

### RESTCONF activities (off by default)

With `Sample:RestConf:Enabled` unset or `false` (the same key as in `samples/Web/NetTiller`), `Program.cs` registers nothing of RESTCONF.
Set it to `true` and the default credential domain also selects RESTCONF, with its options in `NetTiller:RestConf`, and the worker
registers the RESTCONF activities with `AddNetTillerRestConfActivities()`, which adds the `RestConf` activities pack. The `lab` domain has none.

```bash
dotnet run --project samples/Web/NetTillerDTFxWorker -- \
  --Sample:RestConf:Enabled=true \
  --NetTiller:RestConf:Tls:ServerCertificatePins:0=<pin>
```

- **The pin** is the SHA-256 of the subject public key info of the certificate of the device, in base64 (how to compute it is in the
  RESTCONF chapter of the guide). `appsettings.json` holds the placeholder `CHANGE_ME_PIN`, which is not a pin: the host refuses to start with
  RESTCONF on until it is replaced.
- **The device type.** A device that has no command line is reached with the device type `endpoint_only`, which the request of an activity names;
  the `linux` of the domain stays the default for the SSH activities.
- **No write is gated.** The sample registers no command policy, approval hook or session write gate for RESTCONF, so the write activities of an orchestration
  write whatever their request says once the switch is on. Add a gate (`RestConfWriteGate` of `samples/Web/NetTiller` is an example) before
  pointing a worker at a real device.
- **No scenario** of this sample contacts a RESTCONF device, because it has none. The registration was checked by starting the host with the
  switch off, with it on and the placeholder (refused with an options validation error naming `Tls.ServerCertificatePins`), and with it on and a
  valid pin (starts). The activities themselves are described in the RESTCONF chapter of the guide.

### NETCONF activities (off by default)

With `Sample:NetConf:Enabled` unset or `false` (the same key as in `samples/Web/NetTiller`), `Program.cs` registers nothing of
NETCONF. Set it to `true` and the default credential domain also selects NETCONF over TLS, with its options in
`NetTiller:NetConf`, and the worker registers the NETCONF activities and the orchestration with
`AddNetTillerNetConfActivities()` and `AddNetTillerNetConfOrchestrations()`. The
`lab` domain has none. A orchestration names a NETCONF device with the device type `endpoint_only`.

```bash
  --Sample:NetConf:Enabled=true \
  --NetTiller:NetConf:Tls:TrustMode=PinnedOnly \
  --NetTiller:NetConf:Tls:ServerCertificatePins:0=<pin>
```

- **A client certificate is needed** to reach a device, and this sample supplies none: add an `IDeviceCredentialProvider` that
  returns the certificate and key, or set `Tls.ClientCertificateSelector`. The user name and password of the `NetTiller`
  section are not sent over NETCONF, and a call that would use them is refused.
- **No write is gated.** The sample registers no command policy, approval hook or session write gate for NETCONF, so the write
  activities of a orchestration write whatever their request says once the switch is on. Add a gate (`NetConfChangeControl` of
  `samples/Web/NetTiller` is an example) before that matters.
- **No scenario** of this sample contacts a NETCONF device, because it has none. The registration was checked by starting the host with the
  switch on and no Durable Task server: the host starts.

## Configuration

`appsettings.json` holds placeholders, never real secrets. `Host.CreateApplicationBuilder` layers configuration in this
order (later wins): `appsettings.json`, `appsettings.{Environment}.json`, user secrets (**Development only**),
environment variables, command line.

```bash
# User secrets (the launch profile sets DOTNET_ENVIRONMENT=Development; the project has a UserSecretsId)
dotnet user-secrets set "NetTiller:Username" "netops" --project samples/Web/NetTillerDTFxWorker
dotnet user-secrets set "NetTiller:Password" "<password>" --project samples/Web/NetTillerDTFxWorker
dotnet user-secrets set "NetTiller:Lab:Password" "<password>" --project samples/Web/NetTillerDTFxWorker
dotnet user-secrets set "NetTiller:Lab:PrivilegedModeSecret" "<sudo or enable password>" --project samples/Web/NetTillerDTFxWorker

# Environment variables ('__' is the section separator)
export NetTiller__Password='<password>'
export NetTiller__Lab__Password='<password>'

# Command line: the only way to set keys that contain dots, such as an IP address
dotnet run --project samples/Web/NetTillerDTFxWorker -- "--NetTiller:Ssh:HostKeyFingerprints:192.0.2.10@22=SHA256:<43 base64 characters>"
```

Host keys are verified in `Strict` mode: a host without an entry in `Ssh:HostKeyFingerprints` (the options of the SSH
package, `UseSshProtocol("NetTiller:Ssh")`) is refused **before** a socket is opened (`HostKeyRejected`). Each domain has its own
dictionary, so pin the host under both `NetTiller:Ssh` and `NetTiller:Lab:Ssh`. The host key, jump host and keep-alive
settings are not keys of the `NetTiller` section itself: they belong to the transport package (`NetTiller:Ssh`), which is
why `appsettings.json` carries an `Ssh` block per domain. In configuration write endpoint pins as `host@port` (for example
`192.0.2.10@2222`): a key containing `:` cannot be bound, because the configuration system treats `:` as its path
separator. `Ssh:HostKeyVerification=AcceptAny` is for throw-away labs only.

`PrivilegedModeSecret` is the enable password, or on Linux the `sudo` password: the `linux` driver's configuration mode is `sudo -s`,
and a client with a `PrivilegedModeSecret` elevates on every session. This sample gives it to the `lab` domain only, so `edge-linux-1`
stays unprivileged and `lab-linux-1` (O6) runs as root.

The sample's own settings live in the `Sample` section:

| Setting | Meaning |
|---|---|
| `Sample:Run` | `none` (default: worker only), `o2`, `o3`, `o4`, `o6` or `o6-rollback` |
| `Sample:Device` | inventory name for the single-device scenarios (default: the first device) |
| `Sample:InventoryPath` | inventory file; relative paths are tried in the current directory, then next to the application |
| `Sample:BackendUrl` | the Durable Task server, default `https://localhost:9001` (`http://localhost:9000` on macOS, where the development certificate is not trusted by default); an `http://` URL switches on unencrypted HTTP/2 (the backend listens on both) |
| `Sample:HistoryDirectory` | when set, each started orchestration's history JSON is written there (a storage provider that cannot return history is reported and the scenario goes on) |
| `Sample:LinuxRunningConfigCommand` | the command the `linux` driver runs to read its running configuration (default `cat /etc/ssh/sshd_config`); `Program.cs` reads it at start-up, and it is what `o4` backs up |

The activities record their metrics on the `GoldBull.DTFx` meter. This sample exports no telemetry; a host that does must
add that meter (`AddMeter("GoldBull.DTFx")`).

## Scenarios

| `Sample:Run` | Orchestration | Shows |
|---|---|---|
| `o2` | `NetTiller/Device/RunCommands` | four commands on one device; the last one prints more than `MaxOutputLength`, so it comes back truncated |
| `o3` | `NetTiller/Fleet/RunCommands` | the whole inventory in waves of 2, each device in its own child orchestration; a failing device does not stop the others (the failure budget defaults to continue); both credential domains |
| `o4` | `NetTiller/Config/Backup` | a configuration backup: reads the running configuration and returns the redacted snapshot's hash and length. On `linux` it runs the `RunningConfigCommand` that `Program.cs` registers (`Sample:LinuxRunningConfigCommand`, default `cat /etc/ssh/sshd_config`). A driver without a configuration command ends in `Unsupported` (refused before connecting, not retried); `linux` is one until a command is registered |
| `o6` | `NetTiller/Config/Push` | guard, apply, verify. The first run applies; the next run finds the change already there (`AlreadyApplied`) |
| `o6-rollback` | `NetTiller/Config/Push` | the same push with a verification that can never pass: the orchestration checks again after durable timers (2 s first, then growing by half each time) until the 10-second verification timeout is over, then runs the rollback commands (`RolledBack`) |

The push edits `/tmp/nt-sample.conf` on the device. The `linux` driver cannot save a configuration, and the command
registered for it reads `sshd_config`, not the file the push edits, so the sample turns off `BackupBeforeChange`,
`CaptureAfterChange` and the save; on a network platform keep the defaults and you also get before and after hashes.

The running-configuration command runs in the session's shell, as root for a domain that has a `PrivilegedModeSecret` (here `lab`, not
the default domain). The backup is whatever the command prints: the session does not look at an exit status. `linux`
still has no save command, so keep the push's save mode at `None` or `SaveIfSupported`. Details are in
[Linux, sudo and `RunningConfigCommand`](../../../docs/guide/nettiller/07b-platform-notes-and-experimental-drivers.md#73-linux-sudo-and-runningconfigcommand).

The driver logs the outcome of the scenario it ran, shaped like this (the message templates of `SampleDriver.cs`; the
values depend on your device):

```text
Started NetTiller/Device/RunCommands V2 as nt-O2-<guid>.
Instance nt-O2-<guid> finished: status <status>, output <n> chars.
History: <n> events, <n> chars (<event type>=<count>, …).
Device <name>: <outcome>, error code <code or ->. <short excerpt of the error>
  command '<command>': <ok or error code>, <n> chars, truncated <True|False>: <short excerpt>
```

## Run it against a local OpenSSH container

Requires Docker and the .NET 10 SDK. Everything stays on `127.0.0.1`. Use two terminals plus this one for the setup, all
from the repository root.

```bash
# 1. A throw-away SSH server (Alpine, user "netops", sudo needs the password)
docker run -d --name nt-agent-ssh -p 127.0.0.1:2225:2222 \
  -e PUID=1000 -e PGID=1000 -e TZ=UTC -e PASSWORD_ACCESS=true \
  -e USER_NAME=netops -e USER_PASSWORD='<choose-a-password>' -e SUDO_ACCESS=true \
  lscr.io/linuxserver/openssh-server:latest

# 2. Pin its host key (compare the fingerprint if a run reports HostKeyRejected)
ssh-keyscan -p 2225 -t ed25519 127.0.0.1 2>/dev/null | ssh-keygen -lf -

# 3. An inventory that points at the container: two devices, one per credential domain
cat > /tmp/nt-inventory.json <<'EOF'
{
  "Devices": [
    { "Name": "edge-linux-1", "Host": "127.0.0.1", "Port": 2225, "DeviceType": "linux", "Tags": { "environment": "lab" } },
    { "Name": "lab-linux-1", "Host": "127.0.0.1", "Port": 2225, "DeviceType": "linux", "ServiceKey": "lab", "Tags": { "environment": "lab" } }
  ]
}
EOF
```

```bash
# Terminal 1: the Durable Task server (gRPC on https://localhost:9001 and http://localhost:9000, in-memory storage)
dotnet run --project samples/Web/DTFx/Backend
```

The backend serves HTTPS with the ASP.NET Core development certificate, which has to exist (`dotnet dev-certs https`
creates it); the worker accepts it without trusting it, because the backend address is loopback. To skip TLS, add
`--Sample:BackendUrl=http://localhost:9000` to the worker command below.

```bash
# Terminal 2: a worker that runs one scenario and exits. Put your fingerprint in FP.
export NetTiller__Username=netops NetTiller__Password='<password>'
export NetTiller__Lab__Username=netops NetTiller__Lab__Password='<password>' NetTiller__Lab__PrivilegedModeSecret='<password>'
FP='SHA256:<fingerprint from step 2>'

dotnet run --project samples/Web/NetTillerDTFxWorker -- \
  --Sample:InventoryPath=/tmp/nt-inventory.json \
  "--NetTiller:Ssh:HostKeyFingerprints:127.0.0.1@2225=$FP" "--NetTiller:Lab:Ssh:HostKeyFingerprints:127.0.0.1@2225=$FP" \
  --Sample:Run=o2 --Sample:Device=edge-linux-1
```

Repeat the last command with `--Sample:Run=o3`, `o4`, `o6` (twice), `o6-rollback` and `--Sample:Device=lab-linux-1`.
Each run starts a worker, starts one orchestration, logs the outcome and stops; add
`--Sample:HistoryDirectory=/tmp/nt-history` to keep the history JSON. Without `Sample:Run` the process is a plain worker
that serves orchestrations started by any DTFx client, and it keeps running until you stop it (Ctrl+C). It also starts
and keeps running when no Durable Task server answers: start-up validates the options and builds the worker, and at the
default log levels the process then writes its start-up lines (the host's, and NetTiller's line that counts the features in
force) and the driver's "plain worker" line. A scenario
run does need the server: when the server does not accept the new instance within 30 seconds, the driver logs a warning
that names the orchestration and `Sample:BackendUrl`, and the process exits.

```bash
# Clean up: Ctrl+C the backend, then
docker rm -f nt-agent-ssh
rm -f /tmp/nt-inventory.json
```

## Failure behaviour

The orchestrations decide what to retry from the error code the activity raised (`[NT:<Code>]` in the failure reason).
The read-only activities (a command run, a configuration read, and the guard, backup and verification reads of a push)
are retried by the orchestration with the input's `Retry` policy, unless the code is one a retry cannot fix: `AuthFailed`,
`HostKeyRejected`, `Unsupported`, `ConfigRejected`, `CommandRejected`, `TemplateNotFound`, `CommitOutcomeUnknown`,
`OutputLimitExceeded`, `PatternTimeout`, `ReadIncomplete`, `TimeoutAfterChange`, `ConnectionLostAfterChange`,
`PromptLostAfterChange`, `ParseFailedAfterChange` and `UnknownAfterChange`. The activities that change a device (apply, commit, rollback)
are never retried by the orchestration. The retry policy in `Scenarios.cs` is 3 attempts, the first retry after 2 s and
the second after 4 s (the interval doubles, capped at 10 s).

The command runs of `Scenarios.cs` declare that their commands only read (`Intent = DeviceCommandIntent.ReadOnly`).
Without the declaration a read that times out after a command was sent, and the activity's own time limit, are
`TimeoutAfterChange`, an unclassified failure is `UnknownAfterChange`, and the retry policy does not send the commands
again.

| Cause | Error code | Retried |
|---|---|---|
| the connection cannot be established (refused, unreachable) | `ConnectFailed` | yes, up to 3 attempts |
| connect, read or the activity itself does not finish in time (`ConnectionTimeout` 15 s, `ReadTimeout` 10 s and `ActivityTimeout` 2 min here) | `Timeout` | yes, up to 3 attempts (a command run that does not declare `ReadOnly` reports `TimeoutAfterChange` once a command was sent or at the activity limit: no) |
| wrong password (`--NetTiller:Password=wrong`) | `AuthFailed` | no |
| wrong sudo password (`--NetTiller:Lab:PrivilegedModeSecret=wrong`) | `AuthFailed` | no |
| host without a pinned fingerprint in `Strict` mode | `HostKeyRejected` | no |
| `o4` on a device type with no configuration command (`linux` without a registered `RunningConfigCommand`) | `Unsupported` | no |
| a request the activity's request policy refuses (for example a differing host with `AllowRequestConnectionOverride` off) | `Unsupported` | no |
| a configuration line the device rejects during a push | `ConfigRejected` | no |

To inject a fault, add a device to your inventory (for example
`{ "Name": "refused-1", "Host": "127.0.0.1", "Port": 1, "DeviceType": "linux" }` with
`--NetTiller:Ssh:HostKeyVerification=AcceptAny`, because that address has no pinned fingerprint and a pinless host is
refused before any connection is made) or start the worker with a wrong password. The orchestrations catch the activity
failure and return it in the result, so the instance **status is `Completed`**; read the outcome and error code from the
result, and the attempts from the history (each attempt is a scheduled task). Only an input the orchestration
refuses before it schedules anything (for example a duplicate device name or too many targets) ends the instance as
failed, and the driver then logs that the orchestration did not complete.

## Security notes

- No credential is part of an orchestration input or result: `DeviceTargetV2` has no credential members, and the
  credentials of a domain come from its `NetTillerOptions`. The activities bound device output and remove the secret
  values the domain's options hold from text before it is returned in a result or a failure.
- **Configuration commands are input.** The commands of a push (and every command of a run) are stored verbatim in the
  orchestration input and history. Redaction applies to device *output*, not to these inputs, so never put a secret in a
  push command; use a device-side mechanism (a secret reference, a file already on the device) instead.
- Command and configuration output is bounded by `MaxOutputLength` and `MaxConfigLength` in `NetTillerActivityOptions`.
- `AllowRequestConnectionOverride` (default `false`) pins a domain to its configured target: with `false` a request
  fails with `Unsupported` only when a value **differs** from the domain's configured `Host`, `Port` or `DeviceType`;
  an equal value is not an override, and orchestrations always send the host, port and device type of their target. With
  `true` a request may name a different host, port or device type, which redirects the domain's credentials to any
  host and port. The two domains here configure no `Host` (each serves many inventory devices), so they set `true`
  explicitly, and the sample accepts inventory names from callers, as below. Use the default for a domain that serves
  one configured device.
- The sample connects only to inventory devices; an orchestration input names a host, so accept inventory *names* from
  callers and resolve them to hosts yourself, as `SampleInventory` does.
- The sample accepts the backend's development certificate only for a loopback backend address. A remote Durable Task
  server is reached with normal certificate validation.
