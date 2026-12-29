# Web.NetTillerWorker — NetTiller on a Workflow worker

A Workflow worker that hosts the NetTiller device **steps** (`NetTiller.Workflow.Steps`) and the nine
**workflows** (`NetTiller.Workflow`), plus a small hosted `SampleDriver` that starts workflows through the workflow
client so you can watch them run. It is the workflow-engine counterpart of
[`samples/Web/NetTiller`](../NetTiller/README.md), which uses the same NetTiller library without the workflow engine.

## What it proves

- The worker wiring: `AddWorkflowWorker(worker => …)` with `AddNetTillerWorkflows()` and one `AddNetTillerSteps(...)`
  call per credential domain (the default one and a keyed `lab` one), one `AddNetTiller(...).UseSshProtocol(...)` call per domain for
  the SSH transport, every vendor driver and template pack added once for both domains, and storage over HTTP against a
  remote `Workflow.Api` deployment (`AddHttpWorkflowStore` + `AddWorkflowClient`), exactly like
  `samples/Web/WorkflowWorker`.
- Two credential domains, each with its own `NetTillerOptions` **and** `NetTillerStepOptions`, bound under the same
  name as the service key: the unnamed instance for the default steps, the instance named `lab` for the steps
  registered with `serviceKey: "lab"`. An inventory device with `"ServiceKey": "lab"` is routed to the `lab` steps
  (`lab/NetTiller/Command/Send`, …) and therefore to the `lab` credentials.
- Workflow inputs and history carry **no credentials**: a device is a name, host, port, device type, service key
  and tags. Credentials come from the worker's options.
- Bounded results: command output is cut at `MaxOutputLength` (4096 here) and flagged `truncated`.
- Failure handling by error code: retriable failures (`ConnectFailed`, `Timeout`) are retried by the workflow with
  a short backoff; non-retriable ones (`AuthFailed`, `HostKeyRejected`, `Unsupported`, …) are attempted once. The
  failed command, probe and configuration results also carry a `FailureKind` and `IsRetriable`; this sample logs
  only the error code. A malformed workflow input is refused before any step is scheduled, with one error that
  lists every problem (the instance fails, and the driver logs that the workflow did not complete).
- Command runs declare that their commands only read (`Intent = DeviceCommandIntent.ReadOnly` in `Scenarios.cs`).
  Without the declaration a read that times out after a command was sent, and the step's own time limit, are
  `TimeoutAfterChange`, an unclassified failure is `UnknownAfterChange`, and the retry policy does not send the
  commands again.
- Contract version `V2`: the workflows and steps run as version `V2` (the sample reads the version from
  `NetTillerWorkflowConstants`, so it never spells it), and the DTOs are the `*V2` types.

## What is in it

| File | Shows |
|---|---|
| `Program.cs` | storage, the two credential domains (one `AddNetTillerSteps` call each, options bound and validated, and one `UseSshProtocol` call each for the SSH transport), the drivers (`AddDefaultDrivers`) and template packs (`AddDefaultTemplates`), the `linux` running-configuration command, `GracefulStopTimeout` set above `StepTimeout`, the driver |
| `RestConf` switch in `Program.cs` | `Sample:RestConf:Enabled` (off) adds `UseRestConfProtocol("NetTiller:RestConf")` and `AddNetTillerRestConfSteps()`; see the section below |
| `NetConf` switch in `Program.cs` | `Sample:NetConf:Enabled` (off) adds `UseNetConfProtocol("NetTiller:NetConf")`, `AddNetTillerNetConfSteps()`; see the section below |
| `appsettings.json` | placeholders only (`CHANGE_ME…`); options for both domains under `NetTiller` and `NetTiller:Lab`, their SSH options (host key pins) under `NetTiller:Ssh` and `NetTiller:Lab:Ssh`; the `WorkflowWorker` section (`BaseAddress`, `HubName`, `ApiKey`) |
| `inventory.json` | the static inventory: names, hosts, device types, `ServiceKey`, site, role, tags (documentation addresses `192.0.2.x`) |
| `Scenarios.cs` | the workflow inputs (O2, O3, O4, O6) for the `linux` driver |
| `SampleDriver.cs` | starts one workflow through `IWorkflowClient`, waits, logs the outcome, stops the host |
| `SampleInventory.cs`, `SampleOptions.cs`, `WorkflowWorkerHostOptions.cs` | inventory loading, the `Sample` options, and the remote store-plane options (same shape as `samples/Web/WorkflowWorker`) |

### Registration

