# Web.NetTiller — NetTiller in plain ASP.NET Core (no workflow engine)

A minimal API that drives network devices over SSH with `NetTiller.Core`, using nothing but
`Microsoft.Extensions.DependencyInjection`, the ASP.NET Core host and `BackgroundService`.

## What it proves

The standalone guarantee: `NetTiller*` works in any DI / Generic Host / ASP.NET application and **never needs the workflow engine**.

- The project declares exactly six NetTiller project references: `NetTiller.Core`, `NetTiller.Drivers` (every vendor
  driver and template pack), `NetTiller.Health` (the health checks), `NetTiller.Protocol.Ssh` (the SSH transport package),
  `NetTiller.Protocol.RestConf` (RESTCONF, used only when switched on) and `NetTiller.Templates.TextExtract` (the template engine). No `Workflow`, `Workflow.Abstractions` or any other
  `GoldBull.Workflow*` assembly is reachable from it.
- No architecture rule checks this sample's references: nothing under `src/` or `test/` may depend on it, so removing it
  means dropping it from `dotnet-projects.slnx` and the solution filters and nothing else. The guarantee itself is
  enforced on the `NetTiller*` projects by `test/architecture` (`NetTillerStandaloneRuleTests`) and proven at run
  time by `test/nettiller/Integration/Standalone`, which hosts a real ASP.NET Core application and a Generic Host worker
  and asserts that no workflow engine assembly is loaded. You can check this sample's restore graph yourself:

  ```bash
  dotnet list samples/Web/NetTiller/Web.NetTiller.csproj package --include-transitive | grep -i 'GoldBull.Workflow'
  # prints nothing
  ```

## What is in it

| Piece | Shows |
|---|---|
| `AddNetTiller("NetTiller", validateOptionsOnStart: true).ConfigureDrivers(d => d.AddDefaultDrivers()).UseSshProtocol("NetTiller:Ssh", ...).UseTextExtractTemplates(t => t.AddDefaultTemplates())` | the default credential domain bound to the `NetTiller` section, fail-fast validation, every vendor driver, the SSH transport with its own host key pins (`NetTiller:Ssh`), and parsing with the vendor template packs (subsets of ntc-templates). Drivers and templates belong to the whole container, so they serve the `lab` domain too |
| `AddNetTiller("NetTiller:Lab", serviceKey: "lab", ...).UseSshProtocol("NetTiller:Lab:Ssh", ...)` | a second, keyed credential domain (options name == service key == `lab`) with its own SSH options |
| `ConfigureObservability(o => o.AddHealthChecks())` and `NetTillerHealthChecks.CreateRegistrations([null, "lab"])` (package `NetTiller.Health`) | the health checks of the process and of each credential domain, added to the host's `HealthCheckService` and mapped at `/health`, `/health/live` and `/health/ready` |
| `[FromKeyedServices("lab")] INetTillerClient` | injecting the keyed client into a minimal API handler |
| `DeviceEndpoints` | every handler passes `HttpContext.RequestAborted` to NetTiller, so a client that hangs up cancels the SSH operation |
| `NetTillerProblems` | one endpoint filter that maps `NetTillerException` subclasses to problem responses |
| `UseRestConfProtocol("NetTiller:RestConf", ...)`, `RestConfEndpoints`, `RestConfWriteGate` | RESTCONF beside SSH in the default credential domain, **only when `Sample:RestConf:Enabled` is `true`**: a read and a write of a data resource of an inventory device, pinned TLS, and a session write gate that reads the intent text of the write |
| `NightlyBackupService` | a plain `BackgroundService` on a `PeriodicTimer`, interval from options |
| `ConfigSnapshotService` | `INetTillerClient.GetConfigAsync` (a `ConfigSnapshot`: redacted text plus the hash of the normalized original, with `ConfigRetrievalOptions.Command` for platforms without a config command), the `ConfigNormalizer` of the container (which `AddNetTiller` registers), and the static `ConfigRedactor` for command output |

### Endpoints

