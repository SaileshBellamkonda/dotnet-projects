# NetTiller — Known limitations

## 15. Known limitations and leftovers

Everything here is documented behaviour or a known gap, not an accident. [Section 15.1](#151-what-is-not-verified)
says how far each platform and area has been checked against real devices. Sections 15.2 to 15.8 list the limits of
the engine and the features that are absent, each with its consequence and the way around it;
[section 15.9](#159-the-workflow-layer) lists the limits that belong to the workflow layer. The Durable Task layer
documents its own limits in [the DTFx guide](../dtfx/index.md). [Section 16](16-troubleshooting.md#16-troubleshooting) maps symptoms to
causes.

### 15.1 What is not verified

Five kinds of evidence stand behind the behaviour described in this document. The table below says which one applies.

- **Live, committed (Docker).** A committed test runs against a real server in a container started by Berth:
  an OpenSSH server (`lscr.io/linuxserver/openssh-server`, OpenSSH 10.3 on Alpine) and a BusyBox `telnetd`. These tests
  carry the trait `Category=Docker`. They run where a Docker engine answers and skip, with a reason, where none does;
  an engine that answers but cannot start the container fails them
  (development-process.md, `docs/dev/development-process.md`,
  section 13.5 of `docs/dev/nettiller/testing.md`).
- **Live, committed (ContainerLab).** A committed test runs against a node that containerlab deploys: Nokia SR Linux
  26.7.2 (`ghcr.io/nokia/srlinux:26.7.2`), FRRouting 10.7.1 (`quay.io/frrouting/frr:containerlab-10.7.1`), VyOS
  (`ghcr.io/gold-bull/vyos-stream:latest`, whose id and digest a run records) and RouterOS 7.23.8
  (`evilfreelancer/docker-routeros@sha256:f8a8...`, one node with no data link), next to OpenSSH hosts. The classes of
  the `Live/` folder of `NetTiller.Integration.Standalone.Tests` drive the client; the classes of the `ContainerLab/`
  folder of `NetTiller.Integration.Workflow.Tests` run the workflows. Every such class carries
  `Category=ContainerLab` and one `Lab` trait; they skip, with a reason, where no engine answers or the VyOS image
  cannot be pulled (the VyOS and RouterOS images), and fail where an engine answers but a lab cannot be started
  (development-process.md, `docs/dev/development-process.md`,
  containerlab/integration-tier.md (`docs/dev/containerlab/integration-tier.md`)).
- **Captured live, replayed.** The text of a real node (`VyosCaptures` from VyOS 2026.03, `NokiaSrlCaptures` from SR
  Linux 26.7.2, `FrrVtyshCaptures` from FRRouting 10.7.1, `MikroTikCaptures` from RouterOS 7.23.8) was captured over SSH
  and is committed with its provenance. Scripted tests replay it on scripted transports. RouterOS is also run live in
  the ContainerLab tiers (`MikroTikLiveTests`, and `MikroTikContainerLabTests` in the workflow and Durable Task
  projects), for the rows those classes list.
- **Scripted only.** Prompts, pagers, questions and rejection texts come from vendor documentation or from recorded
  transcripts, replayed by a scripted transport (an in-process SSH or Telnet server on the loopback interface, or a
  fake transport). No device or image of the platform was available. A real device can differ. Where a row below
  names something as recorded on a release, that item alone comes from a device.
- **Fakes only.** In-process doubles and fake clocks. The behaviour is proven in the library, not on a wire.

| Area | Evidence | What is not verified |
|---|---|---|
| `linux` over SSH | Live, committed (OpenSSH container) | Other SSH servers and builds (Dropbear, vendor SSH servers). Other userlands than the test image (bash with GNU coreutils, dash, other BusyBox builds) run on scripted devices only. fish is reasoned, not run; csh and tcsh are unsupported |
| `vyos`, `nokia_srl`, `frr` | Live, committed (ContainerLab): sessions, rejected lines, commits with a comment, the refused trial commit, lines discarded when the session leaves configuration mode, cancellation, and detection without a hint run against one node of each image; the workflow classes add pushes with verification and rollback, save, backups and the Port/Down matrix. Captured live, replayed: `VyosCaptures`, `NokiaSrlCaptures`, `FrrVtyshCaptures` | VyOS releases other than the image of the run (`:latest` moves). The leave of configuration mode after a device ignored `exit` runs on a fake clock only. SR Linux: a router that is full of configuration candidates, and the clearing of abandoned ones (scripted only) |
| `cisco_ios`, `cisco_xe`, `cisco_ioswlc` | Scripted only (no IOS device or image) | Prompts and rejection texts; the initial configuration dialog (its wording and the answers `no` and Enter); a further question before the first prompt (it ends in the read timeout); the save question; prompt variants (host names with spaces or a trailing dot, a wrapped prompt, a banner that ends in `#` or `>`, `(config-line)#`). AireOS controllers have no driver. The opt-in Gated test for Cisco IOL (`CiscoIosLiveTests`) has not run against a real image (section 13.6 of `docs/dev/nettiller/integration-tiers.md`) |
| `cisco_nxos`, `arista_eos` | Scripted only in the tests; the `Invalid input` and `Incomplete` rejection texts of EOS were recorded on 4.37.0F. Recorded on a virtual NX-OS 7.3(0)D1(1) over a console server, not replayed: the prompts with a long host name, the `Invalid command` and `Incomplete command` rejections, an `Error:` line that refuses an interface, line ends of `CR CR LF CR` and `CR LF CR`, and a save that ends in `Copy complete.` | NX-OS over SSH or Telnet, on hardware and on other releases; the text of a failed save (a save is judged by its error text alone); the NX-OS basic configuration dialog (one row, answered `no`); whether an EOS release accepts paging and width as ordinary steps, the prompts of a pending configuration session and `commit` or `abort` of such a session. The opt-in Gated test for Arista cEOS (`AristaEosLiveTests`) has not run against a real image (section 13.6 of `docs/dev/nettiller/integration-tiers.md`) |
| `cisco_xr`, `cisco_asa` | Scripted only; recorded on IOS XR 25.3.1: a long host name whole in the prompt, the reply of a commit that confirms a trial commit, and what `?` does in a commit comment | The commit dialog of a release (the three questions, the line with the time that marks success, the reply of an empty commit, the text of a failed commit, `commit confirmed` apart from the confirming reply); whether every release accepts the width and paging commands in exec mode; the ASA preparation (the empty line after the first prompt, the `login` exchange, the width from configuration mode, `terminal pager 0`), its `ERROR:` texts, the text of a successful `write mem`, the prompts of several contexts and `changeto` |
| `juniper_junos`, `paloalto_panos` | Junos: scripted only. PAN-OS: output recorded from a PAN-OS 12.1.4 virtual firewall, replayed; not run against a device | The timer text of `commit confirmed` and its unit; the Junos exit question and its answer; the PAN-OS commit job (the read to the prompt, the 120 s wait, the result marker); `show \| compare` and `rollback 0` (Junos) and `run show config diff` and `revert config` (PAN-OS) behind `DiscardCandidateOnError`; the context lines; the shell login detection; every rejection text. `configure private` and `configure exclusive` are not modeled |
| `huawei`, `huawei_vrpv8` (experimental) | Scripted only in the tests. Recorded on a virtual CE12800 V200R005C10 and NE40E V800R011C00 over a console server, not replayed: the view marks `[~name]` and `[*name]`, the `Error:` lines of rejected commands, the save question and the text of a successful save, the question of `return` with uncommitted lines and, on the CE12800 only, `commit description` | VRP 5; SSH and Telnet, hardware and other releases; the `HRP_M` and `HRP_S` prefixes; the 5-minute wait of a save. No login question is answered. VRPv8: the user-view prompt as the success marker of the driver, the `Error:` line and the question of `return` as the marks of a refused commit, and the reading that the candidate is private to the session. All of it stays experimental until the [lab capture](07b-platform-notes-and-experimental-drivers.md#74-experimental-drivers) is done |
| `mikrotik_routeros` | Live, committed (ContainerLab, `MikroTikLiveTests` and, for the workflows and the orchestrations, `MikroTikContainerLabTests`, RouterOS 7.23.8 Cloud Hosted Router, one node with no data link): the workflows and orchestrations (probe, commands, one-line push, rejected line, export hash and the Port/Down flow on interfaces the tests create); sessions with the sized login name, the version, the identity and its prompt, the export and its volatile header, `where` listings, the `R` and `X` flags of a bridge and of a VLAN, rejected commands in both shapes, the lines after a rejected line, cancellation, the question of a missing argument and the classification of thirty replies by the templates of the MikroTik package. Captured live, replayed: `MikroTikCaptures` (2026-10-31) through `MikroTikScript`, a scripted SSH server for the login name, and the Port/Down simulated matrix | RouterOS 6 and every release other than 7.23.8 (the rejection texts, the prompt and the pager are those of that release; the error list is that of the captures and may be incomplete). The licence question and the forced password change of a fresh image (the driver answers neither). Safe Mode: the prompt is recognized, but the driver never enters or leaves it. Keys other than `q` at the pager, paging of commands other than the captured `/ip route print detail`, and the complete `/export verbose`. The detection listing at the login without options that a detection session uses. An abbreviated or menu-relative `/system identity set`, which the context-switch pattern does not recognize |
| `fortinet` | Scripted only (no FortiGate image) | The banner line (`(Press 'a' to accept):`) and its answer; the replies that show virtual domains, the FortiOS release and the console output mode (the `set output` row is recorded for 7.2, 7.6 and 8.0 only, not for 6); the semantics of `abort` and of the `end` cascade; the prompt of every block shape; the bound of four aborts; the rejection markers; the text of the two confirmation questions and what the interrupt sequence does at them |
| `generic`, `generic_termserver`, `terminal_server` | Scripted only; `generic` over Telnet also runs live against a raw BusyBox `telnetd` | Real console behaviour: login banners, menus and escape sequences. The platform sends the first Enter and nothing else |
| Telnet transport and logins | Live, committed (BusyBox `telnetd` behind a pseudo-terminal with a real login): `cisco_ios` and `generic` over Telnet, the negotiation, the login, commands, a cancellation in the middle of the login, a dropped connection. The codec is also checked against an independent reference parser and by seeded property and fuzz tests | Every vendor login dialog (IOS, NX-OS, EOS, Junos, PAN-OS, Huawei); the answer to the NX-OS setup dialog; the Junos prompt pattern that also accepts `%` and `$`; a vendor Telnet server |
| SSH against network devices | Live, committed: OpenSSH 10.3 on the Docker tier; the SSH servers of SR Linux, FRRouting and VyOS on the ContainerLab tier. Scripted: an in-process SSH server on loopback | The SSH servers of other network operating systems: the order of the channel close, the replies to keep-alive probes, exec channels, a device that allows one channel per connection (the file-transfer model of the IOS family assumes it), the algorithm set against a real device |
| Jump host | Live, committed (an OpenSSH bastion, strict pins on both hops, SCP through it) | A bastion other than OpenSSH; a bastion in front of a network device |
| Device type detection | The `linux` signature runs live (OpenSSH container, hinted and unhinted); the `vyos`, `frr` and `nokia_srl` signatures run live against a node without a hint (ContainerLab). The `mikrotik_routeros` signature is scripted with captured replies. The other signatures are scripted, with replies written from documented formats | A banner, a localized reply or a paged `show version` of a real device; the Huawei VRP v5 and v8 split; unhinted detection of a device that pages its output |
| Configuration retrieval, normalization, redaction | Live, committed: a `RunningConfigCommand` on the OpenSSH container; `Config/Backup` on VyOS, FRRouting and SR Linux nodes (a hash that is stable until the node changes; on VyOS the redaction of a backup). Scripted: every other platform. The redaction rules run over a corpus of 17 samples, made up except the captured VyOS ones | Retrieval commands, rejection rules and timeouts of every other platform. Six volatile-line patterns have no captured output or vendor document behind them (the uptime comment of the core, the EOS `! Time:` line, the two FortiOS lines, the VRP timestamp line and the ASA `: Written by` line). The forms the redaction rules do not mask are listed in [section 5](05-configuration-utilities.md#5-configuration-utilities) |
| Structured parsing | The conformance suite of the vendor templates: 112 curated fixtures over 12 platforms always run; the 1,168 fixtures of the platforms that have templates (of the 1,894 of the collection) run against a checkout of the collection at the tag of the templates (`v9.3.0`) ([section 4.4](04b-parsing-templates.md#44-parsing-structured-output)). One live row parses `ip address show` from the OpenSSH container | The output of a live network device. A parser that blocks without observing its cancellation token (the time bound of the chain cannot interrupt it) |
| File transfer | Live, committed for `linux` (OpenSSH container): upload with verification, skip, download, refusal without `Overwrite`, permissions of a replaced file, long directories, awkward names, strict pins, jump host. Scripted for the IOS family | The IOS command set (`dir`, `verify /md5`, `delete /force`, `ip scp server enable`), the second connection of a single-channel device and the in-place replace of IOS. The abort and cleanup after a cancellation or a time limit (scripted, where the session survives; the abort is read from the source). What a real device sends when it rejects the exec request (the silent case is bounded by `FileTransferStartTimeout`). Telnet is refused, never run. Windows local paths |
| Session pool, connect retry, leases | Fakes and scripted transports, fake clocks; the OpenSSH container for a transcript row and for leases | A pooled session on a real network device; a VTY idle timeout against `SessionPoolIdleTimeout`; the PostgreSQL lease store against a server that fails over or sits behind a network that drops packets (the store is tested against one PostgreSQL container, and the coordinator over a store against fake and real clocks); a container disposed while a lease is held (documented, not tested) |
| Governance packages and the guards of `NetTiller.Resilience` | Scripted devices, fake clocks and contract suites. Live: every entry of the `linux` deny list is refused against the OpenSSH container, every entry of the `vyos` and `nokia_srl` lists in ContainerLab rows, and the lockout refusal has a row in the authentication matrix of the Docker tier | The other 11 library deny lists are marked `Unverified` (`mikrotik_routeros` among them: a RouterOS lab exists, but no test checks its list there) ([section 4.17](04h-governance-packages.md#417-dangerous-command-lists)). The lockout guard, the circuit breaker and the token bucket keep their state in memory, per process, and run on fake clocks ([section 4.20](04h-governance-packages.md#420-the-connection-guards-of-nettillerresilience)) |
| Telemetry, logging, transcripts, health (`NetTiller.Health`) | Fakes: in-process listeners, a recording logger, fake clocks | The owner-only file mode of a transcript is set and checked on Linux; on Windows the directory ACL applies and is not tested. The OpenTelemetry samples of [section 10](10a-instruments-and-logging.md#10-telemetry-and-logging) are not compiled |
| RESTCONF (`NetTiller.Protocol.RestConf`) | Fakes: a stand-in HTTPS server on the loopback address that serves the paths of the tests, in-memory exchanges, scripted failures and replayed recordings, with the TLS, trust, pin, authentication and redirect rules run against real handshakes | A real device: no YANG library of one was available, so the table of device types is empty. The certificate mode on Windows, other servers' error bodies and statuses, and event streams ([section 19.12](19-restconf.md#1912-limits)) |
| NETCONF (`NetTiller.Protocol.NetConf`) | Fakes: a stand-in server written from the specifications, in memory and behind a TLS listener on the loopback address, with scripted failures and replayed recordings. Live, committed (Docker, run on demand): a Netopeer2 2.2.35 server, for the pinned TLS connection, capabilities, a subtree read, a confirmed commit of one leaf and its revert when it is not confirmed | A network device: none has been run, so the table of device types is empty and no deviation is documented. Behaviour on Windows, the key file of a PEM certificate included ([section 22.14](22b-netconf-governance-and-operations.md#2214-limits)) |
| Native AOT | The smoke host (19 steps, device sessions over scripted Telnet devices on loopback, a RESTCONF client over an in-memory device and a NETCONF client over a pair of pipes), published native by the CI native-AOT jobs | The SSH carrier against a real server under AOT (the host stops at the start of the handshake), file transfer beyond compilation and analysis (the host checks the refusals), Windows, macOS and arm64, the template and testing packages, and reading a port-state profile |
| Workflow layer | Hermetic: replay harnesses with fakes and scripted devices. Live: `NetTiller.Integration.Workflow.Tests` runs the workflows over the workflow engine and its PostgreSQL store against OpenSSH containers (Docker tier) and containerlab nodes (ContainerLab tier: Linux, FRRouting, SR Linux, VyOS, RouterOS and the mixed lab) | A real device of any other vendor through the steps |

The Durable Task layer has its own tiers; they are listed in [the DTFx guide](../dtfx/index.md).

A reader who needs more than this table can run the Docker tier against an SSH host of their own: setting
`NETTILLER_IT_HOST` and the variables that go with it names a bring-your-own host
(section 13.5 of `docs/dev/nettiller/testing.md`). Only read-only rows run against it unless
`NETTILLER_IT_ALLOW_WRITES=1` is set.

### 15.2 Transport, sessions and leases

- 🔒 **Telnet is cleartext and minimal.** It is off per credential domain until `TelnetOptions.Allow` is set. It has no
  host-key pinning, no jump host, no file transfer and no key-based login, and the codec refuses every Telnet option,
  so the terminal type and size are never negotiated: the setup commands of the platform turn paging off instead. The
  transport ends every line it writes with CR LF (a line feed that is not preceded by a carriage return is sent as CR LF,
  an embedded one and one in a raw `DeviceSession.WriteAsync` included), and the core writes the Enter sequence of the
  platform (or the one a host or domain set, [Enter sequence](03-options.md#enter-sequence)) whatever the transport is. A bare carriage
  return, which an Enter sequence of `CR` writes, is sent as it is and has not been tested over Telnet. The XON and XOFF bytes of the device are taken out of the text (prompts, echo matching, configuration comparison and
  transcripts never see them) and honoured as flow control for what the client writes: after an XOFF the writes wait
  for an XON, for at most 5 seconds (fixed, not configurable), after which they go on and a Debug line (1206) says
  so; a held write ends with its cancellation token or when the connection closes, a write that is already being sent
  is not interrupted, and the replies to the negotiation are never held. No option is negotiated, so the remote flow-control option of RFC 1372 is
  not used and the bytes are honoured whenever the device sends them. This is tested against a scripted Telnet server
  on a loopback socket only; no real device that sends XOFF was available. No serial transport ships; a package or the
  host supplies another transport and selects it with `UseCustomProtocol`
  ([section 9](09-security-model.md#9-security-model)).
- **The device limit is per service provider, unless a store is shared.** `MaxConcurrentSessionsPerDevice` is counted by the in-process lease
  coordinator, which belongs to one service provider and is shared by its credential domains. Two workers, or two
  hosts, that reach one device are not coordinated, and the device sees the sum of their sessions. The `Ttl` and
  `FailurePolicy` of a lease request have no effect there, and its leases cannot be lost. Split the device's lines
  between the workers in the option, or keep the leases in a store that the workers share: `UseLeaseStore` puts a
  coordinator over an `IDeviceLeaseStore` in place of the in-process one, with the time-to-live, the heartbeat, the failure
  policy and the lost lease ([section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)).
  Two stores ship. `InMemoryLeaseStore` (`UseInMemoryLeaseStore`) is local to its instance: two service providers of one
  process that share it limit the sessions together, two processes cannot. `PostgreSqlLeaseStore`
  (`UsePostgreSqlLeaseStore`, package `NetTiller.Leasing.PostgreSQL`) limits the sessions per device key across the
  workers that share its database, on the clock of that database.
- ⚠️ **A shared store has limits of its own.** While it is down, a call that changes a device is refused with a
  `DeviceLeaseStoreException`, and only the calls that read go on under the limit of the process. A worker that crashes
  keeps its slots until the time-to-live of its leases ends. The first request for a device fixes its capacity while
  sessions hold or wait for it.
- **The pool and the connect retry are narrow on purpose.** The pool is off by default, lives in one process, serves
  only `SendCommandAsync`, `SendCommandsAsync` and `SendConfigAsync`, and hands one shell to every caller with the
  same device and credentials, so a command that changes the shell leaks into the next call. With a limit of one slot
  and two credential sets that alternate it never hits. `NetTiller.Core` makes one connect attempt for each call; a
  repeat needs a policy, such as the one of `NetTiller.Resilience` (`UseConnectRetryPolicy`). A retry repeats the connect
  step of a call and nothing else: a command, a configuration line or a transfer that fails is never repeated
  ([section 4.7](04e-sessions-leases-and-filters.md#47-connect-retry-and-the-session-pool)).
- **A close that takes too long is abandoned.** The teardown is waited for at most
  `NetTillerOptions.SessionCloseTimeout` (10 s). It is then abandoned: one Warning (event 1000), the counter
  `nettiller.session.dispose.abandoned`, the slot is released, and the connection is dropped without a farewell. Keep an idle timeout on the lines of the device
  (`exec-timeout` on Cisco-like devices, `ClientAliveInterval` on OpenSSH), restart a worker whose counter climbs, and
  raise `SessionCloseTimeout` for a device that is slow to log out ([section 10.3](10a-instruments-and-logging.md#103-logging),
  [section 10.6](10c-health-and-audit.md#106-health-checks)).
- **An interrupted operation ends without a logout.** A cancelled or failed operation leaves the state of the shell
  unknown, so the session closes the connection instead of writing the logout (the device slot is released as always).
  The device log shows a dropped connection. FortiOS is the exception: its cleanup restores the console output mode,
  so it still runs, bounded by `SessionCloseTimeout`. A cancellation does not stop the device: a command that was
  running keeps running, and a commit that was in flight can complete although the caller sees
  `OperationCanceledException` (seen on SR Linux). Read the device back after a cancelled commit
  ([section 4.1](04a-client-and-sessions.md#41-client-api-versus-session-api), [section 8.3](08-commit-model-safety.md#83-commitoutcomeunknown)).
- **Sessions pay fixed quiet windows.** A session waits one 200 ms window after each write of its setup that the next
  write needs and after its last read, and entering or leaving configuration mode costs two or three windows. The
  prompt for the password that answers the user name in a login dialog and the commands of the ASA preparation pay
  none, and the close pays none when the session knows the base mode. A device that stays silent after its prompt
  costs the whole window. The windows are data of the platform descriptor (`TimingSpec.SetupSettle`,
  `TimingSpec.ModeCheckSettle`), not an option of `NetTillerOptions`; use the pool or a leased session to amortize
  them ([section 7.1](07b-platform-notes-and-experimental-drivers.md#71-platform-notes-and-quirks)).
- **A command's output is collected whole.** The read ends when the prompt or the reply end pattern is found, and the
  text is held in memory until then, up to `MaxBufferedOutputLength` (16 Mi characters). Nothing is streamed. A
  command that prints more fails with `DeviceOutputLimitExceededException`: raise the limit for that command or narrow
  it ([section 4.2](04a-client-and-sessions.md#42-command-options-and-results)).
- **The end of a reply is a prompt line of its own.** A command read to the prompt
  (not `ReadUntilQuiet`, no `ReplyEndPattern`) runs into its read timeout when a Linux shell leaves the directory the
  session goes by: the login directory while the shell is in it or below it, otherwise the directory the shell is in.
  So `cd /tmp` from the home directory and `cd ..` from `/var/log` time out, and `cd src` does not. Name the end of such
  a command with `ReplyEndPattern`.
- **Some redrawn lines are not seen through.** A device that scrolls a long command sideways, leaving characters out,
  does not give the echo of the command, so the call times out on the echo. A device that repaints the prompt with a
  bare carriage return, in an arrival that ends right after that prompt, can end the reply there, before its output.
- **Options are read once.** A client reads the `NetTillerOptions` of its credential domain when it is first resolved,
  so a configuration reload does not change a client that exists ([section 1.2](01-standalone-use.md#12-keyed-credential-domains)).
- **An expired password on an sshd without PAM ends the open at once.** The server accepts the password login and
  runs `passwd` in place of the shell, which asks for the old password. The open reads its first output with the
  questions of such a program in sight (`Current password:`, `New password:`, `Changing password for ...` followed by a
  question, an expiry statement followed by a question, and the forced change of MikroTik RouterOS, which ends in
  `new password>`) and fails with `DeviceAuthenticationException` as soon as the
  output ends in one: `AuthenticationFailed`, not retriable, a fixed message that carries no device text (the text stays
  in the session transcript). The only write is the Enter key that every open writes before it reads; nothing is typed
  into `passwd`, and the secret is never sent. A banner that talks about a password change and is followed by the
  prompt does not fail the open, and the same words after the first prompt are plain output. Telnet has its own login
  dialog and is not scanned. A server that asks for the new password through keyboard-interactive (PAM) ends the login
  with `DeviceAuthenticationException` too, because only the first prompt is answered
  ([section 9](09-security-model.md#9-security-model)). The workflow steps report `[NT:AuthFailed]`
  ([section 11](11a-registration-and-step-catalogue.md#11-workflow-steps)), so a poll such as `Device/WaitUntilReachable` stops at the first attempt.
- **A recording replays less than the live session** ([section 13.11](13-testing-your-app.md#1311-recording-and-replaying-a-session)). The
  `replay` protocol logs in at the transport, so a session over it runs no login dialog: a recording of an in-band login
  (the user name and password writes of Telnet) fails with a mismatch at the first write in the `Strict` and `Tolerant`
  modes. A recorded SSH domain has no SCP or exec channel, although the descriptor of SSH still advertises a file
  channel, so it transfers no file.
- ⚠️ **A stream is governed as one operation** ([event streams](04e-sessions-leases-and-filters.md#endpoint-leases)).
  Policy, approval and audit see its open and its end. Single events are not policy-checked, redacted or audited.
- ⚠️ **A source that ignores its cancellation token has no time limit.** It holds the disposal of its stream and of the
  lease until it stops.
- ℹ️ **Streams of one lease share one pool slot.** The capacity of a pool group limits leases, not streams. A buffer holds
  at most 65536 events.

### 15.3 Drivers and platforms

- **Most rejection patterns come from transcripts.** Only `vyos`, `nokia_srl`, `frr` and `mikrotik_routeros` carry
  `Capture` patterns (NX-OS has one too, for its `Error:` line). The other platforms use `Transcript` patterns (the IOS family, NX-OS and EOS add one
  `Documentation` pattern for a failed save), and `linux`, `generic`, `generic_termserver` and `terminal_server`
  declare none, so a rejected line is found only through `ConfigOptions.ErrorPattern`. A send with lines that passes
  none is refused as `DeviceUnsupportedException` (`[NT:Unsupported]` in the steps) before anything is written, because a
  rejected line would read as accepted; the workflow steps and workflows inherit this. Pass a pattern of your own, or
  opt out explicitly ([section 7.3](07b-platform-notes-and-experimental-drivers.md#73-linux-sudo-and-runningconfigcommand) shows both)
  ([section 7](07a-driver-catalogue.md#7-driver-catalogue), [section 7.3](07b-platform-notes-and-experimental-drivers.md#73-linux-sudo-and-runningconfigcommand)).
- **A failed send can leave a partial candidate on Junos and PAN-OS.** The automatic discard covers a committing
  send on a candidate that was clean, also when the request has rollback commands: a push that fails before a commit
  of it is known to have succeeded never sends or commits the inverse lines. A staged send, a candidate that already
  held changes, a read timeout or a lost connection leave the lines pending until any later commit by anyone activates
  them; the result then says `Rollback = Unknown` and asks you to read and discard the candidate. The commands that read
  and discard the candidate, and this whole behavior, are verified by scripted tests only, not against a device. A
  rollback commit after a successful commit activates whatever else is pending
  ([section 8.5](08-commit-model-safety.md#85-automatic-rollback-on-junos-and-pan-os)).
- **NX-OS asks a question the driver does not answer.** A virtual NX-OS 7.3(0)D1(1), erased, asked
  `Abort Auto Provisioning and continue with normal setup ?(yes/no)[n]:`.
- **Vendor commit options are not public.** IOS XR labels and `commit replace`, Junos `and-quit` and the PAN-OS forced
  and partial commits exist in internal records of their packages. A caller gets a comment, a timeout, a trial commit
  and a check through `CommitRequest` ([section 7.1](07b-platform-notes-and-experimental-drivers.md#71-platform-notes-and-quirks)).
- **Some replies are judged by the absence of an error.** The save of the IOS family, ASA, NX-OS, EOS and Huawei has
  no success marker and is judged by its error text alone. On IOS XR the reply of a commit with nothing to commit, and
  the syslog line some releases print after a commit, read as failures until a capture shows otherwise.
- **An EOS configuration session is never committed for you.** The default exit leaves it pending and the send still
  returns normally; put `commit` or `abort` last ([section 7.1](07b-platform-notes-and-experimental-drivers.md#71-platform-notes-and-quirks)).
- **Fortinet has no configuration mode, commit or save,** and the driver selects no virtual domain: it enters
  `config global` only to change the console output mode. A configuration send writes its lines as ordinary commands.
- **RouterOS 7 is covered from captures and one live node.** `mikrotik_routeros` was written from sessions captured on
  RouterOS 7.23.8, and the live tier runs it against one such router with no data link (so no link-down, no carrier, no
  second node); the workflow and Durable Task lab tiers run the Port/Down flow and a push on it. Detection is not run
  live; the templated commands are, in the classification of [section 4.4](04b-parsing-templates.md#44-parsing-structured-output). RouterOS 6
  was not captured and is not claimed to work (the detection signature asks for a `7.` version); the rejection texts are
  those of the captured release and the list may be incomplete. The platform has no configuration mode, commit or save:
  a send that fails part-way leaves the lines before the rejected one on the device. The driver answers only the two
  stops its description names, the question of a missing argument and the pager; any other question a command asks, the
  licence question of the first interactive login of a fresh image and Safe Mode are not handled, and the forced
  password change is not answered (the open fails as for an expired password). The context switch of `/system identity set` is recognized in its absolute form
  only. A caller that names `ReplyEndPattern` is not protected from either stop
  ([section 4.2](04a-client-and-sessions.md#42-command-options-and-results)).
- **Platforms that have no driver.** `NetTiller.Core` holds the generic platform and `endpoint_only` only, and the vendor
  packages add 15 more ([section 7](07a-driver-catalogue.md#7-driver-catalogue)); a host that calls `AddNetTiller()` and no driver verb reaches no vendor
  platform. AireOS, SmartAX, ScreenOS, the `hp_procurve` and `dell_force10` families and every other platform need a
  descriptor and a driver of their own ([section 14](14-adding-a-platform.md#14-adding-a-driver)).
- **A refused add verb is not undone as a whole.** The add verb of a vendor package puts its command set and
  configuration rules in force even when the driver itself is refused because another owner holds one of its keys.
- **A commit that is running when the session drops** is aborted on VyOS when it is inside a pre-commit hook and lands
  when it is inside a post-commit hook, so "it may still complete" holds only once the change has been applied
  ([section 7.1](07b-platform-notes-and-experimental-drivers.md#71-platform-notes-and-quirks)).

### 15.4 Configuration, parsing and detection

- **The normalizer does not cover every volatile line.** With their drivers added, `linux`, `vyos` and
  `paloalto_panos` get only the pattern every platform gets, so a timestamp or counter those platforms embed in a
  configuration changes the hash. `huawei_vrpv8`, `nokia_srl`, `frr`, `generic` and an unknown device type get the rules
  of every family in force, and a vendor's own rules are in force only while its package's add verb was called
  ([section 5](05-configuration-utilities.md#5-configuration-utilities)). A line that no rule knows is added with `AddVolatileLineRule`, and the hash
  of `GetConfigAsync` and of the `Config/Get` step then leaves it out. The rule is shared by every credential domain,
  its pattern has at most 1024 characters and must run on the linear-time engine, and adding it changes the stored
  hashes of its device type once. A `ConfigNormalizer` that the host registered replaces the one the container makes,
  and the rules of packages then have no effect on the hash. To hash outside the client, read the raw text with
  `DeviceSession.GetConfigAsync` inside `ExecuteAsync` and pass it to `ConfigHash.ComputeNormalized` with the device type
  and the `ConfigNormalizer` that `AddNetTiller` registers: both arguments are required, and a `new ConfigNormalizer()`
  knows no rule of a package.
- **Redaction masks what its rules know.** Forms outside the built-in rules, such as a bare mid-line `key <clear>` or a
  platform the rules do not know, are not masked; add `NetTillerOptions.SecretLinePatterns` (one domain) or
  `AddSecretLineRule` (every domain). A text that does not settle after four passes yields no snapshot, and an over-long
  line that may hold a secret is masked whole. The hash covers the unredacted text, so a plain hash of a configuration
  with a weak secret lets someone who holds it confirm a guess; use the keyed hash
  ([section 4.3](04a-client-and-sessions.md#43-configuration-snapshots)).
- **Redaction rules can only be added.** No verb removes a built-in redaction rule, and an added rule can only mask.
  The redactor does not catch the exception of a stateful scan of a package: for a snapshot it escapes and no text is
  returned, while redacted command output masks every line instead and does not throw
  ([section 5](05-configuration-utilities.md#5-configuration-utilities)).
- **Only snapshots are redacted by default.** `DeviceSession.GetConfigAsync` and any command that prints a configuration
  return the device text as it is unless `NetTillerOptions.RedactCommandOutput` is on
  ([section 9](09-security-model.md#9-security-model)).
- **The templates cover some platforms only.** The vendor packages embed the templates of their own platforms; a driver
  that a host registers for another platform of the upstream collection (`hp_procurve`, `hp_comware`, `dell_force10`,
  `brocade_fastiron`, `extreme_exos` and others) has no template (`TemplateNotFound`) until the host adds its own
  ([section 4.4](04b-parsing-templates.md#44-parsing-structured-output)). `Frr`, `Nokia` and `NetTiller.Core` ship none, so `frr`, `nokia_srl`
  and the generic keys have no catalog entries, and `vyos` has three: `ParseOutput` returns the raw output with
  `ParseError` set for most commands of those platforms unless a template directory or a pack adds them.
  `mikrotik_routeros` has 47 entries, but they were written for RouterOS 6 to 7.12 and read two of the commands captured
  from RouterOS 7.23.8. `cisco_xe`, `cisco_ioswlc` and `huawei_vrpv8` have none of their own and use those of
  `cisco_ios` and `huawei_vrp`, with the gaps that [section 4.4](04b-parsing-templates.md#44-parsing-structured-output) lists (VRPv8
  `display interface` and `display interface brief` fail). A rule whose pattern uses a construct the linear-time engine
  cannot run has no screen and runs on the backtracking engine only, and a match that exceeds `MatchTimeout` fails the
  extraction with `TX1005` and the parse with `Failed`.
- **Detection knows the registered platforms only.** `AddNetTiller()` alone detects nothing; with every vendor driver it
  knows 15 platforms. A vendor without a signature gives an empty result, an IOS XE device is `cisco_ios`, `generic` is
  never returned, and two platforms with the same accuracy are a tie. A run costs one read per distinct probe command,
  bounded by `TotalTimeout` (60 s). A paging device needs a hint, because nothing is sent for an unhinted device
  ([section 4.5](04d-structured-chain-and-detection.md#45-device-type-detection)).
- **A router that needs a carriage return is not detected on its own.** A detection session is generic and starts with the
  Enter sequence of the host, then of the domain for the hint, then of the hinted driver, and otherwise a line feed. With no
  hint and no setting, a router that ignores a line feed (`mikrotik_routeros` on a RouterOS 7.17 image seen in a hosted
  lab) draws no prompt and the detection finds nothing. NetTiller does not probe again with another sequence, which would
  cost a read timeout and send a stray Enter to every other device: name the device type, or set the Enter sequence
  ([Enter sequence](03-options.md#enter-sequence)).
- **A configuration line is inspected by the engine for control characters only.** What a line means to the device is
  not checked; a rule on its text is the work of a write gate or a command policy
  ([section 15.7](#157-extension-seams-and-absent-features)). A multi-line banner is sent one element per line, and a
  banner whose delimiter is a raw ETX character cannot be sent through NetTiller (use a printable delimiter, or
  `DeviceSession.WriteAsync` for raw keystrokes) ([section 4.2](04a-client-and-sessions.md#42-command-options-and-results)).
- **Compliance reads redacted text.** A rule cannot test the value of a secret, and no rule of the baseline pack has
  been checked on a real device ([section 22](21-archive-and-compliance.md#22-compliance-and-fleet-scans)). On Durable
  Task, a fleet scan does not finish when a credential domain of the inventory has no registered worker.

### 15.5 File transfer

- **Two platforms, one protocol.** `linux` and `cisco_ios` are the only file-transfer command sets that ship, each with
  the add verb of its vendor package (`cisco_ioswlc` and `cisco_xe` share the one of `cisco_ios`); `AddNetTiller()` alone
  registers none. Every other device type fails with `DeviceUnsupportedException` until a host registers a
  `FileTransferCommandSet` for its platform ([section 6](06-file-transfer.md#6-file-transfer)). SCP moves one regular file per request:
  there is no directory transfer, no SFTP and no TFTP. `Content` is held in memory; send a large file from `LocalPath`.
- **IOS uploads are not staged.** The file goes straight to its name. A failed upload to a new name deletes the
  partial file (best effort). A failed upload to an existing name can leave a truncated file, which the exception says
  (`...the file at the destination may be incomplete or replaced.`), and the next upload
  without `Overwrite` is refused because the destination exists, until the file is deleted ([section 6](06-file-transfer.md#6-file-transfer)).
- **A cancelled transfer can leave a leftover on the device.** After a cancellation or a time limit that interrupts a
  device command the session aborts its connection, so the cleanup finds no connection. On `linux` the leftover is a
  private staging directory next to the destination (the destination is untouched); an interruption during the move
  can still let the device complete it, so the destination may hold the new content although the caller was told the
  transfer was cancelled.
- **Only the first byte is bounded separately.** `FileTransferStartTimeout` (30 s) bounds the wait for the first
  answer. A device that then stalls is bounded by `FileTransferTimeout` (30 min) alone, and a replacement provider is
  held to `FileTransferTimeout` only. A caller that bounds a transfer from outside must allow the connect time,
  `FileTransferTimeout`, `SessionCloseTimeout` and the 30 s cleanup.
- **The IOS family holds two slots.** Its transfer opens a second connection without a shell. With
  `MaxConcurrentSessionsPerDevice` of one it runs on the one slot and the device sees two connections; the device must
  accept both ([section 6](06-file-transfer.md#6-file-transfer)).
- **The path guard checks, then uses.** `LocalPathGuard` cannot stop another process from swapping a directory for a
  link between the check and the open, and it does not detect hard links. Keep `FileTransferRoot` on a directory that
  only trusted principals can write.
- **No transfer volume metric.** A transfer is a `nettiller.file.transfer` span and a `nettiller.command.*` run; no
  instrument counts bytes or reports the throughput ([section 10.1](10a-instruments-and-logging.md#101-core-instruments)).

### 15.6 Telemetry, transcripts and health

- **Everything is per service provider.** The health counters, the pool and the lease coordinator belong to the
  provider that built them and are not shared, so a second process has its own, and the `nettiller-leases` check sees
  only its own provider. No metric is tagged by device or by credential domain: the tag allow-list is `device.type`
  and `outcome` (and `operation` on the instruments of the workflow steps)
  ([section 10.1](10a-instruments-and-logging.md#101-core-instruments)).
- **The health snapshot does not count streams.** `ProtocolHealth.ActiveStreams` is always zero; use the metric
  `nettiller.stream.active`.
- **A transcript that cannot be kept fails the session.** A transcript is a record, so a session does not go on
  without one: an unusable directory fails every call of the domain until it is fixed or `SessionLogDirectory` is
  unset (Warning 9100 names the step). A lone sink that a package registers (`AddTranscriptSink`) has the same effect; in a
  composite of several sinks a failing one is left out and the call goes on, so a dead `SessionLogDirectory` next to a
  package sink fails nothing and only Warning 9100 reports it. The file sink of the DI client has fixed limits (4 files of
  4 MiB per session). The DI client does not record the writes of its commands.
  NetTiller never cleans the directory ([section 10.5](10b-tracing-and-transcripts.md#105-session-transcripts)).
- **A host name reaches some logs.** `NetTiller.Core` keeps hosts out of Information and above (except event 1000), but
  the SSH, Telnet and RESTCONF packages and the workflow step layer name the endpoint in their Warnings. A standalone consumer
  sees nothing above Debug for a failed operation unless it logs the exception it catches
  ([section 10.3](10a-instruments-and-logging.md#103-logging)).
- **The health checks are a package, and the host registers them.** The checks are in `NetTiller.Health`, which
  references the health check abstractions only, so its `AddHealthChecks` verb adds no check to a `HealthCheckService`;
  the host adds the registrations. The stall condition of the liveness check is narrow: callers must wait for a slot for
  `GateStallAfter` (1 h) while no slot is granted or released anywhere. With the default `SessionAcquireTimeout` of 30 s
  waiters give up, and the clock restarts whenever a caller begins to wait while nobody waits, so a holder that never
  lets go mostly shows as busy rejections in the readiness check `nettiller-leases`
  ([section 10.6](10c-health-and-audit.md#106-health-checks)).

### 15.7 Extension seams and absent features

Every seam in the table of [section 2](02a-layering-and-feature-model.md#the-feature-model) is public and reached through a verb on the builder, for a
first-party package and a third-party one alike. `NetTiller.Core` grants `InternalsVisibleTo` to exactly one assembly,
its own test project (a vendor package likewise grants only its own test project), and a package that stands on the
public packages needs nothing else (the sample does exactly that, and the architecture suite keeps it to
`NetTiller.Core`, `NetTiller.Profiles` and `NetTiller.Templates.TextExtract`). What is left is the limits of the seams and
the features that do not exist.

**What the seams do not do**

- **A package cannot choose the template sources of the host.** `AddTemplateProvider` adds a provider to the sources of
  the host's `UseTextExtractTemplates`, in either call order; a host that adds a provider and never makes that call fails
  to start, and a later call of it replaces the earlier one as a whole ([section 4.4](04b-parsing-templates.md#44-parsing-structured-output)).
  A host that supplied its own `ICliOutputParser` or `ConfigNormalizer` keeps it: `UseOutputParser<T>()` wins over the
  template sources, and a registered normalizer ignores the volatile-line rules that packages added.
- **A package has no default group.** The default groups are those of `NetTiller.Core`. A verb of a package claims its
  feature under a key it chooses; a second `Add` under a key that is in force changes nothing, and is a start-up problem
  when another owner made the first.
- **The catalog is a record, not a check.** It lists what the verbs recorded, not what a package registered in the
  container behind them: a verb that registers a service and records nothing is invisible to it. The feature-verb contract
  suite compares the two only where the harness supplies a probe of the service collection (`FeatureVerbSet.Owns`)
  ([checking a feature verb](02c-third-party-package-and-standalone-guarantee.md#checking-a-feature-verb)). A package runs in the process with the trust of the host, so a run
  time check would be a consistency check and no boundary ([section 9](09-security-model.md#9-security-model)).
- **A shared seam is registered again by a verb called from a second domain, unless the form recognizes what is held.** The
  sinks, hooks, gates, guards and capability providers recognize a type they hold, the inventory and state sources a type, and an
  inventory source an instance too; the options form of `AddCommandPolicy` recognizes nothing, so a verb called from two
  domains adds two equal policies, which is harmless because every policy must allow. A driver that the same owner adds
  again changes nothing, and a command set that is held with another instance is a problem (remove it first).
- **Conflicts that only an order would settle are reported.** A lease coordinator or lease store, or an actor provider,
  selected from two builders, and two different values for one platform-extension key, are not settled silently by the order of the calls: the validation of
  the options reports them, and the host settles them with a call of its own after the packages, such as
  `UseLeaseCoordinator` from one builder or `UpdatePlatformExtension`.
- **`RemoveDefaults()` covers the default groups of the core only.** It leaves the validators, the options, the clock, the
  telemetry, the generic driver, the exclusive defaults (the signature detector and the in-process lease coordinator), the
  built-in redaction rules (which nothing removes) and everything that a package or the host added. The in-process lease
  coordinator is present by default and the catalog lists it as the choice of the library, so
  `Has(FeatureSeams.LEASE_COORDINATOR, "InProcessDeviceLeaseCoordinator")` is `true` after a plain `AddNetTiller()` until
  another coordinator is selected; it is not listed when the host registered a coordinator before `AddNetTiller`
  ([default groups](02a-layering-and-feature-model.md#default-groups)).

**What does not exist**

- **NETCONF is over TLS only.** NETCONF over SSH needs a service channel (a named service on an authenticated
  connection), which the SSH library behind the SSH package does not offer as a raw byte stream. It will arrive in a later
  release as a protocol-neutral channel contract, together with an SSH library that has one. NETCONF also has no
  notifications, no YANG-push, no `with-defaults` and no custom RPC
  ([section 22.14](22b-netconf-governance-and-operations.md#2214-limits)). The transcript format has a second revision for sessions of typed messages
  (schema `/2`, kind `rpc`), which the device operation runner records and
  [the testing package replays](13-testing-your-app.md#1318-replaying-typed-messages). RESTCONF and NETCONF write it
  ([section 10.5](10b-tracing-and-transcripts.md#105-session-transcripts)), but the exchanges of their clients are internal,
  so a host cannot replay a session of either.
- **RESTCONF has no lock, commit or event stream, and reads no schema.** It is an endpoint protocol over
  HTTPS only, with the limits that [section 19.12](19-restconf.md#1912-limits) lists. A domain that uses it still needs a
  device type: set `endpoint_only` for a device that has no command-line platform.
- **State sources carry a name only, and the seam is experimental.** `IStateSource` has `Name` and nothing else and no
  state records (facts, interfaces, neighbors) exist. `StateSourceRegistry` tells a host which sources a platform
  prefers and in which order, but nothing in the library calls a source, so a preference has an effect only where a host
  or a later state layer reads the registry ([section 2](02a-layering-and-feature-model.md#the-feature-model)). The seam
  (`IStateSource`, `StateSourceRegistry`, `AddStateSource`, `RemoveStateSource`, `UpdateStateSourceOrder`, the contract
  scenarios of the testing package and `FeatureSeams.STATE_SOURCE`) carries the diagnostic `GBNP0002`, so using it is a
  compile error until a project opts in, and it may change, or go, in a minor release
  ([experimental packages](07b-platform-notes-and-experimental-drivers.md#74-experimental-drivers)).
- **Inventory has a seam and two simple sources.** `IDeviceInventorySource` has `FileDeviceInventorySource` (a confined
  JSON or CSV file) and `ConfigurationDeviceInventorySource` (a configuration section); the inventory packages add
  NetBox and Nautobot sources and the composite and cached sources ([chapter 20](20-inventory.md)). NetTiller calls no
  source by itself, no Consul adapter exists, and the lifecycle report has no end of support for modules or software
  ([section 2](02a-layering-and-feature-model.md#the-feature-model), [section 17.6](17-design-guarantees.md#176-capabilities-not-yet-implemented)).
- **Parsers have no host-level order.** The chain orders parsers by priority (the bands of `StructuredParserPriorities`)
  and, for equal priorities, by registration order; unlike state sources (`UpdateStateSourceOrder`) there is no verb that orders parsers, so only
  the order of the calls that add them separates two parsers of one priority ([section 4.4](04b-parsing-templates.md#44-parsing-structured-output)).
- **A file-transfer command set is code, registered by name.** A descriptor names it and holds no delegate; the
  `FileTransferCommandSet` instance is registered with the driver, and a mismatch between the two is found at the
  transfer, not when the registry is built ([section 6](06-file-transfer.md#6-file-transfer)).
- **Platforms are data, but only code builds them.** A `PlatformDescriptor` holds no delegate and no compiled
  expression, and no loader builds one from a file. Nothing is discovered by name or from a directory: a package,
  driver, filter or transport takes part only when the application references it and calls its verb.
- **Port/Down reads the profile from the worker that runs the steps.** The profiles of the vendor platforms and of a
  platform a host or a package registers or attaches one to are served by `registry.GetPortStateProfile`
  ([the profiles package](02c-third-party-package-and-standalone-guarantee.md#the-profiles-package)); the Port/Down workflow and orchestration read the profile of a
  platform through the `Port/Profile` step and activity, so a platform takes part in Port/Down only where the worker
  that runs the steps registers its driver, and a worker that does not know the platform ends the device `Unsupported`
  ([section 12.7](12b-commit-model-fleet-port-down-and-planners.md#127-port-down-diagnosis-and-remediation-portdown)). The profile is recorded in the history of each
  run: a driver that changes its profile does not change a run in flight.
- **Audit events are not a signed trail.** `IAuditSink` receives one event without free text for each operation of the
  pipeline and for each refusal by a command policy, an approval hook or a write gate
  ([section 10.7](10c-health-and-audit.md#107-audit-events)). `NetTiller.Core` persists, chains and signs nothing (`Sequence` numbers the events
  of one container, has gaps and is no hash chain). The optional `NetTiller.Governance.AuditChain` writes a hash chain to
  a stream of the host and has a verifier ([section 4.19](04h-governance-packages.md#419-the-hash-chained-audit)). Still absent: a signature or
  key, anchoring of the head, a sink for an external store or queue, verification of the actor, and an event for a
  refusal by a write gate after a lease was handed out. A request refused by the pre-flight writes no event, and neither
  does a call whose actor could not be determined (`actor.failed`). The actor is asserted by the caller
  ([section 4.10](04f-approval-actor-and-write-gate.md#410-the-actor-of-a-call)).
- **A filter judges the call, not what happens inside a session.** The commands of `ExecuteAsync` and of a leased
  session pass no filter; a rule that must judge every command belongs where every command passes
  ([section 4.8](04e-sessions-leases-and-filters.md#48-operation-filters)), and that is a session write gate ([section 4.11](04f-approval-actor-and-write-gate.md#411-the-session-write-gate)),
  which the policy engine and the deny lists register.
- **A write gate judges text, not everything, and it is not authorization.** The upload request of a file transfer is
  asked, but the text of an upload is not canonicalised and does not always name the file the device writes, and the
  commands and the file channel of a transfer are not asked. Nor is what the engine writes by itself or what a
  capability provider writes on its own channel, and of a commit the gate sees only what the committing code fills in. A
  device accepts abbreviations and aliases that a rule on text may not expect; a deny list matches the start of a line
  and guards against a slip of the hand only ([section 4.11](04f-approval-actor-and-write-gate.md#411-the-session-write-gate),
  [section 4.17](04h-governance-packages.md#417-dangerous-command-lists)).
- **The rules are optional packages, and some do not exist.** `NetTiller.Core` ships the contracts and the reference
  command policy. The policy engine, the dangerous-command lists, the callback approval, the hash-chained audit and the
  token bucket, circuit breaker and lockout guard of `NetTiller.Resilience` each come from a package with verbs of its
  own; no single call registers them all ([section 4.15](04h-governance-packages.md#415-optional-governance-packages) to
  [section 4.20](04h-governance-packages.md#420-the-connection-guards-of-nettillerresilience)). Still absent: a time-based rule (a change window;
  a policy rule has no time condition), an approval that waits for a workflow event or a ticket system (the callback
  approval calls a delegate; nothing waits or persists), a guard state shared between processes, and deny lists for
  `generic` and `frr` (`endpoint_only` takes no command and needs none).
- **A lost lease needs a coordinator over a store.** The in-process coordinator cannot lose a lease, so `LostToken`, the
  `nettiller.lease.lost` counter and the lost-lease path of `DeviceSessionLease` run only with a coordinator over a lease
  store (`UseLeaseStore`, `UseInMemoryLeaseStore` or `UsePostgreSqlLeaseStore`) or one you supply
  ([section 4.6](04e-sessions-leases-and-filters.md#46-open-sessions-leases-and-capabilities)).
- **The contract version is a guard, not a compatibility check.** A package binds to the public API of the
  `NetTiller.Core` it was built for. A package that calls `FeatureOperations.RequireContract` is reported at start when it
  was built for another contract (`CoreContract.Current`, 1 for the whole 3.x line). A package that does not call it
  is not checked, and one that calls a member an older core lacks fails with the runtime's missing-method error. The
  version range of the package reference stays the first guard
  ([section 2](02a-layering-and-feature-model.md#the-contract-a-package-was-built-for)).

### 15.8 Native AOT and trimming

`NetTiller.Core`, the protocol, driver, profile, template, health, inventory, lease, resilience, governance and testing
packages, the configuration archive with its PostgreSQL store, and compliance with its baseline rules are marked
AOT-compatible. `NetTiller.ContainerLab`, whose `ContainerLab` dependency does not claim it yet, the three packages of the workflow
layer, the four step and activity packages of RESTCONF, the five step, activity and orchestration packages of NETCONF and the six engine layers of the compliance pack, whose engines create step clients at run time and serialise by reflection, are not. The smoke host references `NetTiller.Core`, `NetTiller.Protocol.NetConf`, `NetTiller.Protocol.RestConf`, `NetTiller.Protocol.Ssh`, `NetTiller.Protocol.Telnet`,
the umbrella package of the drivers (and through it every vendor package), `NetTiller.Health`,
`NetTiller.Leasing.InMemory`, `NetTiller.Resilience` and the four governance packages. It registers the client and the
protocol verbs, binds and validates options, resolves every device type, runs commands, configuration and detection
against scripted Telnet devices, reads and replaces data over RESTCONF against an in-memory device, reads and commits over NETCONF through a pair of pipes, reads the embedded template packs, and exercises the parsers, health checks, telemetry,
seams, leases and transcripts. It prints deterministic text, and the CI native-AOT jobs publish it native and compare
the output with the managed build (section 13.8 of `docs/dev/nettiller/integration-tiers.md`,
ci.md (`docs/dev/ci.md`)).

What the host does not cover is stated there and repeated in the table of [section 15.1](#151-what-is-not-verified):
the SSH carrier against a real server, file transfer beyond compilation and analysis, other operating systems and
architectures, the template, testing, inventory, configuration archive and compliance packages (analyzed in their builds;
the host references none of them), and the reading of a port-state profile. The Durable Task projects opt out of AOT compatibility
([the DTFx guide](../dtfx/index.md)). A type you pass to a generic verb that the container constructs
(`UseOutputParser<T>`, `UseCredentialProvider<T>`, `UseLeaseCoordinator<T>`, `UseLeaseStore<T>`,
`UseActorProvider<T>`, `UseConnectRetryPolicy<T>`, `UseSessionFactory<T>`, `UseDeviceTypeDetector<T>`,
`AddOperationFilter<T>`, `AddStructuredOutputParser<T>`, `AddCapabilityProvider`, `AddStateSource<T>`,
`AddInventorySource<T>`, `AddTranscriptSink<T>`, `AddAuditSink<T>`, `AddApprovalHook<T>`, `AddCommandPolicy<T>`,
`AddSessionWriteGate<T>`, `AddConnectionGuard<T>`, `AddSecretDecoder<T>`, `AddFailureClassifier<T>`,
`AddFeatureHealthCheck<T>`, `AddTemplateProvider<T>`) needs a public constructor: the generic parameter is annotated so
that the trimmer keeps it. The forms that take an instance (`AddTranscriptSink(sink)`, `AddCommandPolicy(configure)`
and the like) need nothing.

### 15.9 The workflow layer

The limits below belong to the steps of [section 11](11a-registration-and-step-catalogue.md#11-workflow-steps) and the workflows of
[section 12](12a-catalogue-replay-and-push-flow.md#12-workflows); the reference there is authoritative.

- 🔒 **Configuration lines are cleartext in workflow history.** `ConfigChangeV2.Commands` and `RollbackCommands` are
  stored in the workflow input and the step request. Never put a secret in a command
  ([section 9](09-security-model.md#9-security-model)).
- **A step that changes a device is never retried by a workflow.** A timeout or a lost connection during
  `Config/Send` can leave a partial change. A connection that closes after a line was written fails the step as
  `ConnectionLostAfterChange` or `ReadIncomplete` (neither retriable) with the partial token, no rollback takes effect,
  and the workflow does not repeat it. The result says so with `PartiallyApplied`; read the device (`BeforeSha256` is the reference) before sending again.
- **Rollback lines are sent whole.** The count of lines the device holds only decides whether the rollback runs. The
  rollback lines are never trimmed to it, so they must be safe to run when only a prefix of the change is on the
  device. That holds on platforms with no candidate, where the lines are live. On Junos and PAN-OS they are sent and
  committed only after a commit that succeeded, so a needless inverse line is a risk only for the post-commit rollback
  ([section 8.5](08-commit-model-safety.md#85-automatic-rollback-on-junos-and-pan-os)).
- **A skip after a cut guard output cannot say whose change it is.** When the guard output was cut by the output
  limit, the applying step's own guard decides, and its skip ends the push as `AlreadyApplied` without verification or
  save. Equal `BeforeSha256` and `AfterSha256` mean the change was there before the push. Different hashes mean the
  device changed meanwhile (an earlier delivery of the step, or anyone else), so read it and save it if it should
  persist.
- **`Fleet/Backup` returns text only for a short list.** `FleetBackupInputV2.IncludeText` (also on
  `FleetScheduledBackupInputV2`) puts the redacted text of the first requested source into each entry, as
  `FleetDeviceEntryV2.Text`. The text of every device is stored in the history and travels through each `ContinueAsNew`,
  so a backup that asks for it accepts at most 25 devices (`MAX_FLEET_TEXT_TARGETS`) and refuses a longer list before
  anything is scheduled. For a larger fleet, take the hashes and read the text of the devices that changed.
- **The hashes are plain SHA-256 unless a backup asks for the keyed hash, and the worker holds the key.** A backup
  request carries only the flag `KeyedHash`; the key is the `ConfigHashKey` option of the worker (base64 text of at
  least 16 bytes), because a request is written to the workflow history and would store the key in clear text. With the
  flag on and no key configured, the backup fails before any device is contacted with `[NT:Unsupported]` that names the
  option. The result says whether the hashes are keyed (`KeyedHash`), and hashes made with different keys, or one keyed
  and one plain, cannot be compared. The key can only be configured as text; reading it from a secret reference is not
  supported.
- **Concurrent rollouts that include one device are not serialized** by the workflows (a duplicate name inside one
  input is refused), and the device limit is per service provider
  ([section 15.2](#152-transport-sessions-and-leases)).
- **A fleet entry says that a device is uncertain, not why.** `FleetDeviceEntryV2.Uncertain` is `true` when a child push
  ended `Unknown`, ended `Failed` with `PartiallyApplied`, or faulted with `CommitOutcomeUnknown` or the partial-change
  token, so a reader can tell the device from a clean failure. What to read before sending again is in the result of
  that child only.
- **The scrubber knows the secrets of the options only.** Credentials that a credential provider supplies per device,
  values that a secret decoder decodes from a reference ([section 1.3](01-standalone-use.md#secret-references)), and the content of a key file
  that an option names by path, are protected by Core's own scrubbing only. Supply such
  secrets as option values where the worker must not rely on that ([section 9](09-security-model.md#9-security-model)).
- **The port-down profiles follow documented conventions.** A profile comes with its vendor driver, so it exists only
  while the worker registers that driver. Only the profiles of `frr`, `nokia_srl` and `vyos` are checked against real
  nodes, and the one of `mikrotik_routeros` against captured status text and the flags of a bridge and a VLAN on a live
  node (no live RouterOS class runs the flow); the status commands and wordings of the Cisco, Arista, Junos and Huawei
  profiles are not captures, and PAN-OS and Fortinet are diagnose-only because their link-state commands were not
  verified against a device ([section 12](12a-catalogue-replay-and-push-flow.md#12-workflows)).
- **The workflows emit no telemetry,** by design (a workflow body is replayed): the steps do. Core logs a failure it
  throws at Debug; the Warning comes from the step layer ([section 10.3](10a-instruments-and-logging.md#103-logging)).