`Program.cs` registers each credential domain with one call. It binds `NetTillerOptions` from the section and
`NetTillerStepOptions` from `<section>:Steps` (both under the name of the service key), validates them at
start-up, and registers the Core client and the steps. It registers no output parser and no driver beyond the generic
one: the host chooses them, and a host that leaves out either one fails to start:

```csharp
worker.AddNetTillerSteps(configurationSectionName: "NetTiller", validateOptionsOnStart: true);                         // default domain
worker.AddNetTillerSteps(configurationSectionName: "NetTiller:Lab", serviceKey: "lab", validateOptionsOnStart: true);   // "lab" domain
```

Name the argument. A single positional string, `AddNetTillerSteps("NetTiller")`, is the **service key**, not a
section name, and binds nothing. See [the registration chapter](../../../docs/guide/nettiller/11a-registration-and-step-catalogue.md#111-registration) for both
overloads.

The one-call overload does not hand back the Core builder, so `Program.cs` adds the drivers, the SSH transport and the
template engine with separate `AddNetTiller` calls (registrations of the same key are merged). The driver registry and
the template engine belong to the whole container, so one call serves both domains:

```csharp
services.AddNetTiller(configure: null)
    .ConfigureDrivers(drivers => drivers.AddDefaultDrivers().UpdateLinuxDriver(options => options.RunningConfigCommand = linuxRunningConfigCommand))
    .UseSshProtocol("NetTiller:Ssh", validateOptionsOnStart: true)                           // default domain
    .UseTextExtractTemplates(static templates => templates.AddDefaultTemplates());

services.AddNetTiller(configure: null, serviceKey: "lab")
    .UseSshProtocol("NetTiller:Lab:Ssh", validateOptionsOnStart: true);                      // "lab" domain
```

`linuxRunningConfigCommand` is `Sample:LinuxRunningConfigCommand`, `cat /etc/ssh/sshd_config` unless you set another.
Without it the `linux` driver has no "show configuration" command and `o4` ends `Unsupported`.

The session protocol is chosen per domain: `Program.cs` selects SSH for each domain with
`UseSshProtocol("<section>:Ssh")` (the domain's own host key pins). A domain has one session protocol, and Telnet is off
by default. It needs the `NetTiller.Protocol.Telnet` package, `UseTelnetProtocol()` in a keyed domain of its own (in the
SSH domain it would replace SSH) and `TelnetOptions.Allow`; while `TelnetOptions.Allow` is off, a device of a Telnet
domain is refused as `Unsupported`, not retried, before any socket opens
([request-override policy](../../../docs/guide/nettiller/11b-conventions-failures-and-options.md#116-request-override-policy)).

Because a step's engine-injected cancellation token means "the worker lost its lease or is shutting down" and not "the
step timed out" (`NetTillerStepExecutor` keeps its own `StepTimeout`-based deadline separate from that token),
the worker's `GracefulStopTimeout` must stay above every domain's `StepTimeout`, otherwise a graceful shutdown could
cancel a step's engine token before its own timeout ever fires. This sample sets it to three minutes against a
two-minute `StepTimeout`.

### RESTCONF steps (off by default)

With `Sample:RestConf:Enabled` unset or `false` (the same key as in `samples/Web/NetTiller`), `Program.cs` registers nothing of RESTCONF.
Set it to `true` and the default credential domain also selects RESTCONF, with its options in `NetTiller:RestConf`, and the worker
registers the RESTCONF steps with `AddNetTillerRestConfSteps()`, which adds the `RestConf` steps pack. The `lab` domain has none.

```bash
dotnet run --project samples/Web/NetTillerWorker -- \
  --Sample:RestConf:Enabled=true \
  --NetTiller:RestConf:Tls:ServerCertificatePins:0=<pin>
```

- **The pin** is the SHA-256 of the subject public key info of the certificate of the device, in base64 (how to compute it is in the
  RESTCONF chapter of the guide). `appsettings.json` holds the placeholder `CHANGE_ME_PIN`, which is not a pin: the host refuses to start with
  RESTCONF on until it is replaced.
- **The device type.** A device that has no command line is reached with the device type `endpoint_only`, which the request of a step names;
  the `linux` of the domain stays the default for the SSH steps.
- **No write is gated.** The sample registers no command policy, approval hook or session write gate for RESTCONF, so the write steps of a workflow
  write whatever their request says once the switch is on. Add a gate (`RestConfWriteGate` of `samples/Web/NetTiller` is an example) before
  pointing a worker at a real device.
- **No scenario** of this sample contacts a RESTCONF device, because it has none. The registration was checked by starting the host with the
  switch off, with it on and the placeholder (refused with an options validation error naming `Tls.ServerCertificatePins`), and with it on and a
  valid pin (starts). The steps themselves are described in the RESTCONF chapter of the guide.

### NETCONF steps (off by default)

With `Sample:NetConf:Enabled` unset or `false` (the same key as in `samples/Web/NetTiller`), `Program.cs` registers nothing of
NETCONF. Set it to `true` and the default credential domain also selects NETCONF over TLS, with its options in
`NetTiller:NetConf`, and the worker registers the NETCONF steps with `AddNetTillerNetConfSteps()`. The
`lab` domain has none. A workflow names a NETCONF device with the device type `endpoint_only`.

```bash
  --Sample:NetConf:Enabled=true \
  --NetTiller:NetConf:Tls:TrustMode=PinnedOnly \
  --NetTiller:NetConf:Tls:ServerCertificatePins:0=<pin>
```

- **A client certificate is needed** to reach a device, and this sample supplies none: add an `IDeviceCredentialProvider` that
  returns the certificate and key, or set `Tls.ClientCertificateSelector`. The user name and password of the `NetTiller`
  section are not sent over NETCONF, and a call that would use them is refused.
- **No write is gated.** The sample registers no command policy, approval hook or session write gate for NETCONF, so the write
  steps of a workflow write whatever their request says once the switch is on. Add a gate (`NetConfChangeControl` of
  `samples/Web/NetTiller` is an example) before that matters.
- **No scenario** of this sample contacts a NETCONF device, because it has none. The registration was checked by starting the host with the
  switch on: it builds its services and then stops at a workflow store that was not there.

## Configuration

`appsettings.json` holds placeholders, never real secrets. `Host.CreateApplicationBuilder` layers configuration in this
order (later wins): `appsettings.json`, `appsettings.{Environment}.json`, user secrets (**Development only**),
environment variables, command line.

```bash
# User secrets (the launch profile sets DOTNET_ENVIRONMENT=Development; the project has a UserSecretsId)
dotnet user-secrets set "NetTiller:Username" "netops" --project samples/Web/NetTillerWorker
dotnet user-secrets set "NetTiller:Password" "<password>" --project samples/Web/NetTillerWorker
dotnet user-secrets set "NetTiller:Lab:Password" "<password>" --project samples/Web/NetTillerWorker
dotnet user-secrets set "NetTiller:Lab:PrivilegedModeSecret" "<sudo or enable password>" --project samples/Web/NetTillerWorker

# Environment variables ('__' is the section separator)
export NetTiller__Password='<password>'
export NetTiller__Lab__Password='<password>'

# Command line: the only way to set keys that contain dots, such as an IP address
dotnet run --project samples/Web/NetTillerWorker -- "--NetTiller:Ssh:HostKeyFingerprints:192.0.2.10@22=SHA256:<43 base64 characters>"
```

Host keys are verified in `Strict` mode: a host without an entry in `Ssh:HostKeyFingerprints` (the options of the SSH
package, `UseSshProtocol("NetTiller:Ssh")`) is refused **before** a socket is opened (`HostKeyRejected`). Each domain has its own
dictionary, so pin the host under both `NetTiller:Ssh` and `NetTiller:Lab:Ssh`. The host key, jump host and Telnet settings
are not keys of the `NetTiller` section itself: they belong to the transport packages (`NetTiller:Ssh`, and
`NetTiller:Telnet` with `Allow` for the Telnet package, which this sample does not add). A pin names either a host or one endpoint. The lookup tries `host:port`, then `host@port`, then the bare
`host`, and an endpoint entry is authoritative: if it does not match, the `host` entry is not consulted. In
configuration write endpoint pins as `host@port` (for example `192.0.2.10@2222`): a key containing `:` cannot be bound,
because the configuration system treats `:` as its path separator. Two devices on one address with different ports can
therefore carry different fingerprints. `Ssh:HostKeyVerification=AcceptAny` is for throw-away labs only.

`PrivilegedModeSecret` is the enable password, or on Linux the `sudo` password: the `linux` driver's configuration mode is `sudo -s`,
and a client with a `PrivilegedModeSecret` elevates on every session. This sample gives it to the `lab` domain only, so `edge-linux-1`
stays unprivileged and `lab-linux-1` (O6) runs as root.

`WorkflowWorker:BaseAddress`, `:HubName` and `:ApiKey` point this worker at a remote `Workflow.Api` deployment's store
plane, the same shape `samples/Web/WorkflowWorker` uses. The placeholder address is `https://localhost:5443`, where the
`Web.WorkflowApi (approvals demo)` launch profile of `samples/Web/WorkflowApi` listens (the profile without a name has no
address of its own, and `https://localhost:9001` is the port of the DTFx sample's backend). That API has no settings file: it needs at least
one task hub with a connection string, named like the worker's `HubName`, and the authentication keys of the first terminal below; the
step-by-step recipe with a PostgreSQL container is in [the workflow screens contributor notes](../../../docs/dev/ui/workflow-screens.md).

The sample's own settings live in the `Sample` section:

| Setting | Meaning |
|---|---|
| `Sample:Run` | `none` (default: worker only), `o2`, `o3`, `o4`, `o6` or `o6-rollback` |
| `Sample:Device` | inventory name for the single-device scenarios (default: the first device) |
| `Sample:InventoryPath` | inventory file; relative paths are tried in the current directory, then next to the application |
| `Sample:HistoryDirectory` | when set, each started workflow's history JSON is written there |
| `Sample:LinuxRunningConfigCommand` | the command the `linux` driver runs to read its running configuration (default `cat /etc/ssh/sshd_config`); `Program.cs` reads it at start-up, and it is what `o4` backs up |

## Scenarios

| `Sample:Run` | Workflow | Shows |
|---|---|---|
| `o2` | `NetTiller/Device/RunCommands` | four commands on one device; the last one prints more than `MaxOutputLength`, so it comes back truncated |
| `o3` | `NetTiller/Fleet/RunCommands` | the whole inventory in waves of 2; a failing device does not stop the others; both credential domains |
| `o4` | `NetTiller/Config/Backup` | a configuration backup: reads the running configuration and returns the redacted snapshot's hash and length. On `linux` it runs the `RunningConfigCommand` that `Program.cs` registers (`Sample:LinuxRunningConfigCommand`, default `cat /etc/ssh/sshd_config`). A driver without a configuration command ends in `Unsupported` (attempted once, not retried); `linux` is one until a command is registered |
| `o6` | `NetTiller/Config/Push` | guard, apply, verify. The first run applies; the next run finds the change already there (`AlreadyApplied`) |
| `o6-rollback` | `NetTiller/Config/Push` | the same push with a verification that can never pass: the verifier checks again, 2 s apart and growing by half each time, until 10 seconds have passed since its first check, then the rollback commands run (`RolledBack`) |

The push edits `/tmp/nt-sample.conf` on the device. The `linux` driver cannot save a configuration, and the command
registered for it reads `sshd_config`, not the file the push edits, so the sample turns off `BackupBeforeChange`,
`CaptureAfterChange` and the save; on a network platform keep the defaults and you also get before and after hashes.

The running-configuration command runs in the session's shell, as root for a domain that has a `PrivilegedModeSecret` (here `lab`, not
the default domain). The backup is whatever the command prints: the session does not look at an exit status. `linux`
still has no save command, so keep the push's save mode at `None` or `SaveIfSupported`. Details are in
[Linux, sudo and `RunningConfigCommand`](../../../docs/guide/nettiller/07b-platform-notes-and-experimental-drivers.md#73-linux-sudo-and-runningconfigcommand).

## Run it against a local OpenSSH container

Requires Docker and the .NET 10 SDK. Everything stays on `127.0.0.1`. Use two terminals plus this one for the setup, all
from the repository root.

```bash
# 1. A throw-away SSH server (Alpine, user "netops", sudo needs the password)
docker run -d --name nt-agent-ssh -p 127.0.0.1:2225:2222 \
  -e PUID=1000 -e PGID=1000 -e TZ=UTC -e PASSWORD_ACCESS=true \
  -e USER_NAME=netops -e USER_PASSWORD='<choose-a-password>' -e SUDO_ACCESS=true \
  lscr.io/linuxserver/openssh-server:latest

# 2. Pin its host key (the sample negotiated ED25519 with this image; compare the fingerprint if a run reports HostKeyRejected)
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
# Terminal 1: a Workflow.Api deployment (HTTPS on https://localhost:5443 with the approvals demo profile, PostgreSQL storage).
# The API refuses to start without a task hub that has a connection string, and the hub's name is the worker's WorkflowWorker:HubName.
# The workflow database must exist with the core and workflow scripts applied (database/postgresql). The API key is one
# you make up (openssl rand -hex 32), given to the API here and to the worker below as WorkflowWorker__ApiKey; the
# authority and audience are the ones of your identity provider.
export WorkflowApi__Authentication__Authority="https://your-identity-provider"
export WorkflowApi__Authentication__Audience="your-api-audience"
export WorkflowApi__Authentication__ApiKeys__0__Key="<the key you made up>"
export WorkflowApi__Authentication__ApiKeys__0__Scopes="workflow.store"
dotnet run --project samples/Web/WorkflowApi --launch-profile "Web.WorkflowApi (approvals demo)" -- \
  "--WorkflowApi:TaskHubs:nettiller-worker-sample:ConnectionString=Host=localhost;Database=postgres;Username=postgres;Password=<password>"
```

```bash
# Terminal 2: a worker that runs one scenario and exits. Put your fingerprint in FP.
export WorkflowWorker__ApiKey='<the key you made up>'
export NetTiller__Username=netops NetTiller__Password='<password>'
export NetTiller__Lab__Username=netops NetTiller__Lab__Password='<password>' NetTiller__Lab__PrivilegedModeSecret='<password>'
FP='SHA256:<fingerprint from step 2>'

dotnet run --project samples/Web/NetTillerWorker -- \
  --Sample:InventoryPath=/tmp/nt-inventory.json \
  "--NetTiller:Ssh:HostKeyFingerprints:127.0.0.1@2225=$FP" "--NetTiller:Lab:Ssh:HostKeyFingerprints:127.0.0.1@2225=$FP" \
  --Sample:Run=o2 --Sample:Device=edge-linux-1
```

Repeat the last command with `--Sample:Run=o3`, `o4`, `o6` (twice), `o6-rollback` and `--Sample:Device=lab-linux-1`.
Each run starts a worker, starts one workflow, prints the outcome and stops; add
`--Sample:HistoryDirectory=/tmp/nt-history` to keep the history JSON. Without `Sample:Run` the process is a plain worker
that serves workflows started by any workflow client.

```bash
# Clean up: Ctrl+C the backend, then
docker rm -f nt-agent-ssh
rm -f /tmp/nt-inventory.json
```

## Failure behaviour, observed

Run `o2` against a target that cannot work and read the history (`stepScheduled` = attempts, `timerCreated` = backoff
waits). The retry policy in `Scenarios.cs` is 3 attempts, 2 s then 4 s apart.

| Cause | Error code | Attempts | Retried |
|---|---|---|---|
| port refused (`::1` port 1, an immediate RST) | `ConnectFailed` | 3 | yes |
| name that does not resolve | `ConnectFailed` | 3 | yes |
| port that silently drops packets (IPv4 loopback closed port on WSL2) | `Timeout` (after `ConnectionTimeout`, 15 s here) | 3 | yes |
| wrong password (`--NetTiller:Password=wrong`) | `AuthFailed` | 1 | no |
| wrong sudo password (`--NetTiller:Lab:PrivilegedModeSecret=wrong`) | `AuthFailed` | 1 | no |
| host without a pinned fingerprint | `HostKeyRejected` | 1 | no |
| device of a Telnet domain (`UseTelnetProtocol()`) while `TelnetOptions.Allow` is off | `Unsupported` | 1 | no |
| `o4` on a device type with no configuration command (`linux` without a registered `RunningConfigCommand`) | `Unsupported` | 1 | no |

To inject a fault, add a device to your inventory (for example
`{ "Name": "refused-1", "Host": "::1", "Port": 1, "DeviceType": "linux" }` with
`--NetTiller:Ssh:HostKeyVerification=AcceptAny` and `--NetTiller:Lab:Ssh:HostKeyVerification=AcceptAny`, because `::1` has no pinned fingerprint) or start the worker with a wrong
password. The workflows catch the step failure and return it in the result, so the instance **status is
`Completed`**; read the outcome and error code from the result and the retries from the history.

## Security notes

- No credential reaches a workflow input, result or history. While building this sample the history JSON, the
  worker log and the session log (`NetTiller:SessionLogDirectory`) of every scenario above were searched for the
  passwords and held none.
- **Configuration commands are input.** The commands of a push (and every command of a run) are stored verbatim in the
  workflow input and history. Redaction applies to device *output*, not to these inputs, so never put a secret in a
  push command; use a device-side mechanism (a secret reference, a file already on the device) instead.
- Command and configuration output is bounded by `MaxOutputLength` and `MaxConfigLength` in `NetTillerStepOptions`.
- `AllowRequestConnectionOverride` (default `false`) pins a domain to its configured target: with `false` a request
  fails with `Unsupported` only when a value **differs** from the domain's configured `Host`, `Port` or `DeviceType`;
  an equal value is not an override, and workflows always send the host, port and device type of their target. With
  `true` a request may name a different host, port or device type, which redirects the domain's credentials to any
  host and port. The two domains here configure no `Host` (each serves many inventory devices), so they set `true`
  explicitly, and the sample accepts inventory names from callers, as below. Use the default for a domain that serves
  one configured device.
- The sample connects only to inventory devices; a workflow input names a host, so accept inventory *names* from
  callers and resolve them to hosts yourself, as `SampleInventory` does.