> **Status.** The project builds warning-free, the standalone check above holds, and the nightly backup loop was run
> against a real OpenSSH server with two devices (one per credential domain) and `Strict` host-key verification. The
> **HTTP endpoints below have not been smoke-tested yet**, so the behaviour described here (including the status codes
> and the `curl` walkthrough further down) is what the code is expected to do, not observed output. Treat a deviation as
> a bug in the sample or in this README and report it.

| Endpoint | Does |
|---|---|
| `GET /health` | every registered health check: the checks of the process and one per credential domain |
| `GET /health/live` | liveness: the `nettiller-engine` check only |
| `GET /health/ready` | readiness: every check tagged `nettiller-ready` (the engine, the session pool, the device slots, the session closes and each credential domain) |
| `GET /drivers` | the device types registered in `DeviceDriverRegistry` |
| `GET /devices` | the inventory (names, hosts, types; never credentials) |
| `POST /devices/{host}/show` | runs a read-only command; body `{"command": "...", "parse": true}`; `parse` adds the records of the template packs |
| `GET /devices/{host}/config?source=running` | redacted, normalized configuration as `text/plain`; the `ETag` is the hash of the normalized original, and a request whose `If-None-Match` names it (or is `*`) gets `304` without the text (the device is still read) |
| `POST /devices/{host}/probe` | connect, find the prompt, disconnect; a failed connect is reported in the body (`connected: false`, `errorKind`, and for a rejected host key the fingerprint the device presented) |
| `GET /lab/{host}/version` | the same API on the `lab` credential domain |
| `GET /devices/{host}/restconf?path=<path>` | **only with `Sample:RestConf:Enabled`**: reads `/data/<path>` of the device over RESTCONF and returns the payload with secret leaves masked |
| `PUT /devices/{host}/restconf?path=<path>` | **only with `Sample:RestConf:Enabled`**: replaces `/data/<path>` with the JSON body, if the write gate allows it |

`{host}` is an inventory **name or host**; anything else is answered with 404 (see Security below). A name wins over a host.
A host that several devices of the endpoint's credential domain share is answered with 409: use the device name.

## Configuration

`appsettings.json` holds placeholders only (`CHANGE_ME`), never real secrets. Supply real values with one of:

```bash
# User secrets (Development environment only; the project has a UserSecretsId)
dotnet user-secrets set "NetTiller:Username" "netops" --project samples/Web/NetTiller
dotnet user-secrets set "NetTiller:Password" "<password>" --project samples/Web/NetTiller
dotnet user-secrets set "NetTiller:Lab:Password" "<password>" --project samples/Web/NetTiller

# Environment variables ('__' is the section separator)
export NetTiller__Password='<password>'
export NetTiller__Lab__Password='<password>'

# Command line (works for keys containing dots, which bash cannot export)
dotnet run -- --NetTiller:Ssh:HostKeyFingerprints:192.0.2.10=SHA256:<43 base64 characters>
```

Credentials are optional in `NetTillerOptions` (a target or an `IDeviceCredentialProvider` may supply them), which is why
the start-up validator does not demand them. Host keys are verified in `Strict` mode by default: a host with no entry in
`Ssh:HostKeyFingerprints` (the options of the SSH package, `UseSshProtocol("NetTiller:Ssh")`) is refused before a socket is opened.
Use `Ssh:HostKeyVerification=AcceptAny` only for throw-away labs. The host key, jump host and Telnet settings are not keys of
the `NetTiller` section itself: they belong to the transport packages (`NetTiller:Ssh`, and `NetTiller:Telnet` with `Allow` for
the Telnet package, which this sample does not add).

A pin names either a host or one endpoint. The lookup tries `host:port`, then `host@port`, then the bare `host`, and an
endpoint entry is authoritative (if it does not match, the `host` entry is not consulted). In configuration write
endpoint pins as `host@port` (for example `192.0.2.10@2222`): a key containing `:` cannot be bound, because the
configuration system treats `:` as its path separator. Each credential domain has its own dictionary.

The sample's own settings live in the `Sample` section: `Inventory`, `AllowedCommandPrefixes`, `Backup`, `RestConf` and
`NetConf` (`Enabled` is `false` by default for the last three, so a fresh checkout never connects anywhere).

## Run it against a local OpenSSH container

Requires Docker. Everything below stays on `127.0.0.1`.

