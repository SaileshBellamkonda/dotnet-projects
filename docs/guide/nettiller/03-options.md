# NetTiller — Options

## 3. Options and validation

Three option classes configure a credential domain, all bound per domain (the options name equals the service key):
`NetTillerOptions` (this section), `SshOptions` of the SSH package and `TelnetOptions` of the Telnet package. The
options of a wire protocol belong to the package that serves it, not to `NetTillerOptions`. The other packages have
options of their own ([options of the optional packages](#options-of-the-optional-packages)). Defaults below are the
values in the source.

### NetTillerOptions

| Option | Default | Meaning |
|---|---|---|
| `Host` | `null` | Default device host, used when a `DeviceTarget` supplies none. |
| `Port` | `null` | Default device port, used when a `DeviceTarget` supplies none. The port of a call is `DeviceTarget.Port`, else this option, else the `DefaultPort` option of the session protocol of the domain (`SshOptions.DefaultPort`, `TelnetOptions.DefaultPort`), else the constant of that protocol package (`22` for SSH, `23` for Telnet); a protocol with no default and no port here or on the target is refused ([section 1.3](01-standalone-use.md#13-using-the-client)). |
| `DeviceType` | `null` | Default device type key (for example `cisco_ios`). Only the drivers that are registered answer to a key ([section 1.1](01-standalone-use.md#11-registration)). |
| `Username` | `null` | Login account. Required at connection time by a protocol whose descriptor requires a user name (SSH) unless a target or provider supplies credentials; optional for Telnet. |
| `Password` | `null` | Login password (password and keyboard-interactive authentication for SSH; the only Telnet credential, required over Telnet). |
| `PrivilegedModeSecret` | `null` | Enable (privileged mode) secret; on `linux`, the `sudo` password. When set, every client operation except `TestConnectionAsync` and `DetectDeviceTypeAsync` enters enable mode after connecting, if the platform has an enable mode; `OpenAsync` does so unless `DeviceOpenOptions.Enable` is `false` ([section 7.2](07b-platform-notes-and-experimental-drivers.md#72-enable-secrets)). |
| `PrivateKey` / `PrivateKeyPath` / `PrivateKeyPassphrase` | `null` | PEM key text, key file path, and passphrase for public-key authentication. Refused by a session protocol that does not accept a private key (Telnet). A passphrase needs a key; a blank key or path is refused. |
| `EnterSequence` | `null` | The Enter sequence of every device type of the domain that has no entry in `EnterSequences`: the characters or one of the names `CR`, `LF` and `CRLF`. `null` leaves the platform's own ([Enter sequence](#enter-sequence)). |
| `EnterSequences` | empty | The Enter sequence for each device type (or platform name; the key ignores case), which wins over `EnterSequence` for that key. Bound from a section: `NetTiller:EnterSequences:<device type>` ([Enter sequence](#enter-sequence)). |
| `ConnectionTimeout` | 30 s | Maximum time to connect and authenticate. |
| `ReadTimeout` | 10 s | Default wait for command output. |
| `ConfigReadTimeout` | 15 s | Default wait while sending configuration. |
| `MaxBufferedOutputLength` | 16 Mi characters (16,777,216) | The most characters a session buffers while it waits for the end of a read (a command's output before its prompt or reply end pattern, a timing read, the output of a whole configuration send). The transports apply the same value to text that arrived while nobody was reading it. A device that never ends its output fails the read with a `DeviceOutputLimitExceededException` (a `DeviceReadException`; its `Limit` carries the value) whose message names the limit and quotes none of the output; the shell state is then unknown and the session is closed without the graceful logout. The read loops count characters after line-feed normalization and escape-sequence removal. Must be at least 1. Raise it for legitimately huge output (some `show tech-support` commands) or set `CommandOptions.MaxBufferedOutputLength` for one command. |
| `MaxConcurrentSessionsPerDevice` | `1` | Concurrent connections per device identity, counted by the lease coordinator (by default the in-process one, one per service provider; a coordinator over a lease store counts it for every process that shares the store, [section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)), protecting the device's few VTY lines. The identity is `DeviceTarget.DeviceKey` when set, else `host:port`. The first caller that reaches a device decides its capacity. An operation that needs more than one connection (a file transfer on a platform that cannot carry the file channel on the shell connection) takes that many slots at once and waits for them within `SessionAcquireTimeout`; with a limit of 1 it runs on the one slot while the device sees the second connection. A pooled idle session holds its slot. |
| `SessionAcquireTimeout` | 30 s | How long to wait for a slot before failing with `DeviceBusyException`. Zero does not wait; `Timeout.InfiniteTimeSpan` waits forever; at most `int.MaxValue` milliseconds otherwise. |
| `SessionCloseTimeout` | 10 s | The longest NetTiller waits for the connection of a session (or a file transfer connection) to close. The close runs on the thread pool; when this time elapses it is **abandoned** (one Warning, the `nettiller.session.dispose.abandoned` counter), the slot is released, and the rest of the connection is torn down from other threads, so a hung close cannot pin the device forever. The same time bounds each call to a transcript sink ([section 10.5](10b-tracing-and-transcripts.md#105-session-transcripts)), each write of an audit sink ([section 10.7](10c-health-and-audit.md#107-audit-events)) and the telling of the connection guards how an attempt ended, all of them together and not each ([section 4.12](04g-connection-guard-dry-run-and-fleet.md#412-the-connection-guard)). Must be positive; never unbounded. See [section 15](15-known-limitations.md#15-known-limitations-and-leftovers). |
| `ApprovalTimeout` | 30 s | The longest each approval hook has to answer before the operation is **denied** (reason code `approval.timeout`), measured on the `TimeProvider` of the client; each hook has the whole time. The token the hook receives is cancelled then, and a hook that ignores it is given up on all the same once it has returned its task. The time cannot interrupt a hook that blocks its calling thread before it returns the task (a blocking call, sync-over-async): the caller waits as long as the hook blocks, so a hook must return at once and do its I/O asynchronously. Only used when a hook is registered ([section 4.9](04f-approval-actor-and-write-gate.md#49-approval-hooks-and-command-policies)). Must be positive and at most `int.MaxValue` milliseconds; never unbounded, because an approval that cannot be had fails closed. |
| `GovernanceCallTimeout` | `null` (off) | The longest one call to a session write gate (`ISessionWriteGate.EvaluateAsync`) or to a connection guard (`IConnectionGuard.EvaluateAsync`) may take, measured on the `TimeProvider` of the client; each call has the whole time ([section 4.11](04f-approval-actor-and-write-gate.md#411-the-session-write-gate), [section 4.12](04g-connection-guard-dry-run-and-fleet.md#412-the-connection-guard)). A call that has not answered in time is refused, failing closed, with the reason code `governance.timeout` and one Warning (event 11020): the write is not made, or the attempt is not connected. The refusal of a gate is audited as `Denied`; that of a guard is a `DeviceBusyException` and is audited as `Failed`. The call that hung is abandoned, not stopped, and a cancellation of the caller stays a cancellation. The timer is armed immediately before the call: a gate or guard that blocks its thread and then returns a task that has not ended is refused once the time has passed, but one that blocks past the time cannot be abandoned while it blocks. It does not bound `IConnectionGuard.ObserveAsync` (`SessionCloseTimeout` does), is not used without a gate or guard, and does not cover a session built by hand with a gate. When set, at least one millisecond and at most `int.MaxValue` milliseconds. |
| `AuditFailureMode` | `FailOpen` | What the client does when an audit sink cannot record an event ([section 10.7](10c-health-and-audit.md#107-audit-events)). `FailOpen`: the event is lost, the failure is logged (event 11000) and the operation goes on. `FailClosed`: the client first writes an `AuditOutcome.Started` event to every sink and refuses the operation, before it opens a connection, takes a lease, asks an approval hook or runs the operation, when a sink cannot record it (the command policies, the actor and the credential lookup come first); the event that records how the operation ended stays best effort. A failing sink is one that throws, cancels itself or has not answered within `SessionCloseTimeout`. Without an audit sink `FailClosed` would do nothing and every operation would run unaudited with no signal, so it fails the validation of the options (below). A defined `AuditFailureMode` only. |
| `FileTransferRoot` | `null` | Absolute local directory to which SCP local paths are confined; `null` disables local-path transfers. |
| `FileTransferTimeout` | 30 min | Overall limit of one file transfer including verification. |
| `FileTransferStartTimeout` | 30 s | The longest a transfer waits for the device to start answering on the file channel; a device that refuses the copy command and keeps the channel open fails the transfer after this time instead of after `FileTransferTimeout`. The shorter of the two limits applies. |
| `RedactConfigSecrets` | `true` | Whether `INetTillerClient.GetConfigAsync` masks secret lines in `ConfigSnapshot.Text`. Read when the client is made. The hash is over the unredacted text either way. It does not affect `DeviceSession.GetConfigAsync` or command output, which `RedactCommandOutput` governs. |
| `RedactCommandOutput` | `false` | Whether the sessions that the client of this domain opens mask the device text they hand to callers (command output, prompt, parsed records, configuration and commit output, the text of a refused send), with the redaction of a snapshot: the built-in rules, the added secret-line and stateful rules and `SecretLinePatterns`. Read when the client is made; independent of `RedactConfigSecrets`. The decisions of the engine are still made on the text as the device printed it, and some operations that cannot be redacted are refused while it is on. It cannot be combined with a recording of the sessions: `SessionLogDirectory` fails the validation, and a transcript sink, `DeviceConnectionOptions.TranscriptWriter` or `TranscriptSink` and the recording decorator of `NetTiller.Testing` are refused too. What is covered and what is not: [section 9](09-security-model.md#9-security-model). |
| `SecretLinePatterns` | empty | Extra regular expressions whose matching lines are redacted: in snapshots while `RedactConfigSecrets` is on, and in command output while `RedactCommandOutput` is on. A pattern with a named group `secret` masks only that group, otherwise the whole line ([section 5](05-configuration-utilities.md#5-configuration-utilities)). The list is copied when the client is made, so a later change has no effect. The patterns belong to this credential domain; a package adds rules shared by every domain with `AddSecretLineRule`. |
| `SessionLogDirectory` | `null` (off) | Absolute directory receiving the transcript of every session as newline-delimited JSON, with every credential of the session masked ([section 10.5](10b-tracing-and-transcripts.md#105-session-transcripts)). A transcript that cannot be kept fails the session, unless a sink that a package adds with `AddTranscriptSink` writes next to it: the directory is then one member among several, a directory that cannot be written is left out for the session, the call succeeds, and Warning 9100 is the only report of the lost file ([section 10.5](10b-tracing-and-transcripts.md#105-session-transcripts)). The file sink that writes the directory is a default group: removing it for a domain whose options name a directory fails the validation of that domain ([default groups](02a-layering-and-feature-model.md#default-groups)). Refused together with `RedactCommandOutput`. |
| `SessionPoolEnabled` | `false` | Keep sessions of command and configuration calls open between calls ([section 4.7](04e-sessions-leases-and-filters.md#47-connect-retry-and-the-session-pool)). |
| `SessionPoolMaxIdleSessions` | `8` | Most idle sessions the pool keeps (1 to 256). |
| `SessionPoolIdleTimeout` | 1 min | How long a session may stay idle in the pool (1 s to 24 h). |
| `SessionPoolMaxLifetime` | 15 min | How long a pooled session may live from its connect (1 s to 24 h, at least `SessionPoolIdleTimeout`). |

`NetTillerOptions.FileTransferCleanupTimeout` (a static, 30 s) is the fixed limit of the cleanup that follows a failed
upload. A caller that bounds a whole transfer from outside must allow this on top of `FileTransferTimeout`,
`ConnectionTimeout` and `SessionCloseTimeout`. `NetTillerOptions` holds no port number of a protocol: the constants are
`SshOptions.DEFAULT_PORT` (22) and `TelnetOptions.DEFAULT_PORT` (23) of the protocol packages. It holds no connect retry
setting either: without a retry policy a client makes one attempt, and the policy of `NetTiller.Resilience` has options
of its own, `ConnectRetryOptions` ([section 4.7](04e-sessions-leases-and-filters.md#47-connect-retry-and-the-session-pool)). A configuration key that
names no member of `NetTillerOptions` is ignored by the binding without an error.

### Enter sequence

The **Enter sequence** is the one or two characters a session writes for the Enter key: a carriage return (CR, `\r`), a
line feed (LF, `\n`) or both (CRLF). The default of the core is a line feed; `mikrotik_routeros` ends its lines with a
carriage return, which RouterOS 7 needs on some images ([section 7.1](07b-platform-notes-and-experimental-drivers.md#71-platform-notes-and-quirks),
the MikroTik RouterOS 7 entry, says what was seen). A device that needs another one is set at one of five layers, and the
highest layer that holds a value wins:

| Layer | Where it is set | Reaches |
|---|---|---|
| 1. Platform | `TerminalSpec.EnterSequence` of the descriptor ([section 14](14-adding-a-platform.md#14-adding-a-driver)) | every session of the driver |
| 2. Driver setting | `UpdateEnterSequence(deviceType, sequence)` in `ConfigureDrivers`, or `EnterSequence` of `LinuxDriverOptions`, `JuniperDriverOptions` or `PaloAltoDriverOptions` | that platform, in every credential domain |
| 3. Credential domain | `NetTillerOptions.EnterSequences` (one entry per device type), else `NetTillerOptions.EnterSequence` (every device type of the domain) | the calls of that domain |
| 4. Host | `DeviceTarget.EnterSequence`; the `enterSequence` member or column of an inventory entry, which `ToTarget()` carries ([section 2](02a-layering-and-feature-model.md#2-projects-packages-and-layering)); the `EnterSequence` of a workflow or Durable Task target or override ([section 11.6](11b-conventions-failures-and-options.md#116-request-override-policy)) | one device |
| 5. Connection | `DeviceConnectionOptions.EnterSequence` | one connection |

- **Domain map and scalar.** The entry of `EnterSequences` for the device type of the call (the key is compared without
  regard to case and may be the device type or the platform name) wins over `EnterSequence`, which stands for every device
  type that has no entry. A domain that serves several vendors sets the scalar only when they all need it. The values are
  checked when the options are validated (`EnterSequence is not valid: ...`, `EnterSequences must not hold a blank device
  type.`), never quoted.
- **Nothing set.** A call whose layers 2 to 5 hold no value uses the Enter sequence of the platform. A value that equals the
  platform's own changes nothing.
- **What counts as a value.** One or two characters, each CR or LF, so `\r`, `\n`, `\r\n` and `\n\r`. Layers 1 and 5 take the
  characters only, because both are made in code. The other layers take the characters or a name, below.

**The names `CR`, `LF` and `CRLF`.** A setting that is bound from configuration is a string, and only a JSON file can hold
a control character: `"EnterSequence": "\r"` binds to a real carriage return. An environment variable and a command-line
argument keep the backslash and the letter as two characters, and an INI file reads one trimmed line per value, so neither
can carry the sequence. Every setting of layers 2 to 4 therefore also takes the name of the characters (`CR`, `LF` or
`CRLF`, without regard to case and to white space around it), which every configuration source can carry:

```json
{ "NetTiller": { "EnterSequences": { "mikrotik_routeros": "CR" } } }
```

```bash
NetTiller__EnterSequences__mikrotik_routeros=CR
```

**In code.** `UpdateEnterSequence` works on any registered driver and composes with the update verb of a vendor package; a
device type that has no driver reports a finding ("nothing to update") like the vendor update verbs, and removing the
driver drops the setting. The three vendor options forward to it; a later call wins, and a call that leaves
`EnterSequence` null does not clear an earlier value. The other vendor packages have no options class and use the generic
verb.

```csharp
services.AddNetTiller("NetTiller")
    .UseSshProtocol("NetTiller:Ssh")
    .ConfigureDrivers(static drivers => drivers
        .AddJuniperDriver()   // NetTiller.Drivers.Juniper
        .UpdateJuniperDriver(static options => options.EnterSequence = "CRLF")
        .UpdateEnterSequence("cisco_ios", "CR"));
```

- **Detection.** `DetectDeviceTypeAsync` opens a generic session before it knows the platform, so it picks the Enter
  sequence in this order: the host's value; the domain's value for the hint (the device type of the target, else
  `NetTillerOptions.DeviceType`: the map entry, then the scalar); the Enter sequence of the hinted driver; otherwise a line
  feed. With no hint and no setting, a router that needs a carriage return is therefore not detected: give the target the
  device type, or the host or domain the sequence ([section 4.5](04d-structured-chain-and-detection.md#45-device-type-detection)).
- **Session pool.** The Enter sequence of a call is part of the key of the session pool, so two calls that resolve
  different ones never share a session ([section 4.7](04e-sessions-leases-and-filters.md#47-connect-retry-and-the-session-pool)).
- **Workflow and Durable Task.** The request and target types carry an `EnterSequence`; a value that differs from the
  configuration is an override, refused while `AllowRequestConnectionOverride` is off ([section 11.6](11b-conventions-failures-and-options.md#116-request-override-policy)).
- **Telnet.** The core writes the Enter sequence over every transport, and the Telnet codec adds the carriage return before
  a bare line feed; a bare carriage return is sent as it is, which has not been tested ([section 15.2](15-known-limitations.md#152-transport-sessions-and-leases)).

### SshOptions

Package `NetTiller.Protocol.Ssh`, namespace `GoldBull.NetTiller.Protocol.Ssh`, bound with `UseSshProtocol` (by convention from
`NetTiller:Ssh`) and changed afterwards with `UpdateSshProtocol`. The login itself (user name, password, private key)
comes from the resolved credentials, not from these options.

| Option | Default | Meaning |
|---|---|---|
| `HostKeyVerification` | `Strict` | `Strict` requires a pinned fingerprint and refuses an unpinned endpoint *before a socket is opened*; `AcceptAny` accepts any key and logs a warning with the fingerprint (bootstrap and throw-away labs only). |
| `HostKeyFingerprints` | empty | Trusted SHA-256 fingerprints (43 unpadded base64 characters, optional `SHA256:` prefix and padding) keyed by endpoint. See below. |
| `JumpHost` | `null` | `SshJumpHostOptions` (`Host`, `Port` = 22, `Username`, `Password`, `PrivateKey`, `PrivateKeyPath`, `PrivateKeyPassphrase`): one bastion hop through which the device connection is tunnelled. Its host key is pinned like a device's; the device behind it is verified against the pin of the device, never against the loopback address of the tunnel. |
| `KeepAliveInterval` | 10 s | Traffic that keeps firewall and address-translation state alive (a global request that asks for no reply); `TimeSpan.Zero` disables. It does not detect a dead peer: only read timeouts detect a frozen device. The probes a server sends itself (OpenSSH `ClientAliveInterval`) are always answered. |
| `AllowKeyboardInteractive` | `true` | Answer the first keyboard-interactive prompt of the exchange with the password, whatever its text; any further prompt (a password change, a one-time code) is not answered and fails the attempt as `DeviceAuthenticationException` ([section 9](09-security-model.md#9-security-model)). |
| `MaxConcurrentChannels` | `4` | Channels the connection may have open at once, the shell included (1 to 100; the shell, a file transfer and a forwarded port by default). A channel beyond the budget is refused at once with a `DeviceBusyException`; a server that allows fewer sessions than this value (`MaxSessions` of OpenSSH) refuses the channel itself, which is reported the same way. |
| `DefaultPort` | `null` | The port of a device reached over SSH when neither the target nor `NetTillerOptions.Port` names one; `null` means `SshOptions.DEFAULT_PORT` (22). 1 to 65535. Binds from `NetTiller:Ssh:DefaultPort` or the section of a keyed domain. The descriptor of the protocol reads it once, when it is first resolved. |
| `ConfigureConnectionIdentity` | `null` | Callback that changes what a connection is opened with (`SshConnectionIdentity`), for the device and for the jump host: a proxy as `CarrierConnector`, one expected host key, other authentication methods. The host-key pins always decide, and a device behind a jump host is always reached through it. Code only; not bindable from configuration. The hook must not block. Algorithms are added with `UpdateSshClient` ([SSH client](#ssh-client-and-algorithms)). |

The public constants of the class are `SshOptions.PROTOCOL_KEY` (`"ssh"`, the key under which the domain records its
session protocol), `DEFAULT_PORT` (22), `DEFAULT_MAX_CONCURRENT_CHANNELS` (4), `MAX_ALLOWED_CONCURRENT_CHANNELS` (100)
and the static `DefaultKeepAliveInterval` (10 s).

The transport reads these options from `IOptionsMonitor<SshOptions>` each time it opens a connection and validates them
first ([Validation](#validation)); the exception is `DefaultPort`, which the `TransportDescriptor` of the domain carries and
which is read once, when the descriptor is first resolved. `SshJumpHostOptions.Port` defaults to `SshOptions.DEFAULT_PORT`.

#### Host-key pins

For a connection to `host` on `port`, `HostKeyFingerprints` is consulted in this order and the first entry that exists
is used: `host:port` (`[ipv6]:port` for an IPv6 address), then `host@port`, then the bare `host`. A `host` entry pins
every port of that host; an endpoint entry pins one port only, so two devices behind one address on different ports
are pinned separately. An entry for the endpoint is **authoritative**: a key that does not match it is rejected, and
the `host` entry is not consulted as a fallback. The jump host is looked up the same way with its own port, and so are
the file transfer connections. Keys of the dictionary are case-insensitive; the fingerprint comparison is
case-sensitive (base64).

**Key rotation.** An entry may list several fingerprints separated by commas, semicolons or white space; any of them
matches. Pin the old and the new key of a device while the key is replaced, and drop the old one afterwards.

**Configuration-binding caveat.** Configuration providers split keys at `:`, so a `host:port` key written in
appsettings, an environment variable or a command-line argument is not a dictionary key to the binder and is
**silently ignored** (a Strict connection is then refused, or falls back to the `host` entry). Add `host:port` entries
in code (`UseSshProtocol(options => options.HostKeyFingerprints["host:22"] = ...)`), or use `host@port` in configuration. IPv6
pins contain `:` themselves and can only be set in code. Keys that contain dots (every IPv4 address and most host
names) cannot be set through environment variables in most shells; use a JSON file or a command-line argument:

```bash
dotnet run -- "--NetTiller:Ssh:HostKeyFingerprints:10.0.0.5@2222=SHA256:<43 base64 characters>"
```

To discover a fingerprint, connect once with `AcceptAny` (or run `ssh-keyscan`) and use `TestConnectionAsync`, which
reports the presented `HostKeyFingerprintSha256`; a rejected key also reports it.

#### SSH client and algorithms

The transport runs on the [SSH client](../ssh/client.md) of the `GoldBull.Ssh` packages, and each credential domain has a
client of its own. The client offers [the algorithms the SSH libraries build in](../ssh/index.md#algorithms). No option
turns older ones on. An application references a package and registers it for the domain with `UpdateSshClient`:

```csharp
services.AddNetTiller("NetTiller")
    .UseSshProtocol("NetTiller:Ssh")
    .UpdateSshClient(ssh => ssh.ConfigureAlgorithms(algorithms => algorithms.AddLegacyAlgorithms("MyApplication")));
```

| The device needs | Package and verb |
|---|---|
| `ssh-rsa` (RSA with SHA-1), CBC ciphers or `hmac-sha1` | `GoldBull.Ssh.Algorithms.Legacy`, `AddLegacyAlgorithms` |
| Finite-field Diffie-Hellman with SHA-2, curve25519 or Ed25519 | `GoldBull.Ssh.Algorithms.BouncyCastle`, `AddBouncyCastleAlgorithms` |
| Diffie-Hellman with SHA-1 | `GoldBull.Ssh.Algorithms.BouncyCastle`, `AddBouncyCastleSha1KeyExchanges` |

MikroTik RouterOS needs the BouncyCastle package. The default settings of 7.23.8 offer curve25519 and finite-field
Diffie-Hellman for the key exchange, and no ECDH on a NIST curve, so no connection is made without
`AddBouncyCastleAlgorithms`. Its host key, ciphers and MACs need nothing added.

A connection that finds no common algorithm fails with `DeviceConnectionException`; its message names the category that
did not match and these packages. See [Extending SSH](../ssh/extensibility.md#algorithms-from-another-library).

#### Private keys

A private key is read as PKCS#8 (`BEGIN PRIVATE KEY`, or `BEGIN ENCRYPTED PRIVATE KEY` with AES-256-CBC and PBKDF2 with
HMAC-SHA-256), or as unencrypted PKCS#1 (`BEGIN RSA PRIVATE KEY`) or SEC1 (`BEGIN EC PRIVATE KEY`). Not read: the OpenSSH
format (`BEGIN OPENSSH PRIVATE KEY`, which `ssh-keygen` writes by default) and passphrase-protected PEM of the old
OpenSSL layout (with a `Proc-Type` line). To convert an RSA or ECDSA key, work on a copy, because `ssh-keygen -p`
rewrites the file:

```bash
ssh-keygen -p -m PEM -N "" -f id_key
openssl pkcs8 -topk8 -v2 aes-256-cbc -v2prf hmacWithSHA256 -in id_key -out id_key.p8
```

The first command writes an unencrypted PEM key, and asks for the old passphrase if the key has one. The second protects
it again with a passphrase of your choice; delete the unencrypted copy afterwards. An Ed25519 key needs the BouncyCastle
package and a PKCS#8 file, or a new ECDSA or RSA key.

#### Upgrading from the SSH.NET transport

The transport used SSH.NET before. An application that upgrades checks these points:

- `SshOptions.ConfigureConnectionInfo` is removed. Register algorithms with `UpdateSshClient`, and change a single
  connection (a proxy, for example) with `ConfigureConnectionIdentity`.
- Keys in the OpenSSH format or in passphrase-protected PEM of the old layout are refused: [convert them](#private-keys).
- SHA-1, CBC, finite-field Diffie-Hellman, curve25519 and Ed25519 need a [package](#ssh-client-and-algorithms).
- The client prefers an ECDSA host key over an RSA one. A pin of the RSA or Ed25519 key of a device that also has an
  ECDSA key no longer matches: pin the ECDSA key, or list both fingerprints in the entry.
- A forwarded connection can be half-closed, and a target that the server refuses fails when the channel is opened. No
  listening port is used on this machine.
- The client holds a server to the protocol more closely. A server that answers a request on a channel it has already
  closed loses the whole connection.

### TelnetOptions

Package `NetTiller.Protocol.Telnet`, namespace `GoldBull.NetTiller.Protocol.Telnet`, bound with `UseTelnetProtocol` (by
convention from `NetTiller:Telnet`).

| Option | Default | Meaning |
|---|---|---|
| `Allow` | `false` | Whether connections over Telnet are allowed in this credential domain. While `false`, a connection over Telnet is refused with a `DeviceUnsupportedException` before any socket is opened. Telnet is cleartext and has no host-key pinning; see [section 9](09-security-model.md#9-security-model). |
| `DefaultPort` | `null` | The port of a device reached over Telnet when neither the target nor `NetTillerOptions.Port` names one; `null` means `TelnetOptions.DEFAULT_PORT` (23). 1 to 65535. Binds from `NetTiller:Telnet:DefaultPort` or the section of a keyed domain. The descriptor of the protocol reads it once, when it is first resolved. |

The public constants are `TelnetOptions.PROTOCOL_KEY` (`"telnet"`) and `TelnetOptions.DEFAULT_PORT` (23).

### Endpoint pools

`EndpointPoolOptions` holds the settings of the pools of the endpoint protocols of a
credential domain. The options are named after the service key of the domain. A domain added with
`AddNetTiller("NetTiller")` reads them from the `Endpoints` subsection of its section, for example
`NetTiller:Endpoints:Capacity:echo`.

| Option | Default | Meaning |
| --- | --- | --- |
| `Capacity` | empty | Concurrent leases per device identity, by pool group or by protocol key (compared ignoring case); each value is at least 1. The entry of the group wins over that of the protocol; without either, the default capacity of the descriptor applies. A shared lease store fixes the capacity of a key with the first live claim, so processes that are configured differently get the first one until its rows expire. |
| `PoolIdleTimeout` | 1 min | How long an endpoint lease that is kept for reuse may stay idle (1 s to 24 h). A protocol can give its requests a time of their own (`DeviceEndpointRequest.IdleTimeout`), which then counts instead. |

`NetTillerOptions.MaxConcurrentSessionsPerDevice` bounds the concurrent command-line sessions plus the leases of the
endpoint protocols that declare the lease group `session`, per device identity, per process or per lease store. It does
not bound a protocol that has a group of its own, whose capacity is `Capacity`. A request names a group with
`DeviceEndpointRequest.PoolGroup`.

The validation reports every `Capacity` entry whose key is not a well-formed protocol or group name or whose value is
below 1, and a `PoolIdleTimeout` outside its
range, for example `Endpoints:PoolIdleTimeout must be from one second to 24 hours.`

### Payload redaction

`PayloadRedactionOptions`, which the RESTCONF protocol package uses, holds the names that
`NameBasedPayloadRedactor` masks in the XML and JSON payloads of typed operations. A domain added with
`AddNetTiller("NetTiller")` reads it from the `PayloadRedaction` subsection of its section, for example
`NetTiller:PayloadRedaction:RedactedNames:0`. `AddNetTiller` registers a redactor with these options for each domain,
which the device operation runner uses when no registered `IPayloadRedactor` handles the protocol.

| Option | Default | Meaning |
| --- | --- | --- |
| `RedactedNames` | `password`, `secret`, `passphrase`, `private-key`, `community`, `token`, `auth-key`, `priv-key`, `psk`, `key`, `md5`, `sha`, `md5-key`, `sha-key`, `hmac-key`, `key-string`, `key-value`, `authentication-key`, `auth-password`, `priv-password`, `encrypted-password`, `hashed-password`, `pre-shared-key`, `shared-secret`, `client-secret`, `api-key`, `access-token` | The XML elements and attributes and the JSON properties whose values are masked. Configured names are added to the defaults. At most 256 names of at most 64 characters, none blank or with a control character. |

A name is compared with the local name, ignoring a namespace or module prefix, letter case, hyphens and underscores.
Redaction by name is best effort: a secret under an unlisted name, or inside free text, is masked only when it is a
registered secret. A payload that is not valid XML or JSON, has a document type declaration, is nested more than 64
levels deep or is longer than 1,048,576 characters is withheld as a whole.

### Validation

`NetTillerOptionsValidator` (an `IValidateOptions<NetTillerOptions>`, registered with the first `AddNetTiller`) checks
what can be decided from the options alone and reports **all** failures together, each prefixed `[key] ` for a keyed
domain, never with a secret value:

- `Host` and `DeviceType`, when set, are not blank; `Port` is 1 to 65535.
- `EnterSequence` and every entry of `EnterSequences` are valid ([Enter sequence](#enter-sequence)): the messages are
  `EnterSequence is not valid: ...`, `EnterSequences['key'] is not valid: ...` and `EnterSequences must not hold a blank
  device type.`, and none of them repeats the value.
- `ConnectionTimeout`, `ReadTimeout`, `ConfigReadTimeout`, `FileTransferTimeout`, `FileTransferStartTimeout`,
  `SessionCloseTimeout` and `ApprovalTimeout` are positive and at most `int.MaxValue` milliseconds; `SessionAcquireTimeout` is zero,
  positive (at most `int.MaxValue` milliseconds, so that a longer wait cannot fail later, and only while the device is
  busy) or infinite; `MaxConcurrentSessionsPerDevice` and `MaxBufferedOutputLength` are at least 1.
- `GovernanceCallTimeout`, when set, is in range (`GovernanceCallTimeout must be at least one millisecond and at most
  int.MaxValue milliseconds.`).
- Key material is consistent (no blank `PrivateKey` or `PrivateKeyPath`; a passphrase needs a key).
- `FileTransferRoot` is an absolute path; `SessionLogDirectory` is an absolute directory path (blank is refused).
- `RedactCommandOutput` is not combined with a `SessionLogDirectory`. The fixed text names the other recordings that are
  refused too: a transcript sink, and `DeviceConnectionOptions.TranscriptWriter` or `TranscriptSink`.
- The session pool options are within the ranges of the table above (`SessionPoolMaxIdleSessions must be from 1 to 256.`
  and similar messages that name the option and never a value), whether or not the pool is enabled.
- Every `SecretLinePatterns` entry is a valid regular expression.
- `AuditFailureMode` is a defined value (`AuditFailureMode must be FailOpen or FailClosed.`).

Further validators of `NetTillerOptions` stand next to it:

- The feature log holds no open problem, and every requirement stated with `RequireFeature` is met
  ([section 2](02a-layering-and-feature-model.md#the-feature-model)).
- The platform extensions attached to drivers are valid, and no driver operation was recorded that a
  `DeviceDriverRegistry` registered by the application leaves unused.
- `AuditFailureModeValidator` (below).
- Once `AddSecretDecoder` was called: no two decoders for one scheme in one place, and no scheme that breaks the grammar
  ([secret references](01-standalone-use.md#secret-references)).

`AuditFailureModeValidator` fails the options of a credential
domain that fails closed (`AuditFailureMode.FailClosed`) in a container that has **no audit sink**, because the audit filter exists
only when a sink is registered, so such a domain would run every operation unaudited with no signal: *`AuditFailureMode is
FailClosed, but no audit sink is registered, so no operation could be recorded and none would be refused. Register a sink with the
audit sink verb of the governance builder, or set AuditFailureMode to FailOpen.`*, with `[key] ` first for a keyed domain. A host
that validates on start fails to start, and every other host fails at the first use of the client. The check asks the container
whether an audit sink is registered and constructs nothing (a sink may read the options of NetTiller in its constructor); a container
that cannot answer the question is not checked.

`RemoveFileTranscriptSink()` registers one more validator of `NetTillerOptions`. It fails the options of a credential domain
that names a `SessionLogDirectory` after the file transcript sink was removed for that domain, with a fixed text
([default groups](02a-layering-and-feature-model.md#default-groups)); it judges only a domain whose sink the feature log shows as removed.

`SshOptionsValidator` (registered by `UseSshProtocol`) checks `DefaultPort`, when set, is 1 to 65535; `HostKeyVerification` is a defined mode; `KeepAliveInterval` is
zero or positive and at most `int.MaxValue` milliseconds; `MaxConcurrentChannels` is 1 to 100; every fingerprint is a
valid 43-character base64 SHA-256 value (or a list of them); the jump host is complete (host, port, user name, and a
password or key; a passphrase needs a key); and, under `Strict`, the jump host has a matching pin (by the lookup order
above). A device's pin cannot be checked here, because the device is resolved per call; under `Strict` an unpinned
endpoint is refused when the connection is resolved, before a socket is opened. The SSH transport also validates the
options of its domain each time it opens a connection and fails with an `OptionsValidationException` that lists every
problem. `TelnetOptionsValidator` (registered by `UseTelnetProtocol`) checks that `DefaultPort`, when set, is 1 to 65535. Both
validators run when the client of a domain is first resolved, because the descriptor of the protocol carries `DefaultPort`:
a failure of the options of the protocol surfaces there, not at the first connect.

Credentials are deliberately **not** required by validation: they may come from a target or a provider, so their
presence, the host, the device type and the pin are checked when a connection is resolved, before anything is opened.

**`ValidateOnStart`.** `AddNetTiller(section, ..., validateOptionsOnStart: true)`,
`UseSshProtocol(section, validateOptionsOnStart: true)`, `UseTelnetProtocol(section, validateOptionsOnStart: true)` and
the `validateOptionsOnStart` switch of `UseConnectRetryPolicy` (`NetTiller.Resilience`) call `ValidateOnStart()`: a host
that runs start-up validation (the Generic Host and `WebApplication` do) fails to start with an
`OptionsValidationException` that lists every problem. Without the switch, validation runs when the options are first
read: those of `NetTillerOptions` when the client or the endpoint resolver of the domain is first resolved. The
`Action<>` overloads of `AddNetTiller`, `UseSshProtocol` and `UseTelnetProtocol` have no such switch. Some checks run at
start whatever the switch says:

- A problem in the feature log (a verb that could not do what it was asked) fails the start of every host that calls
  `AddNetTiller` and runs start-up validation.
- `RequireFeature` switches on start-up validation of the `NetTillerOptions` of its domain.
- Some packages register start-up validation of their own: the output-parser and driver requirements of the workflow
  steps and the Durable Task activities ([section 1.1](01-standalone-use.md#11-registration)), the governance packages with options and the
  connection guards of `NetTiller.Resilience`.

When several option types are invalid, start-up throws an `AggregateException` holding one `OptionsValidationException`
for each; the registration of the workflow steps validates `NetTillerStepOptions` when its own switch is on
([section 11](11a-registration-and-step-catalogue.md#11-workflow-steps)).

### Options of the optional packages

These classes are not part of the three above. Their members, defaults and limits are described with the feature.

| Options | Package | Set with | Configuration section bound | Where |
|---|---|---|---|---|
| `ConnectRetryOptions` | `NetTiller.Resilience` | `UseConnectRetryPolicy(configure)`, `UpdateConnectRetry`; one instance for each credential domain | none | [4.7](04e-sessions-leases-and-filters.md#47-connect-retry-and-the-session-pool) |
| `TokenBucketOptions`, `CircuitBreakerOptions`, `LockoutGuardOptions` | `NetTiller.Resilience` | `UpdateTokenBucket`, `UpdateCircuitBreaker`, `UpdateLockoutGuard`, or `services.Configure<T>` | none | [4.20](04h-governance-packages.md#420-the-connection-guards-of-nettillerresilience) |
| `PolicyEngineOptions` | `NetTiller.Governance.PolicyEngine` | configuration, `UpdatePolicyEngine` | `NetTiller:Governance:PolicyEngine` | [4.16](04h-governance-packages.md#416-the-policy-engine) |
| `DenyListsOptions` | `NetTiller.Governance.DenyLists` | configuration (registered by `AddDangerousCommandLists`) | `NetTiller:Governance:DenyLists` | [4.17](04h-governance-packages.md#417-dangerous-command-lists) |
| `AuditChainOptions` | `NetTiller.Governance.AuditChain` | configuration (registered by `AddHashChainedAudit`) | `NetTiller:Governance:AuditChain` | [4.19](04h-governance-packages.md#419-the-hash-chained-audit) |
| `NetTillerHealthOptions` | `NetTiller.Health` | `AddHealthChecks(configure)`; one instance for each credential domain | none | [10.6](10c-health-and-audit.md#106-health-checks) |
| `TextExtractTemplateOptions` | `NetTiller.Templates.TextExtract` | the `configure` argument of `UseTextExtractTemplates` | none | [4.4](04b-parsing-templates.md#44-parsing-structured-output) |
| `DeviceInventoryConfigurationOptions` | `NetTiller.Core` | the argument of `AddConfigurationInventorySource` | reads `NetTiller:Inventory` unless told otherwise | [1.4](01-standalone-use.md#14-configuration) |
| `LinuxDriverOptions` | `NetTiller.Drivers.Linux` | `UpdateLinuxDriver(configure)` | none | [7.3](07b-platform-notes-and-experimental-drivers.md#73-linux-sudo-and-runningconfigcommand) |
| `JuniperDriverOptions` | `NetTiller.Drivers.Juniper` | `UpdateJuniperDriver(configure)` | none | [8.5](08-commit-model-safety.md#85-automatic-rollback-on-junos-and-pan-os) |
| `PaloAltoDriverOptions` | `NetTiller.Drivers.PaloAlto` | `UpdatePaloAltoDriver(configure)` | none | [8.5](08-commit-model-safety.md#85-automatic-rollback-on-junos-and-pan-os) |

`LinuxDriverOptions`, `JuniperDriverOptions` and `PaloAltoDriverOptions` each hold an `EnterSequence` too ([Enter sequence](#enter-sequence)).

`ConnectRetryOptions` is validated with messages that name the option and never a value: `MaxAttempts must be from 1 to
8.`, and the limits of `InitialDelay` (zero up to `MaxDelay`), `MaxDelay` (at most five minutes) and `JitterPercent`
(0 to 100). Its default `MaxAttempts` is 1, so selecting the policy without raising it never repeats a connect.
