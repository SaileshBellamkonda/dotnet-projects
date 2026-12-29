# NetTiller — Security model

## 9. Security model

- **Credentials never enter workflow history.** Credentials come only from the worker's options (a credential domain) or
  a provider, never from a request. Either can hold a secret reference instead of the secret
  ([secret references](01-standalone-use.md#secret-references)), so a vault, an environment variable or a file can hold the secret and the
  configuration only says where. `DeviceConnectionOverrideV2` carries `Host`, `Port`, `DeviceType` and `EnterSequence` only, and
  `NetTillerRequestPolicy` resolves a request to a `DeviceTarget` that holds those four values and no credentials.
  Reflection tests in `test/nettiller/Workflow` (`DeviceDtoSerializationTests` for the request contracts,
  `WorkflowDtoSerializationTests` for the workflow inputs and results) assert that none of them has a member whose name
  matches `password|secret|key|passphrase|token|credential` (the target's `ServiceKey` selects a credential domain and
  is not a credential; the step result types are out of scope because the probe result carries only public host-key
  fingerprints).
- **Connection override policy.** `NetTillerStepOptions.AllowRequestConnectionOverride` defaults to `false`: a request can
  then reach only the configured target, because an override would send the configured credentials to whatever host and
  port the request names. Set it to `true` for a domain that must let a request redirect host, port, device type and Enter sequence. A
  request value equal to the resolved configuration is not an override, so workflows, which always send the host, port and
  device type of their target, still run against a domain that configures its host. A domain with no configured host
  needs `true`, since its requests must name one ([section 11.6](11b-conventions-failures-and-options.md#116-request-override-policy)).
- **Host keys.** `SshOptions.HostKeyVerification` is `Strict` by default: an unpinned endpoint is refused before a
  socket is opened, and pins are per endpoint ([section 3](03-options.md#3-options-and-validation)). `AcceptAny` is for bootstrap
  and labs only and logs a warning containing the accepted (public) fingerprint. A jump host is pinned like a device,
  and the device behind it is verified against its own pin, never against the loopback address of the tunnel.
- **Keyboard-interactive answers one prompt.** `SshOptions.AllowKeyboardInteractive` (default `true`) answers the
  first prompt of the exchange with the account password and nothing else, for the device and for the jump host alike.
  The prompt text is not matched (devices send empty or unusual prompts). A further prompt, in a later round or beside
  the first prompt, is never answered: PAM's `Current password:`, `New password:` and `Retype new password:` on an
  expired account (a PAM stack that accepts an unchanged password would otherwise let the probe set the password to
  itself) and a one-time code (wrong codes count toward an MFA lockout). It ends the attempt, and the call fails as
  `DeviceAuthenticationException` before any response message is built. A round without prompts is acknowledged and
  does not use up the answer. The open of a shell has the same guard against an account whose password has expired
  ([section 15.2](15-known-limitations.md#152-transport-sessions-and-leases)). The cost: a server that chains password and a verification code
  in one keyboard-interactive exchange cannot be logged in to with the account password (use a key); the password goes
  to the first prompt of the exchange, which may be the code.
- **Telnet (`TelnetOptions.Allow`, default `false`).** Registering the Telnet package does not enable it. While
  `Allow` is `false`, a connection over Telnet is refused with a `DeviceUnsupportedException`
  before a socket is opened (in the workflow layer the non-retriable `[NT:Unsupported]` failure; the steps decide
  nothing about Telnet themselves). The refusal belongs to the Telnet package, so it holds for every path that reaches
  a Telnet device, including a request override and a custom driver registered with `ConfigureDrivers`. A device type
  does not say whether it is reached over Telnet: the credential domain does, by selecting `UseTelnetProtocol`, so the
  gate is per domain. When it
  is allowed:
  - **Cleartext.** Every byte crosses the network unencrypted: the user name, the password, the enable secret, every
    command, and every line of output. Telnet has no equivalent of SSH's encrypted channel; there is nothing this
    library can do about that beyond refusing it by default and logging a Warning (host and port only,
    [event 1200](10a-instruments-and-logging.md#103-logging)) on every connection made, so an operator watching the log sees every device reached
    this way.
  - **No host-key pinning.** Telnet has no host key, so there is nothing to pin and nothing that authenticates the
    device to the client; `SshOptions` is not consulted for a Telnet connection. A Telnet session has no protection
    against a machine-in-the-middle beyond whatever the network path itself provides.
  - **No jump host and no file transfer.** The jump host belongs to the SSH package and a Telnet connection is always
    direct. A connection without a shell, which a file transfer to some platforms rides on, does not exist over
    Telnet (the descriptor of the protocol says so); `TransferFileAsync` refuses a domain that selected Telnet.
  - **No key-based authentication.** A password is required; a private key or key path in the credentials of a Telnet
    device is refused before anything is opened, because the descriptor of the Telnet protocol accepts a password only.
    A user name is optional (some devices prompt for a password only).
  - **The session limit is per device identity.** The identity is `DeviceTarget.DeviceKey` when set, else `host:port`,
    so `ssh:22` and `telnet:23` to the same device (two credential domains) get separate slots unless both targets carry the same `DeviceKey`.
    Prefer one protocol per device, and set `DeviceKey` when a device is reachable both ways.
  - **The password is sent at most once per login.** The login dialog of the platform (`DialogLoginSpec`) types the user
    name once, in answer to its prompt, and the password once, in answer to its prompt. A prompt for the user name that
    appears after the user name or the password was typed, a prompt for the password that appears after it was typed,
    and a refusal end the login with a `DeviceAuthenticationException` and never a second attempt, because a repeated
    wrong password can lock the account.
  - **The Enter nudge never follows an unfinished answer.** An Enter key is written only when the channel was silent
    for a whole `ReadTimeout`, so a device that is merely slow (it echoes the user name, then asks its authentication
    service) is never nudged into taking an Enter for an empty password. A device that stays silent longer gets one
    after each such timeout. With no user name configured nothing answers a prompt for the user name, so this Enter can
    be written at such a prompt.
- **Exception and log hygiene.** Exception messages carry no device output, command text or secrets (a config-line
  rejection puts the command and output in `DeviceConfigException.Command`/`Output`/`MatchedError` **properties** by
  design, and `PartialOutput` carries read output; treat those as sensitive). The libraries under NetTiller can carry
  device text in their exceptions (the description of an SSH disconnect, the reason of a refused channel, the error
  line of an SCP server), so NetTiller never attaches them: the inner exception of a failed connection, file transfer,
  jump host connection or write is a stand-in that names only the library type and, for a socket failure or a
  disconnect, its error code or reason, and `ToString()` of a NetTiller exception carries no text the device sent. An
  exception that is handed to a logger or put on a span goes through `DeviceExceptionSanitizer`, an allow-list: a
  `NetTillerException` is trusted because its message is fixed text, and every other exception is reported by its type
  name alone. Core logs failures it throws at Debug with a bounded reason; the workflow step layer logs one line per
  failed attempt with the operation, code, device type and device (host and port) and, for a classified failure, the
  exception type name but never its message. A failure classified `Unknown` (or `UnknownAfterChange`) is logged at Error **together with the
  exception** (its message and stack trace), because nothing is known about it; treat that log sink as sensitive
  ([section 10.3](10a-instruments-and-logging.md#103-logging)).
- **Three different masks.**

  | Where | Mask | What it covers |
  |---|---|---|
  | `ConfigRedactor`, `ConfigSnapshot.Text`, redacted command output | `<redacted>` | Secret lines and values of a configuration, of text you pass in and, with `RedactCommandOutput`, of the device text a session hands out. |
  | Session transcript (`SessionLogDirectory`) | `********` | The login password, the enable secret, the private key and the key passphrase of the session (decoded from a [secret reference](01-standalone-use.md#secret-references) or literal), also when they arrive in pieces. Reads are logged after normalization, and a device echoes what it is sent, so configuration lines you type appear in the transcript. The commands the client sends are not recorded; the writes of the final logout are. Files are created exclusively and owner-only on Unix ([section 10.5](10b-tracing-and-transcripts.md#105-session-transcripts)). The same rule is public as `SecretMasker` (with `SecretMaskStream` for text in pieces), which the recording transport of the testing package uses too. |
  | Results and failures of the workflow steps and the Durable Task activities (`SecretMasker.ForCredentialDomain`) | `***` | The secrets of the credential domain removed from every returned output and failure text: the device `Password`, `PrivilegedModeSecret`, `PrivateKey` and `PrivateKeyPassphrase` of `NetTillerOptions` and whatever the `ISecretsContributor` registrations of the domain return (the SSH package contributes the jump host password, key and passphrase, Telnet nothing; a secret of one to three characters only as a whole token, a longer one wherever it occurs; PEM keys also line by line, `\n`-escaped and unwrapped; occurrences that overlap or touch share one mask). **Provider-supplied credentials are not known to it, and neither is a value decoded from a [secret reference](01-standalone-use.md#secret-references): it knows the text of the options, which for a reference is the reference.** The text of a failed call, in a failure and in a log, is also masked with the credentials that the call signed in with (`SecretMasker.MaskForFailure`), which covers both; returned output is not. |

  The recording transport (`RecordingTransport`, section 13 of `docs/dev/nettiller/testing.md`) holds back the end of a read that could begin
  a secret and records what is still held at close as the mask. Its masking knows only the secrets it was given: the
  enable secret of a credential that belongs to one target is recorded as typed, a secret of fewer than three characters
  is never masked and one of three to seven characters inside a longer word is not recognised there, so the refusal to
  write a text in which a secret survives fires only for a secret it recognises.

- **RESTCONF is HTTPS only.** `NetTiller.Protocol.RestConf` has no clear-text mode and speaks TLS 1.2 and 1.3 only. Trust
  is `System` by default, so a server that no trusted root vouches for, a self-signed one included, fails closed with
  `DeviceHostKeyException`; `PinnedOnly` and `SystemAndPinned` pin the SHA-256 of the subject public key info.
  `AllowUntrustedServerCertificate` is for labs, is refused with the pinned modes, and logs warning 7202 on every
  connection. The client follows no redirect (a credential never reaches another address; warning 7208), uses no
  proxy unless `UseProxy` is set, and keeps no cookie. The credential is a client certificate, a bearer token or a
  user name with a password; one that is missing or cannot be sent fails before the device is connected, with a fixed
  message. The key of a client certificate stays in memory, except on Windows, where it is in a user key file ([section 19.4](19-restconf.md#194-authentication)). Details: [section 19.3](19-restconf.md#193-tls-trust-modes-and-pins)
  and [section 19.4](19-restconf.md#194-authentication).
- **NETCONF is TLS only.** `NetTiller.Protocol.NetConf` speaks TLS 1.2 or later with mutual authentication. The client
  certificate is the only credential. Trust is `System` with revocation checking on; `PinnedOnly` and `SystemAndPinned` pin
  the subject public key info of the server or of an authority, and `AllowUntrustedServerCertificate`, off by default and
  refused with the pinned modes, forgives every certificate error and logs warning 7102 on every connection. On Windows the
  key of a PEM certificate sits in a user key file while the connection lives. The persist token of a confirmed commit lets
  whoever holds it confirm or cancel the commit: it is never logged, transcripts mask it, and a workflow or orchestration
  history holds it. Details: [section 22.3](22a-netconf.md#223-tls-trust-modes-pins-and-client-certificates) and
  [section 22.6](22a-netconf.md#226-confirmed-commit).
- **Credentials of endpoints.** The [endpoint model](04e-sessions-leases-and-filters.md#endpoint-leases) adds `Token`,
  `ClientCertificatePem`, `ClientCertificateKeyPem` and `Additional` to `DeviceCredentials`. `Additional` is a set of further secrets under keys that the protocol package chooses. Each value may be a
  [secret reference](01-standalone-use.md#secret-references). Every member, `Additional` included, is part of the
  credential fingerprint, so a pooled connection is never handed to a caller with other credentials. `ToString` shows
  none of them. The secrets of the domain and of the call are masked in the failure text and the recorded payloads of
  typed operations. A token that a connect delegate obtains by itself, for example from a login request, is not known to
  Core and is not masked. A request whose credentials hold a kind of secret that the descriptor does not list in
  `AcceptedSecrets` is refused.
- **Lockout across protocols.** The lockout guard counts the refusals of a credential by a device together for the
  command line and every endpoint protocol, so a second protocol gives a wrong password no extra tries. A refused
  authorization (`DeviceAuthorizationException`, kind `AuthorizationDenied`) never counts toward a lockout: the device
  accepted the login ([section 4.20](04h-governance-packages.md#420-the-connection-guards-of-nettillerresilience)).
- **Payload redaction of typed operations.** A transcript records the body of a message only when the descriptor of
  the protocol sets `PayloadRedaction`; otherwise it records the envelope and the length of the body. The body passes a
  redactor before it is written: the first registered `IPayloadRedactor` that handles the protocol, else
  `NameBasedPayloadRedactor`, which masks the values under the names in
  [`RedactedNames`](03-options.md#payload-redaction) and the registered secrets. Redaction by name is best effort. It does
  not find a secret in a field whose name is not listed, or inside free text, unless that secret is registered. While
  `RedactCommandOutput` is on, the runner refuses a protocol that does not set `PayloadRedaction`
  (`DeviceUnsupportedException`). RESTCONF sets it and masks the values of the secret list keys of its payloads as well
  ([section 19.11](19-restconf.md#1911-transcripts-redaction-and-replay)).
- **Config secrets and command output.** A running configuration contains secrets. The client returns redacted text
  (`RedactConfigSecrets`, on by default) plus the hash of the normalized unredacted text; the `Config/Get` step returns
  the same (normalize, hash, redact, scrub, cap). Command output is **not** redacted by default:
  `SendCommandAsync(target, "show running-config")` and the `Command/Send` and `Command/SendBatch` steps return what the
  device printed (the step layer only scrubs the secrets held in the options, see the table above), and
  `DeviceSession.GetConfigAsync` (inside `ExecuteAsync`) returns the raw configuration. Do not fetch a configuration
  that leaves a trust boundary through those paths without `RedactCommandOutput` or a `ConfigRedactor.Redact` of your
  own. The snapshot hash covers the unredacted text, so it is not free of secrets: someone who holds it and can guess a
  low-entropy secret can confirm the guess offline. Ask for the keyed hash (`ConfigRetrievalOptions.KeyedHash`,
  [section 4.3](04a-client-and-sessions.md#43-configuration-snapshots)) where the hashes are stored where others can read them. The
  backup requests of the workflow steps and of the Durable Task activities carry only the flag `KeyedHash`; the key is the
  `ConfigHashKey` option of the worker, never part of a request, a result or a failure message, and removed from every text
  the worker returns. Keep it in a secret store of the host, not in a file of a repository.
- **Redacted command output (`NetTillerOptions.RedactCommandOutput`, default `false`).** With it, the sessions that the
  client of the credential domain opens mask the device text they hand out with the redaction of a snapshot: the built-in
  rules, the added secret-line and stateful rules and `SecretLinePatterns`, read when the client is made and independent
  of `RedactConfigSecrets`.
  - **Covered:** output, prompt, parsed result and parse error (the parser reads the redacted text) of
    `SendCommandAsync`, `SendCommandsAsync` and the commands sent on a session of `ExecuteAsync` (a fleet run included)
    or `OpenAsync`; `ConfigResult.Output`; the text that `DeviceSession.GetConfigAsync`, `CommitAsync`, the mode
    methods, a save and a driver operation return; `Command`, `MatchedError` and `Output` of a
    `DeviceConfigException`; the partial output of a read that timed out; `DeviceProbeResult.Prompt`; and the step and
    activity results built from these. A redaction that fails masks every line and does not throw.
  - **Decisions are unchanged.** Prompt detection, error patterns, `FailedWhenContains`, pagination and hashes work on
    the text as the device printed it; what a product decides from returned text (a guard of a configuration step, a
    port-state check) is decided on the redacted text. A configuration step or activity places a rejection that has no
    line index and names a masked command on the last sent line only when the name is exactly the built-in redaction of
    that line and of no other; otherwise it does not place it (no rollback, impact unknown).
  - **Echo and unsafe lines.** A line the session sent that the rules mask is masked too where a reply ends a line with
    it (the echo behind a prompt). A line the device wrote with a backspace, a control character other than the tab, or
    an escape sequence other than a graphic rendition or the private modes 1, 12, 25 and 2004, or that a lone carriage
    return splits, is masked wherever a part of it is handed out, without asking a rule, and so is a line elsewhere in
    the same text that reads like a part of it (this over-masks prompt redraws and window titles). A return before which
    the line showed nothing but spaces, tabs, graphic renditions and those modes splits nothing. A read that ends before
    the prompt (`ReplyEndPattern`, `ReadUntilQuiet`, a timeout) has its unfinished last line and the whole next reply masked, as
    does the reply after a failed operation or a raw write, and the pool does not reuse such a session.
  - **Refused while on:** `DeviceSession.ReadAsync`; the facilities of a leased session; a driver operation whose result
    is not text; a configuration line that holds `<redacted>` (a redacted copy would write the mask to the device); more
    sent secret lines than a session can remember.
  - **Never beside a recording,** which receives the text as printed: the options are refused with
    `SessionLogDirectory`, a client is refused when a transcript sink reaches it, a session is refused with
    `DeviceConnectionOptions.TranscriptWriter` or `TranscriptSink`, and the recording of the testing package refuses its
    connections.
  - **Not covered:** a transport, transport factory or session factory of the host that records or hands out text on its
    own; raw transport access of a capability provider; the contents of a downloaded file; the snapshot text with
    `RedactConfigSecrets` off; a session that the client did not open; the failure of a login of a session factory that
    makes options of its own; `DeviceProbeResult.ServerVersion`; the text the
    caller passed in (`CommandResult.Command`, `PlannedText`, `FailureMatch`, `ConfigResult.PlannedLines`); an echo the
    device wraps or rewrites; and free-form text that quotes a secret in a form no rule knows. Redacted text cannot be
    restored to a device.
- 🔒 **Cleartext configuration commands in history.** The commands of a workflow push (and every command of a run) are
  stored **verbatim** in the workflow input and history, and in the step inputs. Redaction applies to device *output*,
  not to these inputs. **Never put a secret in a command**; use a device-side secret mechanism (a file already on the
  device, a secret store of the device). The `secret:` marker of [secret references](01-standalone-use.md#secret-references) applies to
  credentials only and is not decoded in a command. Rejected lines are echoed, scrubbed and bounded, in failure reasons.
- **File paths.** `NetTillerOptions.FileTransferRoot` confinement ([section 6](06-file-transfer.md#6-file-transfer)); inline uploads are
  capped by `NetTillerStepOptions.MaxInlineTransferBytes`; downloads never return content in a result.
- **Untrusted targets.** NetTiller connects to whatever it is handed. Resolve inventory names to hosts server-side.
- **Governance.** `INetTillerOperationFilter` is the place to allow and deny operations (the client cannot skip the
  filters, [section 4.8](04e-sessions-leases-and-filters.md#48-operation-filters); the rate limit is the token-bucket guard on connects of
  `NetTiller.Resilience`, [section 4.12](04g-connection-guard-dry-run-and-fleet.md#412-the-connection-guard)), and an `IAuditSink` receives one event, without free
  text, for every operation and for every refusal by a command policy, an approval hook or a write gate
  ([section 10.7](10c-health-and-audit.md#107-audit-events)). An approval hook decides on the context of every operation and a command policy
  on the commands of a request, with the context of the call and the actor, both failing closed
  ([section 4.9](04f-approval-actor-and-write-gate.md#49-approval-hooks-and-command-policies)). Filters, hooks and the command policy judge the **call**. The
  **session write gate** judges every write that a session makes for its caller, whatever path reached the session,
  `ExecuteAsync`, a leased session and the steps and activities of the product included: a command, a configuration
  line, the configuration-mode command the caller chose, raw text, a commit comment, the save, and the upload request
  (as `WriteKind.FileTransfer`) ([section 4.11](04f-approval-actor-and-write-gate.md#411-the-session-write-gate)). A connection guard decides every attempt
  to connect ([section 4.12](04g-connection-guard-dry-run-and-fleet.md#412-the-connection-guard)). Gates and guards are opt-in; `NetTiller.Core` ships the
  contracts, and the ready-made gates are in `NetTiller.Governance.PolicyEngine` and `NetTiller.Governance.DenyLists`.
  The commands of `ExecuteAsync` and of a leased session pass no filter, hook or command policy again, so an
  application that hands a session to less trusted code registers a write gate, or wraps the session. That includes the
  product's own steps and activities `Command/SendBatch` and `Config/Send` and the workflows and orchestrations built on
  them (`Device/RunCommands`, `Fleet/RunCommands`, `Config/Push`, `Fleet/Push`, `Port/Down`): they run inside
  `ExecuteAsync`, so no command policy is asked for them and an approval hook and an audit sink see the kind `Execute`
  with a `CommandCount` of 0, while a write gate is asked about what they type (details in
  [section 4.9](04f-approval-actor-and-write-gate.md#49-approval-hooks-and-command-policies), **The product's own steps and activities**). Limits of a
  gate:
  - A text rule is not authorization: keep device AAA and command sets. A device accepts abbreviations and aliases a
    rule may not expect (`wr er`), and a prefix list does not reach a command after a shell separator, a command given
    by path or through `sudo -n`, or flags in another order.
  - A raw write is not validated by Core, so a control character in it (NUL, backspace, Ctrl-U, an escape sequence) is
    not matched, and a raw write split across calls is judged call by call.
  - A session built by hand is governed only when its author sets `DeviceConnectionOptions.WriteGate`.
  - The text the engine writes by itself (login, pager keys, mode exit, probes, the commands of a file transfer) is not
    asked about, and neither is a download; the bytes of an upload, the channels a capability provider opens, and the
    parts of a commit line that are not in the gate's detail are not seen.
  - The commands themselves are stored verbatim in workflow and orchestration history and step inputs (the bullet above),
    which no policy redacts.
  - The default deny lists of eleven platforms are unverified (marked `DangerousCommandList.Unverified`); only those of
    `linux`, `nokia_srl` and `vyos` are exercised against a real device by an integration test.

  The actor that governance reads is asserted by the caller and never verified
  ([section 4.10](04f-approval-actor-and-write-gate.md#410-the-actor-of-a-call)): authorization stays with the host and the device.
- **Extension points run in your process.** A package, a transport factory, a capability provider, an operation filter,
  a driver, a secret decoder, a gate, a lease coordinator or the connect delegate of an endpoint protocol runs with the privileges of the host and sees what its seam
  carries (a transport sees every credential and every byte). Nothing is discovered or loaded by name or from a
  directory: a package takes part only when the application references it and calls its registration. A credential
  domain reaches devices over the one session protocol that its registration selected (`UseSshProtocol`,
  `UseTelnetProtocol` or `UseCustomProtocol`; each replaces an earlier selection). A transport selected with
  `UseCustomProtocol` is usable once its factory is registered, with no further consent switch, so the selecting call is
  the decision; the cleartext gate of Telnet stays `TelnetOptions.Allow`.
- **Pooled sessions share a shell.** With `SessionPoolEnabled`, callers with the same device and credentials share the
  state of a shell ([section 4.7](04e-sessions-leases-and-filters.md#47-connect-retry-and-the-session-pool)); leave the pool off where a command can
  leave something behind that another caller must not inherit.
- **Regular expressions from requests.** A pattern is matched against text a device controls. Core compiles the
  patterns of a read with the linear-time engine first, which crafted output cannot make run long, falls back to the
  backtracking engine only for a construct the first one does not support (lookaround, back reference), and gives
  every expression a match timeout (5 seconds); a timeout is a `DeviceReadException` around the
  `RegexMatchTimeoutException`, wherever in an operation the session evaluates the expression (not retriable once
  something that the device may act on was written, [section 4.1](04a-client-and-sessions.md#41-client-api-versus-session-api)). The steps check a
  request's patterns before a session opens and refuse an invalid pattern (`[NT:Unsupported]`); they evaluate guard
  patterns and the error pattern of a command with a 1 second timeout, and a pattern that takes longer is
  `[NT:Unsupported]` as well, as is a request pattern that times out inside Core
  ([section 11.2](11a-registration-and-step-catalogue.md#112-step-catalogue)). The workflows
  evaluate their own verification and guard
  patterns with the linear-time engine only, so that a replay reaches the same decision, and reject the constructs it
  does not support ([section 12.2](12a-catalogue-replay-and-push-flow.md#122-replay-safety)).