```bash
# 1. A throw-away SSH server (Alpine + BusyBox, user "netops")
docker run -d --name nt-sample-ssh -p 127.0.0.1:2224:2222 \
  -e PUID=1000 -e PGID=1000 -e TZ=UTC -e PASSWORD_ACCESS=true \
  -e USER_NAME=netops -e USER_PASSWORD='<choose-a-password>' -e SUDO_ACCESS=false \
  lscr.io/linuxserver/openssh-server:10.3_p1-r1-ls237

# 2. Pin its host key (compare the key type NetTiller reports in step 4 if the probe rejects it)
ssh-keyscan -p 2224 127.0.0.1 2>/dev/null | ssh-keygen -lf -

# 3. Start the sample with the container in the inventory (indexes 2 and 3 append to the placeholders)
dotnet run --project samples/Web/NetTiller -- \
  --NetTiller:Username=netops --NetTiller:Password='<choose-a-password>' \
  --NetTiller:Lab:Username=netops --NetTiller:Lab:Password='<choose-a-password>' \
  --NetTiller:Ssh:HostKeyFingerprints:127.0.0.1@2224=SHA256:<fingerprint> \
  --NetTiller:Lab:Ssh:HostKeyFingerprints:127.0.0.1@2224=SHA256:<fingerprint> \
  --Sample:Inventory:2:Name=local-ssh --Sample:Inventory:2:Host=127.0.0.1 --Sample:Inventory:2:Port=2224 \
  --Sample:Inventory:2:DeviceType=linux --Sample:Inventory:2:Domain=default \
  --Sample:Inventory:3:Name=local-ssh-lab --Sample:Inventory:3:Host=127.0.0.1 --Sample:Inventory:3:Port=2224 \
  --Sample:Inventory:3:DeviceType=linux --Sample:Inventory:3:Domain=lab
```

```bash
# 4. Try it (the sample listens on http://localhost:5187 with the launch profile; the responses are expected, not observed, see the status note above)
curl -s localhost:5187/health
curl -s localhost:5187/health/live
curl -s localhost:5187/health/ready
curl -s localhost:5187/drivers
curl -s -X POST localhost:5187/devices/local-ssh/probe
curl -s -X POST localhost:5187/devices/local-ssh/show \
  -H 'Content-Type: application/json' -d '{"command":"ip addr show","parse":true}'
curl -s -i localhost:5187/lab/local-ssh-lab/version          # keyed "lab" client: runs uname -sr on Linux
curl -s -i localhost:5187/devices/local-ssh/config           # expect 501 until the device has a ConfigCommand (see below)
```

`parse: true` returns records only when a template matches the command **and** the device's output format (the
`linux` templates, taken from ntc-templates, target iproute2), otherwise the response carries a `parseError` and the raw output.
Network platforms such as `cisco_ios` (`show version`, `show ip interface brief`) are the primary target.

Linux has no built-in "show configuration" command, so give such a device a `ConfigCommand` in the inventory (set by the
operator, never taken from a request) and `/config` and the backup loop use it:

```bash
  --Sample:Inventory:2:ConfigCommand="cat /config/sshd/sshd_config" --Sample:Inventory:2:Backup=true
```

```bash
# 5. Clean up
docker rm -f nt-sample-ssh
```

### RESTCONF (off by default)

With `Sample:RestConf:Enabled` unset or `false`, `UseRestConfProtocol` is not called, `RestConfWriteGate` is not registered and the two
`/restconf` endpoints are not mapped (a request gets 404). Switch it on with the settings below; a device then needs the
device type `endpoint_only` (a device that has no command line) and, if its HTTPS port is not 443, the attribute
`endpoint.restconf.port`:

```bash
dotnet run --project samples/Web/NetTiller -- \
  --Sample:RestConf:Enabled=true \
  --Sample:RestConf:AllowedWritePrefixes:0='restconf put /data/<module>:<container>/' \
  --NetTiller:RestConf:Tls:ServerCertificatePins:0=<pin> \
  --NetTiller:Username=<user> --NetTiller:Password=<password> \
  --Sample:Inventory:2:Name=edge-1 --Sample:Inventory:2:Host=<host> --Sample:Inventory:2:DeviceType=endpoint_only \
  --Sample:Inventory:2:Attributes:endpoint.restconf.port=<port>
```

- **The pin** is the SHA-256 of the subject public key info of the certificate of the device (or of an intermediate that it
  sends), in base64, and comes from configuration only. `NetTiller:RestConf:Tls` is `PinnedOnly`. The placeholder in
  `appsettings.json` is not a pin, so the host refuses to start with RESTCONF on until it is replaced. How to compute a pin is
  in the RESTCONF chapter of the guide.
- **The credentials** are those of the `NetTiller` section; the default `Auto` mode sends them as HTTP Basic.
- **What is returned.** The sample has **no authentication**: whoever reaches the endpoint reads device data, so do not expose it.
  Before a payload is returned, the leaves whose names are in `PayloadRedaction:RedactedNames` (password, secret, key, community and
  the like, compared by local name) are replaced by `********` with the redactor of the package. A secret under any other name is returned
  as the device sent it, and a payload that cannot be parsed or is too large for the redactor is withheld.
- **The write gate** (`RestConfWriteGate`) reads the intent text of each write, `restconf <verb> <target>` (here
  `restconf put /data/<path>`), before any connection is opened. A delete is always refused, and a write is refused unless
  its intent matches one of `Sample:RestConf:AllowedWritePrefixes`: the intent is the entry itself, or the entry followed by
  `/` and more. So `restconf put /data/ex:interfaces/interface=eth0` allows that interface and what is below it, and not
  `interface=eth0-backup`. An entry that ends with `/` allows everything below the path (and not the path itself), and one that
  ends with `=` allows every key of a list (`.../interface=`); the list name alone (`.../interface`) does not allow its entries. The sample has no approval hook; a host that wants
  one adds it next to the gate. A refusal is a problem response with status 403, and a `path` that is not a valid resource path is answered with 400:

  ```text
  PUT /devices/edge-1/restconf?path=ex:interfaces/interface=eth0      (allowed prefix: restconf put /data/ex:settings/)
  403  "The write was refused by the session write gate (reason code: sample.restconf.write-refused). None of its text was written to the device."
  ```
- **How this was checked.** The sample has no test project, so this was run by hand: with the section off, `GET` and `PUT` on
  `/devices/<name>/restconf` answer 404. With it on, against a stand-in HTTPS server with a pinned throwaway certificate (not a
  RESTCONF device), a read came back with the `password` and `community` leaves masked, a write of the allowed resource and of its child
  answered 204, a write of `interface=eth0-backup` answered 403 and a `path` of `a//b` answered 400. No real device was used.

### NETCONF over TLS (off by default)

With `Sample:NetConf:Enabled` unset or `false`, `UseNetConfProtocol` is not called, `NetConfChangeControl` is not registered and
the `/netconf` routes are not mapped (a request gets 404). A device needs the device type `endpoint_only` and, if its NETCONF
port is not 6513, the attribute `endpoint.netconf.port`:

```bash
dotnet run --project samples/Web/NetTiller -- \
  --Sample:NetConf:Enabled=true \
  --Sample:NetConf:ClientCertificatePath=<client.pem> --Sample:NetConf:ClientCertificateKeyPath=<client.key> \
  --Sample:NetConf:AllowedElements:0=interfaces \
  --Sample:NetConf:ChangeApprovedHosts:0=<host> \
  --NetTiller:NetConf:Tls:ServerCertificatePins:0=<pin> \
  --Sample:Inventory:2:Name=edge-2 --Sample:Inventory:2:Host=<host> --Sample:Inventory:2:DeviceType=endpoint_only \
  --Sample:Inventory:2:Attributes:endpoint.netconf.port=<port>
```

| Method and route | What it does |
|---|---|
| `GET /devices/{host}/netconf/config?source=Running` | One datastore (`get-config`), with the secret leaves masked. |
| `PUT /devices/{host}/netconf/config` | The body is what goes inside `<config>`. It is committed to the candidate as a confirmed commit of two minutes; the answer is 202 with the token in the `Persist-Id` header. |
| `POST /devices/{host}/netconf/confirm` | With the `Persist-Id` header: keeps the change. Without this call the device reverts it. |

- **Trust and identity.** `NetTiller:NetConf:Tls` is `PinnedOnly`; the pin comes from configuration, and how to compute one is in
  the NETCONF chapter of the guide. The host reads the client certificate and its key from the two files; nothing of them belongs
  in `appsettings.json`. The host refuses to start with NETCONF on while the pin or the paths are the placeholders.
- **Approval.** A write is approved only for a host listed in `Sample:NetConf:ChangeApprovedHosts`. The list stands in for a
  change ticket or a second person; with no entry every write is refused.
- **Command policy.** The sample judges the intent text of each write (`CommandPolicy.AllowsNetConfWrite`). It allows an edit
  of the candidate whose top elements are all in `Sample:NetConf:AllowedElements`, and a confirmed commit, its confirmation
  and its cancellation. With `AllowedElements` holding `interfaces`, a change of the system settings is refused before a
  connection is opened:

  ```text
  PUT /devices/edge-2/netconf/config    body: <system xmlns="urn:ietf:params:xml:ns:yang:ietf-system"><hostname>x</hostname></system>
  403  "The write was refused by the session write gate (reason code: sample.netconf.write-refused). None of its text was written to the device."
  ```

  The intent holds local names only, so the rule cannot tell two namespaces apart, nor a delete from a merge inside an element.
- **What is returned and kept.** The sample has **no authentication**: do not expose it. Whoever holds the `Persist-Id` can
  confirm the commit, so treat it as a secret. Masking follows `PayloadRedaction:RedactedNames`, as for RESTCONF.
- **How this was checked.** The sample has no test project, so this was run by hand: with the section off the route answers
  404; with it on and the placeholders in place the host does not start; with it on, both refusals answered 403 (the text
  above for the command policy), an allowed change and a read got as far as connecting, and a malformed token answered 400.
  No NETCONF device was used, so no read, commit or confirmation has been run through the sample.

### Nightly backup loop

Enable it with `--Sample:Backup:Enabled=true` (and `Backup=true` on the devices to include). `Sample:Backup:Interval`
(default `1.00:00:00`) and `InitialDelay` come from options; `Sample:Backup:Directory` is where files go. Per device it
writes `<Directory>/<name>/<UTC timestamp>-<hash prefix>.cfg` only when the hash changed, plus `latest.sha256`.

- Stored text is **redacted and normalized** (`GetConfigAsync` redacts per `RedactConfigSecrets`, `ConfigNormalizer`
  normalizes), owner-read/write only on Unix.
- The hash is `ConfigSnapshot.Sha256`, the hash of the normalized **unredacted** text, so a rotated secret still counts
  as a change.
- Logs carry only device names, a 12-character hash prefix and outcomes. Configuration text never reaches the logger,
  and failures log the exception type, not its message.

## Security notes (this is a demo, not a hardened service)

- **No SSRF.** NetTiller connects to whatever target it is handed, so the API resolves `{host}` only against
  `Sample:Inventory`. Names are validated at start-up because they become folder names.
- **Read-only commands.** `show` accepts only commands that start with one of `Sample:AllowedCommandPrefixes`, on one line, without `; & | < > $ \` or backticks. A prefix match is a demo guard and does not prove that a command is read-only, so
  every default prefix names the read verb as well (`ip addr show`, not `ip `: `ip netns exec` and `ip link set` would pass the latter, as would `hostname NEWNAME` for `hostname`). Keep each prefix as long as the command you mean to allow, and do not add a bare program name.
- **Redaction.** The configuration comes back from `GetConfigAsync` already redacted, and the sample masks the `show`
  output text (not the parsed records) for display with the static `ConfigRedactor`; both honour
  `NetTillerOptions.RedactConfigSecrets` and `SecretLinePatterns`. The static redactor does not apply rules that a host
  adds to the container. The client returns command output and parsed records as the device printed them unless
  `NetTillerOptions.RedactCommandOutput` (off by default, and not set by the sample) makes it redact them, so keep
  secret-bearing commands off the allow-list.
- **Add authentication and authorization** in front of it, and give the device account only the privileges it needs.
