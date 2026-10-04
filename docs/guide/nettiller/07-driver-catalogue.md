# NetTiller — Driver catalogue

## 7. Driver catalogue

A **platform** is a `PlatformDescriptor`: an immutable record of pure data (no delegate, no compiled `Regex`; a
pattern is text with its `RegexOptions`) that says how to talk to one kind of device. Its parts are the names and the
accepted login styles (`AcceptedLogins`), the terminal (`TerminalSpec`), the prompt and the rules that map it to a mode
(`PromptSpec`, `ModeRule`), the setup steps (`SetupStep`), the privileged mode (`EnableSpec`), the configuration mode
(`ConfigSpec`), the rejection patterns (`ErrorPattern`), the commit model (`CommitSpec`), the save (`SaveSpec`), the
configuration retrieval commands (`ConfigRetrievalSpec`), the waiting times (`TimingSpec`), the detection probes
(`DetectionSignature`), the login dialog (`DialogLogin`, a `DialogLoginSpec`), the config family (`ConfigFamily`,
[section 5](05-configuration-utilities.md#5-configuration-utilities)), the template and file-transfer platform names (`TemplatePlatform`,
`FileTransferPlatform`; the command set that name selects is code, registered next to the driver, see
[section 6](06-file-transfer.md#6-file-transfer)), and `SupportsMultipleChannels`. `PlatformDescriptor.Validate()` returns
every problem of a descriptor at once as `PlatformViolation` (member path and a fixed message that never quotes a
value).

A **driver** is a `DeviceDriver` subclass that passes its descriptor to the protected constructor, which throws an
`ArgumentException` listing every violation. The engine reads the capabilities of a platform only through the virtual
members of `DeviceDriver` (`SupportsCommit`, `RequiresCommitToPersist`, `DiscardsUncommittedOnExit`,
`SupportsCandidateDiscard`, `SupportsConfigMode`, `SupportsEnableMode`, `CleanupRestoresDeviceSettings`,
`DefaultErrorPattern`, `GetTemplatePlatform`, `GetTemplatePlatforms`, `GetConfigCommand`, `ConfigRetrievalTimeout`), whose base implementations
read the descriptor, and runs the algorithms through `protected internal virtual` hooks that receive a `DriverContext`:
`LoginAsync`, `DialogLoginAsync`, `PrepareAsync`, `EnterEnableAsync`, `ExitEnableAsync`, `EnterConfigAsync`,
`ExitConfigAsync`, `SaveAsync`, `SaveWithAnswerAsync`, `CommitAsync`, `LeaveConfigAfterFailureAsync`,
`IsCandidateCleanAsync`, `DiscardAsync` and `CleanupAsync` (and `RetainedLineCountAfterRejection`, which receives the
rejected send). The base implementation of each hook runs the flow the descriptor describes, so a driver overrides a
hook only where behaviour is not data. `DeviceDriver` is the only public driver class: the driver of the generic
platform and the drivers of the vendor packages are internal. Of the 16 driver classes of a registry with every driver,
7 only pass their descriptor to the base class and the other 9 override one to eight members, counting what
`TerminalServerDriver` and the two Huawei drivers inherit from their internal base classes (the table in
[section 14](14-adding-a-platform.md#14-adding-a-driver) lists what needs a hook).

**Each session gets a fresh driver instance.** `DeviceDriverRegistry.Resolve` calls the registered factory every time,
so a driver may hold per-session state (the Fortinet driver does) and a factory must return a new instance.

**How a device type resolves.**

- A device type is trimmed and matched case-insensitively against the registered keys; there is no other
  normalization. An unknown or missing type is a `DeviceUnsupportedException` (non-retriable), raised before
  credentials are looked up; its message says that drivers beyond the generic one are registered with
  `ConfigureDrivers`. `DeviceDriverRegistry.DeviceTypes` lists every key of a registry in ordinal order. The registry
  is keyed by **base device type** only, the name of each platform and its aliases: `AddNetTiller()` alone holds the
  3 keys of the generic platform, and with every vendor driver added there are 24. A key names a platform and never a
  protocol, so a base type followed by a protocol suffix (`_ssh` or `_telnet`) is an unsupported device type.
- The protocol of a call is the one the credential domain selected (`UseSshProtocol`, `UseTelnetProtocol`), and the
  platform has to accept its **login style**: `PlatformDescriptor.AcceptedLogins`, a list of `TransportLoginStyle`
  values whose default is `[TransportAuthenticated]`, must hold the style of the protocol. SSH is
  `TransportAuthenticated`; Telnet is `InBandDialog` (the login is a dialog in the session). A platform that does not
  accept the style is refused, and so is a domain that selected no protocol (both `DeviceUnsupportedException` with a
  fixed text, [section 2](02-projects-and-packages.md#a-host-end-to-end)). Every platform accepts a transport-authenticated login; `generic`, the
  Cisco IOS family, `cisco_xr`, `cisco_nxos`, `arista_eos`, `huawei`, `paloalto_panos` and `juniper_junos` accept the
  in-band dialog as well. `cisco_ios` therefore connects over SSH on port 22 in a domain that selected SSH and over
  Telnet on port 23 in a domain that selected Telnet (the port rule is in [section 1.3](01-standalone-use.md#13-using-the-client)), and
  `TelnetOptions.Allow` stays the only cleartext gate.
- The two protocols of the testing package, `replay` and `fake`, are `TransportAuthenticated` as well (no user name
  required, no declared secret kind, no file channel, no connection without a shell, nominal port 22, telemetry names
  `replay` and `fake`), so they stand in for a device on every driver ([section 13](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/testing.md#13-testing)).
- A driver is added with `IDriversBuilder.Add(owner, new DriverDefinition(group, descriptor, factory))` inside a
  `ConfigureDrivers` callback ([section 14](14-adding-a-platform.md#14-adding-a-driver)), or with the verb of a vendor package
  ([Vendor packages](#vendor-packages)); it is registered under the name of its description and
  under each alias, exactly the keys it gives and no variant of them. `AddAlias(alias, existing)` registers `alias` on the
  registration of `existing`; `RemoveDriver(key)` removes the key and everything attached to it. A key that another owner
  holds is a problem of the feature log and the driver is not added (`Add` changes nothing else; a vendor verb still puts
  its other data in force, see [Vendor packages](#vendor-packages)). Template packs are not attached to a driver: a pack stays
  added, and a lookup by platform and command skips it for a platform that no registered driver lists
  ([template packs](04b-parsing.md#template-packs)).
- The keys of a platform are derived from its descriptor: its name and every alias. `DefaultDriverKeysTests` fails the
  build when the keys of the built-in set and the descriptors drift apart.
- `DeviceDriverRegistry.TryGetPlatform(deviceType, out platform)` returns the immutable `PlatformDescriptor` of a device
  type without creating a driver for every call: the registration builds its driver once, on the first lookup, and keeps
  the descriptor (the keys of one registration share it). It answers every registered key and nothing else: a name with
  a protocol suffix names no platform. It is a lookup of data, not a check that a session can be opened (that is the
  accepted login styles against the protocol of the credential domain), and it is the one public read of the data of a
  platform: the descriptor a driver holds is internal to the engine (and protected for its subclasses), and the registry
  answers the merged descriptor with the extensions attached to the platform (platform extensions in
  [The feature model](02-projects-and-packages.md#the-feature-model)). The data of a use case built on NetTiller is read from there and not from the
  core: the port-state profile that applies to a key is read with `registry.GetPortStateProfile(deviceType)` of
  `NetTiller.Profiles` ([The profiles package](02-projects-and-packages.md#the-profiles-package)), which returns `null` when the platform has none
  or the profile excludes the key (`cisco_ioswlc` returns the descriptor of `cisco_ios` and no profile).
- `DeviceDriverRegistry.Default` is the registry of the library alone: the generic platform with the keys `generic`,
  `generic_termserver` and `terminal_server`, and no driver of a platform that a package supplies. `AddNetTiller` seeds
  the driver model of the container with that one driver; a host adds every other driver with the verbs of the drivers
  scope (`INetTillerBuilder.ConfigureDrivers`, [section 14](14-adding-a-platform.md#14-adding-a-driver)), which change the model at once, in
  call order, whichever builder, keyed or not, makes the call. The container builds its own registry from the model
  when it first resolves it, once per service provider, so it is not the `Default` instance; every credential domain
  shares it, and a container that holds no driver model refuses to build it with a fixed text. A
  `DeviceDriverRegistry` the application registers itself before `AddNetTiller` is kept and the operations are not
  applied to it (the validation of the options reports them).

The catalogue below follows the descriptors of the generic platform and of the vendor packages. Unit of count: a
**platform** is one registered `PlatformDescriptor`. `NetTiller.Core` ships **one platform**, `generic`, so
`AddNetTiller()` alone resolves 3 device-type keys and **detects nothing**: every detection signature belongs to a
vendor platform. With every driver added (`AddDefaultDrivers()` of the `NetTiller.Drivers` package, then `AddHuaweiDrivers()` for
the experimental platforms that it leaves out, [section 7.4](#74-experimental-drivers)) the registry has
**16 platforms**, 16 driver classes (`generic`, `generic_termserver` and `terminal_server` share one descriptor;
`huawei` and `huawei_vrpv8` are two descriptors) and **24 device-type keys**, the names and aliases of the platforms.
`AddDefaultDrivers()` alone gives 14 platforms and 21 keys. SSH reaches all of them; 14 of the keys (8 platforms) accept the in-band dialog login, and so Telnet, as well. In the
`Logins` column, `transport` is `TransportAuthenticated` (SSH) and `dialog` is `InBandDialog` (Telnet). The packages
are `GoldBull.NetTiller.Drivers.<Package>`.

| Platform | Device types | Logins | Package, add verb | Detection signatures | Verified against |
|---|---|---|---|---|---|
| `generic` | `generic`, `generic_termserver`, `terminal_server` | transport, dialog | part of `NetTiller.Core` | none | scripted device only; `generic` over Telnet also against a raw BusyBox `telnetd` shell (Docker tier) |
| `linux` | `linux` | transport | `Linux`, `AddLinuxDriver` | 1 | live OpenSSH container (Docker tier), `sudo -s` included |
| `vyos` | `brocade_vyos`, `vyatta_vyos`, `vyos` | transport | `Vyos`, `AddVyosDriver` | 2 | live node (VyOS 2026.03); error patterns captured |
| `nokia_srl` | `nokia_srl` | transport | `Nokia`, `AddNokiaDriver` | 2 | live node (SR Linux 26.7.2); error patterns captured |
| `frr` | `frr` | transport | `Frr`, `AddFrrDriver` | 2 | live node (FRR 10.7.1, `vtysh`); error patterns captured |
| `mikrotik_routeros` | `mikrotik_routeros` | transport | `MikroTik`, `AddMikroTikDriver` | 1 | live node (RouterOS 7.23.8, Cloud Hosted Router; `MikroTikLiveTests`, one node, no data link); error patterns captured and replayed by scripted devices; RouterOS 6 not captured |
| `juniper_junos` | `juniper`, `juniper_junos` | transport, dialog | `Juniper`, `AddJuniperDriver` | 1 | scripted transcript only |
| `paloalto_panos` | `paloalto_panos` | transport, dialog | `PaloAlto`, `AddPaloAltoDriver` | 1 | output recorded from a PAN-OS 12.1.4 virtual firewall, replayed; not run against a device |
| `cisco_ios` | `cisco_ios`, `cisco_ioswlc`, `cisco_xe` | transport, dialog | `Cisco`, `AddCiscoIosDriver` | 1 | scripted transcript only; `cisco_ios` over Telnet: transport and login also against a BusyBox `telnetd` that presents a `router#` prompt (Docker tier), not an IOS device |
| `huawei` | `huawei`, `huawei_vrp` | transport, dialog | `Huawei`, `AddHuaweiDriver` | 1 | **experimental**: scripted transcript only |
| `huawei_vrpv8` | `huawei_vrpv8` | transport | `Huawei`, `AddHuaweiVrpv8Driver` | 1 | **experimental**: scripted transcript only; behaviours recorded on virtual CE12800 and NE40E devices, not replayed ([section 15.1](15-known-limitations.md#151-what-is-not-verified)) |
| `cisco_nxos` | `cisco_nxos` | transport, dialog | `Cisco`, `AddCiscoNxosDriver` | 1 | scripted transcript only; a few behaviours recorded on a virtual NX-OS 7.3(0)D1(1), not replayed ([section 15.1](15-known-limitations.md#151-what-is-not-verified)) |
| `arista_eos` | `arista_eos` | transport, dialog | `Arista`, `AddAristaDriver` | 1 | scripted transcript only, apart from two rejection texts recorded on EOS 4.37.0F |
| `fortinet` | `fortinet` | transport | `Fortinet`, `AddFortinetDriver` | 1 | scripted transcript only |
| `cisco_xr` | `cisco_xr` | transport, dialog | `Cisco`, `AddCiscoXrDriver` | 1 | scripted transcript only, apart from a few behaviours recorded on IOS XR 25.3.1 ([section 15.1](15-known-limitations.md#151-what-is-not-verified)) |
| `cisco_asa` | `cisco_asa` | transport | `Cisco`, `AddCiscoAsaDriver` | 1 | scripted transcript only |

**Experimental** (`huawei`, `huawei_vrpv8`) — the commands and the expected device output come from documentation and scripted simulators and have not been verified on a real device.
Their package does not compile into a project until it opts in: [section 7.4](#74-experimental-drivers).

| Platform | Enable | Configuration mode | Commit model | Save | Running / startup config | Error patterns (origin; scopes) |
|---|---|---|---|---|---|---|
| `generic` | none | none | None | none | none / none | none |
| `linux` | `sudo -s` | the enable mode (a root shell) | Immediate | none | set by the host: `UpdateLinuxDriver` (running only) | none |
| `vyos` | none | `configure` / `exit` | Candidate, Session: `commit` | `save` | `show configuration` / none | 3 (Capture; Commit, ConfigLine) |
| `nokia_srl` | none | `enter candidate private name nettiller-<id>` / `enter running` (candidate mode) | Candidate, Persistent: `commit stay` | `save startup` | `info from running /` / none | 2 (Capture; Commit, ConfigLine) |
| `frr` | none | `configure terminal` / `end` | Immediate | `write memory` | `show running-config` / none | 3 (Capture; ConfigLine, Save) |
| `mikrotik_routeros` | none | none | None | none | `/export` / none | 1 (Capture; Retrieval), and in the driver (`DefaultErrorPattern`) |
| `juniper_junos` | none | `configure` / `exit configuration-mode` | Candidate, Shared: `commit` | none | `show configuration` / none | 1 (Transcript; ConfigLine) |
| `paloalto_panos` | none | `configure` / `exit` | Candidate, Shared: `commit` | none | `show config running` / none | 1 (Transcript; ConfigLine) |
| `cisco_ios` | `enable` | `configure terminal` / `end` | Immediate | `write memory` | `show running-config` / `show startup-config` | 4 (Transcript, Capture; ConfigLine, Save) |
| `huawei` (experimental) | none | `system-view` / `return` | Immediate | `save` | `display current-configuration` / `display saved-configuration` | 2 (Transcript; ConfigLine, Save) |
| `huawei_vrpv8` (experimental) | none | `system-view` / `return` | Candidate, Session: `commit` | `save` | `display current-configuration` / `display saved-configuration` | 4 (Transcript; Commit, ConfigLine, Save) |
| `cisco_nxos` | `enable` | `configure terminal` / `end` | Immediate | `copy running-config startup-config` | `show running-config` / `show startup-config` | 4 (Transcript, Capture; ConfigLine, Save) |
| `arista_eos` | `enable` | `configure terminal` / `end` | Immediate | `copy running-config startup-config` | `show running-config` / `show startup-config` | 3 (Transcript; ConfigLine, Save) |
| `fortinet` | none | none | None | none | `show full-configuration` / none | in the driver (`DefaultErrorPattern`) |
| `cisco_xr` | none | `configure terminal` / `end` | Candidate, Session: `commit` | none | `show running-config` / none | 4 (Transcript; Commit, ConfigLine) |
| `cisco_asa` | `enable` | `configure terminal` / `end` | Immediate | `write mem` | `show running-config` / `show startup-config` | 2 (Transcript; ConfigLine, Save) |

How to read the columns:

- **Verified against.** `live node` and `live OpenSSH container` mean the behaviour was captured from, or exercised
  against, a real node or container of the version shown. The Docker tier runs the OpenSSH and Telnet checks in the
  test run (`LinuxDriverSshIntegrationTests`, `ScpSshIntegrationTests`, `RealTelnetTests`), and the ContainerLab tier
  runs the `vyos`, `nokia_srl`, `frr` and `mikrotik_routeros` drivers against real nodes (`VyosLiveTests`, `SrlLiveTests`,
  `FrrLiveTests` and `MikroTikLiveTests` in `NetTiller.Integration.Standalone.Tests`, and the classes of the `ContainerLab/` folders of the
  workflow and Durable Task integration projects, see [`containerlab/index.md`](../containerlab/index.md)); the
  scripted tests of the repository replay what those nodes printed. `scripted transcript only` means no device or image of the platform was
  available: its prompts, pagers and rejection texts come from vendor documentation or recorded sessions replayed by a
  scripted transport ([section 15](15-known-limitations.md#15-known-limitations-and-leftovers)).
- **Commit model.** `None`: the platform has no configuration mode to commit (`generic`, `fortinet`,
  `mikrotik_routeros`: a configuration send writes its lines as ordinary commands). `Immediate`: an accepted line takes effect when it is entered; a save,
  where one exists, only writes the running state to storage. `Candidate`: lines are collected in a candidate that
  takes effect only on a commit; the lifetime says who sees uncommitted lines and for how long (`Session`: dropped
  when the session leaves the mode or ends; `Persistent`: owned by the account and kept across sessions, so the engine
  discards leftovers on entry and exit; `Shared`: visible to every administrator and kept across sessions). Section 8
  has the commit forms of each candidate platform.
- **Save.** "none" means the platform has no save command: `ConfigOptions.SaveAfter` is refused before connecting
  ([section 8.1](08-commit-model-safety.md#81-the-guard-rule)). A candidate platform without a save (`cisco_xr`, `juniper_junos`,
  `paloalto_panos`) persists with the commit.
- **Running / startup config.** The commands behind `INetTillerClient.GetConfigAsync`
  ([section 4.3](04a-client-and-sessions.md#43-configuration-snapshots)). A source with no command fails with `DeviceUnsupportedException`
  before a connection is opened, unless the caller names the command with `ConfigRetrievalOptions.Command`. The default
  waits of `TimingSpec` apply: configuration retrieval waits up to 100 s, a save up to 100 s (up to 5 minutes on the
  Huawei platforms), preparation up to 20 s and a commit reply up to 120 s.
- **Error patterns.** The patterns that recognize a rejected line (`ConfigLine`), commit, save, or configuration
  retrieval. `Capture` patterns come from a lab image of the platform; `Transcript` patterns come from recorded
  sessions of a device that is not available for testing and are unverified against a live device (of EOS, the
  `Invalid input` and `Incomplete` texts were recorded on 4.37.0F). `generic` and
  `linux` declare none (a shell's replies vary too much to bind), so a rejected line is detected only when the caller
  passes `ConfigOptions.ErrorPattern`; `fortinet` and `mikrotik_routeros` keep their pattern for a configuration line
  in the driver (`DefaultErrorPattern`; the descriptor of RouterOS has no configuration part to scope it to). A request
  `ErrorPattern` always wins; an empty string turns detection off.
- **Detection signatures.** The probes of device type detection ([section 4.5](04b-parsing.md#45-device-type-detection)); `generic`
  has none and is never detected.

**Telnet and the Telnet gate.** A credential domain that selected Telnet reaches a device type whose platform accepts
the in-band dialog login (14 of the 24 keys with every driver added) over the transport named `telnet`, which the
`NetTiller.Protocol.Telnet` package supplies. The descriptor of the protocol states what the credentials must hold: a
password, a user name optional. Key-based authentication is refused with a `DeviceUnsupportedException` when the
credentials are resolved ("Key-based authentication is not supported by the session protocol of this credential domain.
Use a password instead, or select a protocol that accepts a private key with the matching Use...Protocol verb."), and a
missing password is a `DeviceAuthenticationException` ("Device authentication is not configured. Set
NetTillerOptions.Password, supply DeviceTarget.Credentials, or register an IDeviceCredentialProvider."). Two refusals
then come from the protocol path, both `DeviceUnsupportedException` (non-retriable, `[NT:Unsupported]` in the workflow
steps):

- the protocol is not selected (no `UseTelnetProtocol()` call in the credential domain): the fixed message says that no
  session protocol is selected for the credential domain and to select one with the matching `Use...Protocol` verb;
- the package is registered and `TelnetOptions.Allow` is `false` (the default, per credential domain): the Telnet
  transport factory refuses in `CreateAsync` **before it opens a socket** ("Telnet is disabled. ...").

The order matters for a caller: the target is resolved (an unknown device type, a domain without a protocol or a
platform that does not accept the login style of the protocol fails here), then the credentials (the credential
provider is asked), then the operation filters run, the device lease is taken and the connect starts; the Telnet refusal
arrives from the transport at that point and the lease is released again. A file transfer is refused earlier, by its own
pre-flight ([section 6](06-file-transfer.md#6-file-transfer)). Only the Telnet package decides whether Telnet is allowed; the client and
the workflow steps pass the device type through untouched (the steps report the refusal as the non-retriable
`Unsupported` failure, [section 11.4](11-workflow-steps.md#114-failure-taxonomy)).

A Telnet session logs in with a dialog after the connection is open. The dialog belongs to no protocol: it runs for
every protocol whose login style is `InBandDialog` (`DeviceDriver.DialogLoginAsync`, driven by
`PlatformDescriptor.DialogLogin`; a platform without that part is reached raw, as a terminal server is). The password
is typed at most once; a repeated prompt for the credentials or a refusal text ends the login with a
`DeviceAuthenticationException` whose message starts with `Dialog login failed:`; the whole login is bounded by the
connection timeout ("The login did not complete within the connection timeout."). The same driver serves SSH and
Telnet: over SSH the session runs its `LoginAsync` hook, and over Telnet it calls `DialogLoginAsync` instead, never
both. The Telnet transport ends every line it writes with CR LF itself
(a line feed that is not preceded by a carriage return becomes CR LF, an embedded one and one in a raw write included),
and the core writes the Enter sequence of the platform, or the one a host or domain set ([Enter sequence](03-options.md#enter-sequence)), whatever the transport is.
[Section 3](03-options.md#3-options-and-validation) describes `TelnetOptions`; [section 9](09-security-model.md#9-security-model) states what Telnet
does and does not protect.

### Vendor packages

`NetTiller.Core` ships one driver, the generic one, in the group `Generic`, which is protected from removal. Every other
platform comes from one of 11 vendor packages `GoldBull.NetTiller.Drivers.<Vendor>`, each with verbs on
`IDriversBuilder` that are called inside `ConfigureDrivers`. The umbrella package `GoldBull.NetTiller.Drivers` holds no
driver of its own: `AddDefaultDrivers` adds the drivers of the 10 packages that are not experimental (`RemoveDefaultDrivers` removes them;
`Huawei` is added with its own verbs, [section 7.4](#74-experimental-drivers)) and
`AddLinuxDrivers` adds the Linux, FRRouting and VyOS drivers (`RemoveLinuxDrivers` removes them). A vendor verb records the package name as the owner of
its driver in the feature log and puts the driver in the group named after the vendor; the config rules, switches and
file-transfer command sets that it adds go through the public verbs of the core and are recorded under the owner
`GoldBull.NetTiller.Core`.

```csharp
services.AddNetTiller("NetTiller")
    .UseSshProtocol("NetTiller:Ssh")
    .ConfigureDrivers(static drivers => drivers
        .AddCiscoDrivers()
        .AddLinuxDriver());   // or drivers.AddDefaultDrivers() for every platform but the experimental ones
```

| Package (group) | Add verbs | Device types | The add verb also puts in force |
|---|---|---|---|
| `Arista` | `AddAristaDriver` | `arista_eos` | three volatile-line rules |
| `Cisco` | `AddCiscoIosDriver`, `AddCiscoXrDriver`, `AddCiscoNxosDriver`, `AddCiscoAsaDriver`; all four: `AddCiscoDrivers` | `cisco_ios`, `cisco_xe`, `cisco_ioswlc`; `cisco_xr`; `cisco_nxos`; `cisco_asa` | the volatile-line rules of the family; IOS: two name-prefix switches and the file-transfer command set `cisco_ios`; ASA: the name switch `cisco_ftd` |
| `Fortinet` | `AddFortinetDriver` | `fortinet` | two volatile-line rules |
| `Frr` | `AddFrrDriver` | `frr` | nothing else |
| `Huawei` (experimental) | `AddHuaweiDriver`, `AddHuaweiVrpv8Driver`; both: `AddHuaweiDrivers` | `huawei`, `huawei_vrp`; `huawei_vrpv8` | two volatile-line rules |
| `Juniper` | `AddJuniperDriver` (and `UpdateJuniperDriver`) | `juniper_junos`, `juniper` | two volatile-line rules |
| `Linux` | `AddLinuxDriver` (and `UpdateLinuxDriver`) | `linux` | the file-transfer command set `linux` |
| `MikroTik` | `AddMikroTikDriver` | `mikrotik_routeros` | two volatile-line rules (the family `routeros`) |
| `Nokia` | `AddNokiaDriver` | `nokia_srl` | nothing else |
| `PaloAlto` | `AddPaloAltoDriver` (and `UpdatePaloAltoDriver`) | `paloalto_panos` | nothing else |
| `Vyos` | `AddVyosDriver` | `vyos`, `vyatta_vyos`, `brocade_vyos` | the name switches that give the two aliases every config family |

- Every `Add...Driver` verb has a `Remove...Driver` counterpart (`RemoveCiscoDrivers` and `RemoveHuaweiDrivers` too).
  Adding a driver again changes nothing. The update verbs are `UpdateLinuxDriver`
  ([section 7.3](#73-linux-sudo-and-runningconfigcommand)), `UpdateJuniperDriver` and `UpdatePaloAltoDriver`
  ([section 8.5](08-commit-model-safety.md#85-automatic-rollback-on-junos-and-pan-os)). Those three options also hold an
  `EnterSequence`, and any driver's Enter key is set with `UpdateEnterSequence(deviceType, sequence)`
  ([Enter sequence](03-options.md#enter-sequence)).
- **What removal takes out.** The detection fingerprint and the port-state profile are part of the descriptor and go
  with the driver; a file-transfer command set goes with the last driver whose description names it. The volatile-line
  rules are withdrawn only by the matching `Remove...Driver` verb of the package (for Huawei only by
  `RemoveHuaweiDrivers`): the generic verbs `Remove(owner, key)`, `RemoveDriver` and `RemoveGroup` take the drivers
  out and leave the rules in force, and those rules still apply to the device-type names of the removed platforms. Name
  and prefix switches stay in every case, because no verb takes one out.
- The configuration data is described in [section 5](05-configuration-utilities.md#5-configuration-utilities), and the template packs of the
  packages in [section 4.4](04b-parsing.md#44-parsing-structured-output). The rows that mask secrets are built into `NetTiller.Core`
  and are in force whether or not a driver is registered.

### 7.1 Platform notes and quirks

Prompts, paging commands and rejection texts below come from the descriptors; "verified live" marks behaviour captured
from a real node or container, and everything not marked comes from scripted transcripts of the platform.

- **Terminal server / generic (`generic`, `generic_termserver`, `terminal_server`).** A raw
  channel for a device whose platform is not known. No setup, no logout command (the session just closes the
  connection), no modes, no save, commit or configuration command, and the session does not even wait for a first
  prompt, so a console that shows a banner and waits is usable at once. The prompt is any line ending in `#`, `>`, `$`
  or `%`; a device with another prompt needs `CommandOptions.ReplyEndPattern`. Prompt stripping removes the last line of
  an output. A configuration send has **no configuration mode**: its lines are written as ordinary commands and
  nothing is entered or left, so the lines select the mode themselves; `SaveAfter` and `CommitAfter` are refused
  before connecting. Over Telnet the platform is reached raw (no login dialog).
- **Cisco IOS family (`cisco_ios`, `cisco_xe`, `cisco_ioswlc`).** One description for the three types; they differ
  only in the parsing templates chosen from the device type. Setup is `terminal width 511`, `terminal length 0`, and
  then the base prompt is found; the base prompt is cut to 20 characters because IOS abbreviates the host name in the
  configuration modes. A router without a configuration asks
  `Would you like to enter the initial configuration dialog? [yes/no]:` and then `Press RETURN to get started`; the
  session answers `no` and Enter on the first prompt read (wording unverified against a device). Every `(config...)#`
  prompt is the one configuration mode, left with `end`. Save is `write memory` in the privileged mode; a
  `Destination filename [...]?` question, which the copy form of the save asks, is answered with Enter. The save is
  judged by its error text only (the family has no success marker). Besides the percent-sign rejections of the family,
  a configuration line answered with `% Type "... ?" for a list of subcommands` is rejected. All three types accept the
  in-band dialog login, and so Telnet. The dialog login of the IOS family, NX-OS and IOS XR fails at once on
  `Password required, but none set`. **Log messages:** a console session prints messages
  (`%FACILITY-SEVERITY-MNEMONIC: text`, with or without a sequence number and a time stamp) after the prompt it just
  drew and inside the echo of a command. The reads of a prompt and of an echo look past them
  (`PromptSpec.LogMessagePattern`). No logging setting of the device is changed, and a message that arrives within a
  reply stays in the output. Other waits (the `enable` password question, a confirmation) do not look past them.
- **NX-OS.** Same shape as the IOS family with the whole host name in the prompt. Escape sequences are stripped and
  a line feed with one or two carriage returns before it and at most one behind it is one line end (a virtual NX-OS
  7.3(0)D1(1) on a console server ended lines with `CR CR LF CR` and `CR LF CR`). An unconfigured switch asks
  `Would you like to enter the basic configuration dialog (yes/no):`; the session answers `no` on both transports (the
  wording of the question was never seen on a switch). Save is `copy running-config startup-config`, judged by error
  text only; a `#` behind an opening bracket on its line (the progress bar of the save) is not read as a prompt. A configuration line is rejected by the percent-sign rejections of the
  family and by a reply line that starts with `Error:` (the recorded switch answers an interface it does not have with
  `Error: Invalid range: ...`); the output of a command is not judged. A rejection of another wording
  (`Syntax error while parsing`) is not recognized.
- **Arista EOS.** Setup turns paging off (`terminal length 0`) and then sets the width (`terminal width 511`), each
  an ordinary step: the echo is checked and the prompt ends the reply, and no message of the device is waited for. A
  prompt is a configuration prompt only when its parenthesis opens with `config` (`(config)#`, `(config-if-Et1)#`, `(config-s-name)#`), so a session left
  pending (`host(s1)#`) is a privileged prompt. **A configuration session is never committed for you:** pass
  `ConfigOptions.ConfigModeCommand = "configure session <name>"` to enter one; the default exit `end` leaves it
  pending and its lines out of the running configuration, and the send still returns normally. Put a `commit` line (or
  `commit timer hh:mm:ss`) last to apply the session, or `abort` to discard it. EOS has no commit model in the
  engine's sense: the platform is `Immediate` and `CommitAfter` is refused. Entering the mode is read to the
  configuration prompt, so a refusal (the privileged mode is not reached) ends in a read timeout, not a mode failure.
  Save is `copy running-config startup-config`.
- **IOS XR (`cisco_xr`).** No enable mode (the session is always privileged), no save and no startup configuration to
  read (a commit makes the configuration permanent). The prompt names the node (`RP/0/RP0/CPU0:router#`) and the base
  prompt is used whole (recorded on IOS XR 25.3.1); `router(admin)#` is an exec prompt, `router(admin-config)#` a configuration prompt.
  The candidate belongs to the session: leaving the mode with uncommitted lines makes the device ask
  `Uncommitted changes found, commit them before exiting(yes/no/cancel)? [cancel]:`, and the engine answers `no`,
  which **discards** them. A send without `CommitAfter` therefore stays in the mode, and a rejected line of a send
  that commits leaves it (which drops the earlier lines, `RejectModel.DiscardsAll`). The commit may ask three
  questions: a large configuration (`Confirm?`, answered `y`), other sessions having committed in the meantime
  (answered `n`, which declines the commit and ends as a `DeviceConfigException`), and for `commit replace` the
  replacement of the running configuration (`yes`). A commit succeeds only when the reply is empty, is the line with
  the device time (`Mon Jan  1 00:00:00.000 UTC`), or is that line followed by `% Confirming commit for trial session.`
  (the commit that confirms a running trial commit); any other text is a failed commit, as is a reply with `Failed to`,
  a `% Invalid input` line or an `ERROR` line. A commit with nothing to commit and the reply of a release that prints
  a syslog line after a commit read as failures until a capture shows otherwise. The label and replace forms exist in
  the driver but are not reachable through the public API (below).
- **ASA.** Preparation is custom: a first prompt; an empty line, whose answering prompt proves that the command line
  answers and gives the base prompt (no show command is sent before privilege; no prompt to it is a
  `DevicePromptNotFoundException`); then the privileged mode (`enable` with the secret when the session has one,
  otherwise the `login` exchange with user name and password, at most four reads). Only then, because the firewall
  rejects both commands at the unprivileged prompt, is the terminal width set from configuration mode (best effort: a
  firewall that refuses the mode keeps its width) and paging turned off with `terminal pager 0` in privileged mode. An
  ASA that asks about anonymous error reporting at its first `configure terminal` is not answered: the open ends in a
  read timeout, with nothing typed at the question. The `login` exchange types the user name once and the password
  once. A question that comes back after its answer, or a prompt that is not privileged, is a
  `DeviceAuthenticationException` marked as a device refusal; a question drawn again at once (within the 200 ms quiet
  window) gets no second answer and is not a failure. Each read of the exchange waits 30 seconds. A wrong secret is a
  `DeviceModeException` with `Kind = Enable`, and so is a firewall with no enable password set, which is left without
  an answer ([section 7.2](#72-enable-secrets)). With security contexts the prompt carries the context
  (`firewall/context#`); the base prompt is the prompt without the configuration mode at its end (`(config...)`), and
  `changeto` re-detects the prompt. A rejected line prints `ERROR: ...` at the start of a line. Line ends include
  `\r\n\r`. Save is `write mem` in the privileged mode. The pager and the width are steps without a quiet window; on a
  device that answers at once the preparation pays 10 windows (2.0 s). The platform does not take the mode from the
  prompt that ends the reply to a mode command (`TrustsReplyPrompt` is off), so entering and leaving configuration
  mode read the prompt back.
- **Junos.** No enable mode and no save (a commit makes the configuration permanent). A login can land in a shell:
  preparation presses Enter, looks at the prompt that answers and leaves a shell of `root@...` or a bare `%` with
  `cli`; a shell of another user is not left and preparation times out, with no setting written to it. Setup is `set cli screen-length 0`, `set cli complete-on-space off`,
  `set cli screen-width 511`. Context lines (`[edit]`, `{master:0}`) belong to the prompt. The candidate is **shared**
  (plain `configure`, not private or exclusive): leaving the mode with uncommitted changes answers
  `Exit with uncommitted changes?` with `yes`, leaving them pending and inactive until *any* later commit, by any
  administrator, activates them. A committing send that fails discards its own lines first ([section 8.5](08-commit-model-safety.md#85-automatic-rollback-on-junos-and-pan-os)). A commit is a success only on `commit complete` (a trial commit:
  `commit confirmed will be automatically rolled back in`; a check: `configuration check succeeds`); a failed commit
  prints a report no pattern lists, and the missing marker fails it. A trial commit takes whole minutes (a delay is
  rounded up). With `ConfigOptions.DiscardCandidateOnError` the candidate is read with `show | compare` (an empty
  reply is clean; anything else, an error included, is not) and discarded with `rollback 0`, confirmed by reading it
  again: **both commands are unverified against a device**.
- **PAN-OS.** No enable mode and no save. Setup turns scripting mode on (`set cli scripting-mode on`), then
  `set cli pager off` and, last, `set cli terminal width 500`. The session is open once the prompt is back: no
  operational command asks whether the firewall is ready. A firewall that is still starting can accept the login and
  then print `Cannot connect to management server` or `Forced session timeout from management server` in place of its
  prompt and close the session; the open then fails with a retriable `DeviceConnectionException`. With scripting mode on
  the device prints each prompt once, so only the prompt at the end of an output is taken off, together with an
  `[edit]` line above it. The candidate is
  shared (as on Junos; `DiscardCandidateOnError` reads it with `run show config diff` and discards with
  `revert config`, **both unverified against a device**). The commit is a job: the device prints progress, then the
  result, then the prompt; the engine reads to the prompt within the commit timeout and requires
  `configuration committed successfully` (any letter case), then leaves the mode as part of the commit. There is no
  job polling beyond that marker; a wait that runs out is an unknown outcome
  ([section 8.3](08-commit-model-safety.md#83-commitoutcomeunknown)). The comment is a `description`. The forced and
  partial forms of the driver (not public, see below) write `commit`, the description, `force`, `partial`,
  `vsys <name>`, `no-vsys`, `device-and-network excluded` and `policy-and-objects excluded`, each only when asked for;
  a partial commit that names none of the last four is refused. **No device has confirmed this line.**
- **Fortinet.** No enable mode, no configuration mode, no commit, no save: a configuration send writes its lines as
  ordinary commands and a `config`/`edit` block applies when it ends (`end`, `next`). Preparation accepts the
  post-login banner (only a text that ends with the line `(Press 'a' to accept):` is answered, with `a`), asks whether
  virtual domains are enabled
  (`get system status | grep Virtual`) and which release of FortiOS runs (`get system status | grep Version`: 6, 7
  and 8 open; any other release, or one that cannot be read as `v<major>.<minor>`, is a `DeviceUnsupportedException`
  before anything is changed), reads the console output mode (`show full-configuration system console`; Fortinet
  documents the setting from 6.0, and 7.2, 7.6 and 8.0 are recorded as printing its row) and, unless it is `standard`
  already, switches it to `standard`
  (no paging) with `config system console`; with virtual domains the console settings are read and changed inside
  `config global`. Disabling paging needs a role that may change the console settings: a line of the change that the
  device rejects, or a change of scope that it does not confirm, is a `DeviceModeException`. The driver does not read
  the mode back. **Questions:** the device can stop and wait for the password of the administrator who is logged in
  (`Please enter current administrator password: `, after `set password`, `end` or `delete` on an administrator) or
  for an answer to a line that ends in `(y/n)`. The session answers neither: it writes the interrupt sequence of the
  terminal and fails the command or the configuration line
  ([section 4.2](04a-client-and-sessions.md#42-command-options-and-results)). What the interrupt does at these
  questions is not verified. **Open blocks:** FortiOS keeps what a block collected until it ends; the driver sends `abort`
  until the prompt shows no block (at most four aborts, then one more look): after a rejected line when the send
  leaves its mode, before the next send after a failure that left a block open, and before the cleanup restores the
  console output mode. The block that held the rejected line is not applied; blocks that already ended stay applied.
  `DeviceConfigException.RetainedLineCount` is the number of lines before the outermost block open at the rejected
  line, and `null` when that cannot be established ([section 4.2](04a-client-and-sessions.md#42-command-options-and-results)). A block that
  cannot be left leaves the shell state unknown; the next send with lines is then refused with a `DeviceModeException`
  **before anything is written**. The console output mode outlives the session, so a session that switched it from
  `more` to `standard` restores it on close even when the shell state is unknown
  (`DeviceDriver.CleanupRestoresDeviceSettings`), bounded by `SessionCloseTimeout`. All of this is checked only
  against a scripted device. Only the running configuration exists (`show full-configuration`).
  **Port commands:** with virtual domains, `get system interface physical <port>` and
  `diagnose hardware deviceinfo nic <port>` are rejected at the top level and answered inside `config global`
  (recorded on FortiOS 8.0.3), so the driver types each of them there and leaves with `end`, unless the session is in
  a block already. Neither was typed on a unit without virtual domains; there they are sent as they are.
- **Huawei VRP (`huawei`, `huawei_vrp`), experimental.** No enable mode. The prompt is `<name>` in the user view
  and `[name]` in the system view (sub-views add a word; a firewall pair prefixes `HRP_M` or `HRP_S`); the system view
  and its sub-views are one configuration mode, entered with `system-view` and left with `return`. Paging is turned
  off with `screen-length 0 temporary` (this login only); the logout is `quit`. No question a device may ask at a login
  is answered: over SSH nothing is written before the device shows its first prompt, so a question on the screen fails
  the open and receives no input; answer it on the device first. Save is `save`;
  the question (any question whose line ends in the choice `[Y/N]` or `(y/n)`, either letter case, with at most a
  default such as `[n]` and a colon behind it, as in `Continue? [Y/N]:` or `Are you sure to continue?[Y/N]`) is
  answered `y`, and a device that does not ask is not answered. A rejected line prints a caret and an `Error:` line (`Warning:` and `Info:` lines are notices).
  Over Telnet `huawei` logs in with the user name and the password (each with the Enter key); the login ends at the
  prompt of the device (`<name>` or `[name]` on a line of its own) at the end of the text. A save is waited for up to
  5 minutes and is judged by its error pattern alone (virtual VRPv8 devices print
  `Info: Save the configuration successfully.`).
- **Huawei VRPv8 (`huawei_vrpv8`), experimental.** VRP with a candidate: lines typed in the system view are held until `commit`; the
  prompt shows `[~name]` (clean) or `[*name]` (uncommitted lines). The platform treats the candidate as private to the
  session (conservative reading, **not verified against a device**): a send without `CommitAfter` stays in the system
  view, a rejected line drops all lines when the view is left. `commit` leaves the system view as part of the commit,
  and the prompt of the user view is the success marker; a failure is a line of the reply that starts with `Error:`
  (after optional blanks), or the question below. A comment is written as `commit description "<comment>"`. Leaving the
  view with uncommitted lines asks whether to commit them first (`[Y(yes)/N(no)/C(cancel)]`), and the driver answers
  `N`, so they are dropped; the same question behind a commit line says that the lines were not committed, and the
  commit fails. SSH only: the platform accepts a transport-authenticated login alone, and as on `huawei` no login
  question is answered and a save is waited for up to 5 minutes.
- **VyOS.** No enable mode. Operational prompt `user@host:~$`, configuration prompt `user@host#` below a `[edit]`
  line. The candidate belongs to the session; leaving the mode with uncommitted lines is refused with
  `Cannot exit: configuration modified` and the engine answers `exit discard`. A send without `CommitAfter` stays in
  the mode. Escape sequences are stripped, because a current rolling release wraps its replies in bracketed-paste
  sequences. Verified live on VyOS 2026.03:
  - **Rejected lines.** A `set` VyOS rejects prints `Configuration path: [x] is not valid` and `Set failed`. A `set`
    that is only wrong in context (an interface that does not exist, a BGP neighbor without `system-as`) is accepted
    silently and rejected by the commit (`Commit failed` or `Failed to generate committed config`). The warnings of a
    successful commit (`WARNING: ...`) and `Nothing to delete` are not rejections. An operational command that the
    shell does not know (`run show ...` with a misspelled word) prints `Invalid command: ...` and rejects the line;
    the reply of `SendCommandAsync` is not judged by any pattern, on VyOS as elsewhere
    ([section 4.2](04a-client-and-sessions.md#42-command-options-and-results)). A commit refused because
    another commit holds the configuration prints
    `Configuration system temporarily locked due to another commit in progress`, which fails the commit even beside a
    warning (the text comes from a public forum post, not from our own capture).
  - **A commit** that worked prints nothing, `WARNING:` lines, or `No configuration changes to commit` when nothing is
    staged (a second identical send is a commit like any other); all three are successes. The prompt of a commit can
    arrive after more than two seconds in a later chunk, so the reply is read to the prompt and an Enter is written
    first. The comment is double-quoted and the CLI runs in a shell, so `"`, `\`, `$`, the backtick, `!` and control
    characters are refused.
  - **`save` is silent on success.** The prompt returns at once and `/config/config.boot` changes; an empty reply or
    one ending in a `Done` line is a success, anything else a `DeviceConfigException`. An Enter is written before
    `save`, so a leftover prompt is not read as its reply. The warning `exit` prints about unsaved changes is no
    evidence either way.
  - **The prompt is repainted after the echo** of a line, up to a few hundred milliseconds later; setup ends the paging
    step at the text of its command, not at a prompt, and then waits for a quiet channel (300 ms), and the reply to `exit` is read to the operational prompt or to the
    refusal (a reply that never ends there is left to the mode check, bounded by 2 s).
  - **A commit running when the session drops** is aborted if it is inside a pre-commit hook and lands if it is inside
    a post-commit hook, so "the commit may still complete on the device" holds only once the change has been applied.
- **Nokia SR Linux (`nokia_srl`).** No enable mode and no paging (`terminal length 0` is a parse error and the output
  is not paged). The prompt has two lines: a context line (`--{ + running }--[  ]--`,
  `--{ * candidate private nettiller-1a2b3c4d5e6f }--[  ]--`; `*` marks uncommitted lines in the candidate, `+` a
  running configuration not saved to the startup configuration, and a device without a startup configuration shows
  `[FACTORY]` in front of them) and `A:admin@host#`. The login phase redraws the prompt with
  cursor movements, so escape sequences are stripped; setup turns off complete-on-space and switches to the plain CLI
  engine (`environment cli-engine type basic`). Use absolute paths in generated commands (`set / ...`,
  `show /version`): from another context a relative path fails with `Parsing error`. The logout is `quit`.
  Configuration mode is a private candidate that belongs to the session
  (`enter candidate private name nettiller-<id>`, left with `enter running`). The unnamed candidate of
  `enter candidate private` is one per account, shared by all of its sessions (verified live), so it is never used:
  lines that another session or another client of the same account stages are not committed, discarded or taken over.
  **The device keeps a candidate with uncommitted lines after its SSH session ended**, so the engine discards
  (`discard stay`) when it enters the mode from outside it, when it leaves it, and after a rejected commit, reading
  the `*` flag of the context line; entering never discards while the session is already in the candidate, so a commit
  that follows staged lines in the same call commits them. If a discard cannot be confirmed the session throws
  `DeviceModeException` before any line is written. A candidate without uncommitted lines is removed by the device
  when its session ends. A connection that is dropped (not closed) while lines are staged leaves its candidate, and
  the device keeps a limited number of candidates (`system configuration max-candidates`, 10 by default): when a
  session cannot enter its own, the driver reads the candidates and the configuration sessions, clears every
  `nettiller-` candidate that no session is on (`tools system configuration candidate <name> clear`) and tries once
  more. `commit stay` succeeds on
  `All changes have been committed.` or `Nothing to commit.`; a rejected commit (`Error in <path>:`,
  `Error: Commit failed`) is a `DeviceConfigException`. `save startup` requires `Saved current running configuration`.
  Only the running datastore can be read (`info from running /`). Every commit comment is refused (the syntax is not
  verified) with a `DeviceUnsupportedException`.
- **FRRouting (`frr`).** `vtysh` starts privileged (no enable mode). The prompt is `host# `, `host(config)# ` or
  `host(config-if)# ` with a trailing space, never abbreviated. Login prints noise before the first prompt (a banner
  with a `>`, a `% Can't open configuration file /etc/frr/vtysh.conf ...` line and the version greeting), so the
  prompt terminator is `#` only and preparation waits for the first `#`. `terminal length 0` is accepted; there is no
  `terminal width` (it prints `% Unknown command`), so none is sent. Verified live on FRR 10.7.1: the rejection texts
  `% Unknown command`, `% Command incomplete`, `% Ambiguous command` and `% Can't find interface` (printed by
  `show interface <missing>`, not by `interface <missing>`), while `% Configuration applied with notes:` /
  `No changes found to be committed!`, printed on every entry of an existing interface, is a note, not a rejection.
  A change a daemon does not take is a rejection too: `% Configuration failed.`, a line starting `% Refusing `, a line
  `<daemon> is not running` and a line starting `Please specify `. There is no commit model and no startup
  configuration: `write memory` writes one file per running daemon, and only the running configuration can be read.
  A daemon that cannot write its file prints a line starting `Can't ` (`Can't backup old configuration file ...`)
  between the `Configuration saved to` lines of the others, and the save fails. A router without a host name prompts
  `(null)# `, which is not read as configuration mode.
- **MikroTik RouterOS 7 (`mikrotik_routeros`).** SSH only: the one key is `mikrotik_routeros`, which has no alias, and
  its description accepts a transport-authenticated login alone. The wording below was captured from a real RouterOS
  7.23.8 (long-term) Cloud Hosted Router running in a container and is replayed by scripted devices. The driver also
  runs against such a router in the live tier (`MikroTikLiveTests`, a ContainerLab node of the image
  `evilfreelancer/docker-routeros@sha256:f8a8...`, one node and no data link,
  [section 13.6](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/integration-tiers.md#136-the-standalone-integration-project-testnettillerintegrationstandalone)): the
  login with the sized login name, the version, the identity and the prompt that follows it, the export and its volatile
  header, `where` listings and the `R` and `X` flags of a bridge and of a VLAN that the rows create, the two shapes of a
  rejected command, the lines after a rejected line, a cancelled command, and the question of a missing argument. The
  workflow and Durable Task lab tiers (`MikroTikContainerLabTests`, [`containerlab/labs.md` section 10.9](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/labs.md#109-the-routeros-node-of-the-workflow-and-durable-task-lab-tiers))
  run the workflows and the orchestrations on the same node: the probe, the commands, a one-line push with its read-back and a rejected line, the
  export hash, and the Port/Down flow on a bridge, a disabled bridge, an EoIP tunnel that never runs and a VLAN that comes up when its bridge is enabled.
  What this entry says beyond those rows rests on the captures. RouterOS 6
  was not captured and is not claimed to work (the detection signature asks for a `7.` version).
  - **Prompt.** One line that carries the account and the identity in brackets: `[admin@CHR] > `. The identity may hold
    spaces (`[admin@my router] > `). In Safe Mode the terminator is `<SAFE> ` (`[admin@CHR] <SAFE> `), and the base
    prompt (the account and the identity) is the same in both modes. The device draws a cursor movement before each
    prompt (`ESC [ 9999 B`), so escape sequences are stripped. A login without the terminal options draws the prompt
    padded and redraws it, so every output line that begins with the prompt is removed. `/system identity set` changes the prompt at once, so
    it is read like a context switch (`PromptSpec.ContextSwitchPattern`): its reply ends at any prompt and the base
    prompt is found again, for a command and for a configuration line. Only the absolute form is recognized
    (`/system identity set`, also with slashes between the words); the same change made through an abbreviation or
    from inside a menu is not. The logout is `/quit`.
  - **The terminal is sized by the login name.** RouterOS ignores the size of the pseudo-terminal and pages a `print`
    by row (24) unless told otherwise. The options after a plus sign in the login name (`admin+ct512w1000h`: no
    colours, no terminal detection, 512 columns, 1000 rows) fix that, so the platform carries them as
    `TerminalSpec.LoginNameSuffix` (`+ct512w1000h`) and the session factory appends them to the account name of a
    connection that opens a shell. A name that already holds a plus sign is sent as it is (the caller chose the
    options), and a connection that opens no shell (a file transfer) is made with the name as configured. There is no
    setup step (no `terminal` command exists): the session reaches the prompt with Enter keys alone. A detection
    session is generic and logs in without the options.
  - **Enter.** The driver ends a line with a carriage return, which is what a terminal sends for the key. A 7.23.8
    router takes a carriage return or a line feed for Enter, and the pair for two of them. A router of 7.17 in a hosted
    lab image showed its first prompt and drew no new one after a line feed; with a line feed the session fails with
    `DevicePromptNotFoundException`. A detection session is generic and ends its lines with a line feed, so name the
    device type for such a router. A host can also give the router the Enter sequence it needs ([Enter sequence](03-options.md#enter-sequence)).
  - **No modes, no commit, no save.** There is no enable mode and no configuration mode: a line takes effect when
    Enter is pressed, and ending the session loses nothing. Commit model `None`: `CommitAfter` and `SaveAfter` are
    refused before anything is sent, by the client and by a session. A send that fails part-way leaves the lines before
    the rejected one on the device (`RetainedLineCount` is the number of lines before it), and the calls that move
    between modes send no command. Safe Mode (Ctrl-X) is not entered or left by the driver. Use absolute paths in
    generated commands (`/interface disable ether1`).
  - **The pager and the question of a missing argument.** At the default terminal a `print` stops after a screenful
    with `-- [Q quit|D dump|right]` and waits for a key; a command that lacks a required argument
    (`/ip address add address=1.2.3.4`) prints the name of the argument and a colon (`interface: `) and waits on that
    line, and the next line written is taken as the value. The session answers neither as a user would: it writes `q`
    after the pager prompt, or Ctrl-C after the question, reads back to the prompt and fails the command
    ([section 4.2](04a-client-and-sessions.md#42-command-options-and-results)). The detection probe and the port-state profile name
    `without-paging` on every `print` they send.
  - **Rejections.** RouterOS reports no code for a rejected command: the reply is a plain line of text with the prompt
    after it (and an exec channel reports exit status 0 for it as well). The driver supplies the pattern
    (`DefaultErrorPattern`), anchored at the start of a line: `bad command name`, `bad parameter`, `no such item`,
    `expected end of command`, `Script Error:` (the end of a command whose question was cancelled), `failure:`,
    `input does not match any value of`, `invalid value for argument` and `not enough permissions (9)` (a write the
    account has no right to; recorded on 7.26rc1); the match runs to the end of the line. The
    same texts reject a `/export` that read as an error. Words inside a line (a comment in an export) are not a
    rejection. The list is that of the captures and may be incomplete.
  - **Configuration.** `/export` is the running configuration; there is no startup configuration
    (`ConfigSource.Startup` fails with `DeviceUnsupportedException` before anything is sent). A log message that the
    router prints into the session while the export runs (`18:57:49 echo: system,error,critical ...`) is left out of
    the configuration; a line of an export never starts with a time, so none of them is. The header comment with
    the date of the export is a volatile line of the family `routeros`, supplied by `AddMikroTikDriver`
    ([section 5](05-configuration-utilities.md#5-configuration-utilities)).
  - **A fresh image.** A fresh image asks a licence question once, at its first interactive login
    (`Do you want to see the software license? [Y/n]:`), and, while its password is empty, a forced password change
    (`Change your password (Ctrl-C to skip)`) at every interactive login. Setting a password removes the password
    change only: with a password set, the first interactive login still stops at the licence question. The driver
    answers neither. An open that ends at the password change (`new password>`) fails at once with
    `DeviceAuthenticationException`, as for an expired password
    ([section 15.2](15-known-limitations.md#152-transport-sessions-and-leases)), and the licence question cannot be a startup question of the description: the Enter that every
    session writes when it opens reaches the question first and answers it with its default (yes), the router starts
    paging the licence text, and a later `n` goes to the pager (checked on a fresh 7.23.8 router). A fresh router has
    to be logged in to once, declining the licence, before NetTiller connects: a lab sets a password through an SSH exec
    request and then makes one interactive login that answers `n`, as the capturing session did for the sized captures. The lab of
    the live tier does exactly this (`RouterOsFirstLogin`, in `NetTiller.TestKit`, which the lab classes of the workflow and Durable Task projects
    use too) before NetTiller connects.
  - **Logins are throttled.** Measured on 7.23.8 in the live tier: the router accepts about twenty SSH logins from one
    address in a short time (the time to open a session climbing from about 1.6 s to about 3.3 s) and then refuses most
    of them like a wrong password, with nothing in its log, accepting about one in ten seconds until it has been idle for
    a while. A caller that opens many sessions in a row sees `DeviceAuthenticationException` for a correct password; the
    live tier retries it for up to 90 seconds. The cause is not known; a higher `max-sessions` of the SSH service and
    disabled connection tracking did not remove it.
  - **Port-down.** The profile reads one interface with `/interface print terse without-paging where name=<name>` and
    changes it with `/interface disable <name>` and `/interface enable <name>`; an interface name that does not exist
    prints nothing ([section 12.7](12-workflows.md#127-port-down-diagnosis-and-remediation-portdown)).
- **Linux (`linux`).** SSH only: the description keeps the default accepted login, transport-authenticated, so Telnet
  is refused. The driver and its file-transfer command set come with `AddLinuxDriver`. See
  [section 7.3](#73-linux-sudo-and-runningconfigcommand).
- **Commit comments.** A comment is refused when it could inject a second command: every platform refuses control
  characters; the refused characters per platform are in the table of [section 8](08-commit-model-safety.md#8-commit-model-safety); Nokia SR
  Linux refuses every comment. The check is made before anything is sent: `DeviceUnsupportedException` through
  `ConfigOptions.CommitAfter` (so no line is staged in a shared candidate or silently discarded), `ArgumentException`
  through `DeviceSession.CommitAsync`. A comment on a platform without a commit model is ignored (`CommitAfter` itself
  is refused there).
- **Vendor commit options are not public.** IOS XR labels and `commit replace`, Junos `and-quit`, and the PAN-OS
  forced and partial commits are implemented in internal option records of the vendor packages (for Junos and PAN-OS
  `JuniperJunosCommitOptions` and `PaloAltoPanosCommitOptions`, with the Junos shell helpers beside them) and are not
  reachable through the public API. The vendor drivers reach the commit engine through the protected static helpers of
  `DeviceDriver` (`CommitWithAsync`, `PlanOf`, `ReadBudget`, `RequireComplete`, `RunDriverAsync`), which any driver of a
  package may use.
  What a caller can request is the `CommitRequest` surface: a comment, a timeout, a trial commit (`ConfirmDelay`, IOS
  XR in seconds and Junos in minutes, rounded up to whole units) and a check (`Check`, Junos only), through
  `DeviceSession.CommitAsync` inside `INetTillerClient.ExecuteAsync`, and `ConfigOptions.CommitAfter` with
  `CommitComment` and `CommitTimeout` through `SendConfigAsync`.
- **Session cost.** A session pays one quiet window for each write of its setup and one for the last read, because
  devices repaint the prompt right after the echo: `TimingSpec.SetupSettle` (200 ms) while it opens,
  `TimingSpec.ModeCheckSettle` (200 ms) in the mode flows and at close; a command pays none (`CommandSettle`, zero). A
  device that is silent after its prompt costs the whole window. An IOS-shaped setup (Enter, width, paging, Enter)
  costs 800 ms, pinned by `SetupQuietWindowTests`. `SetupWindowBudgetTests` pins the cost of every platform of the
  catalogue of scripted devices on the fake clock (open, first command, enter and leave the configuration mode, close),
  so a change that adds a window to a platform fails there. The budgets for opening a session, in milliseconds, are
  `generic` 0, `linux` and `mikrotik_routeros` 400 (the RouterOS figure is derived from the shape of its session, a one-line prompt and no setup step, and was not measured on a device), `frr` 600, `cisco_ios`, `cisco_nxos`, `arista_eos`, `cisco_xr`, `nokia_srl`, `huawei` and
  `huawei_vrpv8` 800, `vyos` 900, `paloalto_panos` 1000, `juniper_junos` 1200, `fortinet` 1600, `cisco_asa` 2000 (the
  longest preparation) and, over Telnet, `cisco_ios` 1200 and `generic` 0. The explicit performance test
  `SessionSetupLatencyTests` measures the same flows against the scripted devices on the real clock (network and device
  think time excluded); a normal run lists it as not run. The close costs no window when the session knows the base
  mode: the last read ended at the whole prompt of the platform, nothing was written, read or received since, no read of
  the session failed or ran out of time, less than one `ModeCheckSettle` passed, and the prompt shows the user or the
  privileged mode; the logout is then written at once. The close asks with an Enter and pays one window (about 200 ms)
  after idle time, after a failure, after raw access, after a command on `nokia_srl` (its mode is in a line above the
  prompt) and right after the open of `vyos`; the close of `fortinet` costs 600 ms (its own cleanup), that of `generic`
  none. Entering and leaving configuration mode costs two windows each (400 ms) on `cisco_ios`, `cisco_nxos`, `frr` and
  `huawei`, which take the mode from the prompt that ends the reply (`PromptSpec.TrustsReplyPrompt`, read with a
  mode-check window; a configuration set reads the prompt back with an Enter before its first line, at no window), and
  `arista_eos` leaves in two and enters in three; the other Cisco-style, Junos, PAN-OS, VyOS and Huawei platforms cost
  three windows each (600 ms), and `linux` 1.0 s to enter and 0.8 s to leave, where the privilege change finds the base
  prompt again. A close in configuration mode costs two windows on the five that trust the reply prompt with a one-line
  prompt (`cisco_ios`, `cisco_nxos`, `arista_eos`, `frr`, `huawei`). A live node adds its own connect and think time to
  these figures. A pool or a leased session ([section 4.6](04c-sessions-and-governance.md#46-open-sessions-leases-and-capabilities),
  [section 4.7](04c-sessions-and-governance.md#47-connect-retry-and-the-session-pool)) amortizes these costs.

### 7.2 Enable secrets

Five platforms have an enable mode: `linux` (`sudo -s`), the IOS family, `cisco_nxos`, `arista_eos` and `cisco_asa`
(`enable`). A secret set on any other platform is ignored.

- **When the client enters it.** After the connection is open, for `SendCommandAsync`, `SendCommandsAsync`,
  `SendConfigAsync`, `GetConfigAsync`, `TransferFileAsync`, `ExecuteAsync` and `OpenAsync`
  (`DeviceOpenOptions.Enable`, default `true`), when the resolved credentials carry a non-empty secret and the driver
  supports an enable mode. It is not entered for `TestConnectionAsync` or `DetectDeviceTypeAsync`.
- **How.** The engine sends the enable command and reads up to the anchored secret pattern or the privileged prompt.
  It types the secret **once**, and only when the pattern matched; trailing white space of the secret is removed
  before it is typed (a login password is typed as configured). The mode is then checked from the prompt.
- **A wrong secret** raises `DeviceModeException` with `Kind = DeviceModeKind.Enable`: the device asked again, or the
  prompt is not privileged. It is deterministic and non-retriable (`FailureKind` `AuthenticationFailed`,
  `DeviceStateImpact.None`, `[NT:AuthFailed]` in the workflow steps): a retry cannot fix it and could lock the account.
  When the device asks again, the session first leaves the question with the interrupt sequence of the terminal
  (`TerminalSpec.InterruptSequence`, Ctrl-C by default), so that the next command is not typed into it. When no prompt
  comes back, the session writes nothing more: later operations on it fail with a `DeviceConnectionException`, and it is
  closed without a logout.
  This includes the ASA, where the privileged mode is reached during preparation, so a probe reports it
  (`DeviceProbeResult.ErrorKind` is `DeviceModeException`) and a command throws it. When the device neither asks again
  nor shows a prompt, the wait ends as a `DeviceReadTimeoutException`.
- **No enable password on the device.** An ASA without one answers `enable` with
  `The enable password is not set.  Please set it now.` and asks `Enter  Password:`. The secret would become the new
  password, so neither it nor the Enter key is typed (`EnableSpec.NoticePattern`): the session leaves the question as
  after a refused secret and raises `DeviceModeException` with `Kind = DeviceModeKind.Enable`, whose message says that
  no enable password is set. This holds at open and for a later request.
- **A missing secret** raises nothing at connect: the client does not try to enter enable mode, so a login that lands
  in user mode stays there and the commands that need privilege are rejected by the device (`GetConfigAsync` reports
  that as a `DeviceConfigException` that points at the enable secret instead of storing the rejection as a snapshot,
  [section 4.3](04a-client-and-sessions.md#43-configuration-snapshots)). A flow that needs the secret and meets its question anyway (a
  configuration send on `linux` runs `sudo -s`) throws a `DeviceAuthenticationException` ("the device asked for the
  enable secret, but none is configured") and types nothing: it leaves the question with the interrupt sequence, as
  after a refused secret. A configuration send that cannot reach the configuration
  mode from user mode fails with `DeviceModeException` and `Kind = DeviceModeKind.Config`, which maps to
  `[NT:ConfigRejected]`.

### 7.3 Linux, sudo and `RunningConfigCommand`

The `linux` driver (`AddLinuxDriver`, package `NetTiller.Drivers.Linux`) treats the shell as the CLI; "enable" and
"configuration mode" both mean root. With a `PrivilegedModeSecret` the client elevates with `sudo -s`, answering the password request
with the secret (the sudo password), so **every session that carries a secret runs as root**; without a secret it stays
the login user. A wrong sudo password, or a user that may not use sudo, fails with `DeviceModeException` (`Kind =
Enable`, not retriable), because sudo asks again or the prompt stays a user prompt. When sudo asks again, the session
leaves the question with Ctrl-C, so the secret is still typed once. A login as `root` never leaves its
shell: a configuration send neither enters nor leaves a mode, and the close only logs out. Otherwise the close leaves
the root shell (`exit`) and then logs out. A shell has no save and no commit model, and no error pattern: `SaveAfter`
and `CommitAfter` are refused before connecting, and a rejected command is detected only through
`ConfigOptions.ErrorPattern`. Verified live on an OpenSSH container: the elevation works on every new connection (the
first sudo prints a lecture), and without a secret the session stays the login user.

A user prompt ends in `$` and a root prompt in `#`. A `#` that nothing but blanks precede counts only at the start of a
line, so the first-sudo lecture line `    #1) Respect the privacy of others.` cut mid-buffer is not mistaken for a root
prompt. The password request is a last line that mentions `password`, in any letter case, and ends in a colon, so neither
the lecture line "the password you type will not be visible" nor an earlier notice that ends in a colon makes the session
type the secret ahead of the request.

A Linux host has no configuration command by default: `GetConfigAsync` for either source fails with
`DeviceUnsupportedException` before connecting. Either pass `ConfigRetrievalOptions.Command` per call, or set one on the
driver with `UpdateLinuxDriver`. The command serves `ConfigSource.Running` only:

```csharp
services.AddNetTiller("NetTiller")
    .UseSshProtocol("NetTiller:Ssh")
    .ConfigureDrivers(static drivers => drivers
        .AddLinuxDriver()   // or AddLinuxDrivers() / AddDefaultDrivers()
        .UpdateLinuxDriver(static options => options.RunningConfigCommand = "cat /etc/ssh/sshd_config"));
```

`LinuxDriverOptions.RunningConfigCommand` is validated at assignment: a blank value, a line break or any control
character (a tab included) throws an `ArgumentException` whose message never quotes the value, before anything is
changed; surrounding white space is trimmed, and `null` (the default) means no command. The options of every call start
from their defaults, so a second `UpdateLinuxDriver` replaces what the first set, and a call on a drivers scope that
does not hold the Linux driver is a start-up problem: add the driver first. The command runs in the current shell, as
root when a secret is configured. A host that only calls `AddNetTillerSteps` still calls
`services.AddNetTiller(...).ConfigureDrivers(...)` separately; the customization applies to the one registry every domain
shares, the workflow steps included.

### 7.4 Experimental drivers

The assembly of the experimental package carries .NET's `[Experimental]` attribute, with a diagnostic id of its own:

| Package | Diagnostic id |
|---|---|
| `GoldBull.NetTiller.Drivers.Huawei` | `GBNP0001` |

Code that uses a type of it, for example a driver verb or a template verb, gets the id as a compile **error**
until the project opts in. A `using` directive alone raises nothing. Opt in for a whole project:

```xml
<PropertyGroup>
	<!-- The Huawei drivers are experimental; this project accepts that. -->
	<NoWarn>$(NoWarn);GBNP0001</NoWarn>
</PropertyGroup>
```

or for one place in the code:

```csharp
#pragma warning disable GBNP0001 // The Huawei drivers are experimental.
drivers.AddHuaweiDrivers();
#pragma warning restore GBNP0001
```

To keep the reminder in the build without failing it, list the id in `WarningsNotAsErrors` instead: it is then
reported as a warning.

**The umbrella package leaves it out.** `AddDefaultDrivers` and `AddDefaultTemplates` of
`GoldBull.NetTiller.Drivers` do not add the package: no `huawei`, `huawei_vrp` or `huawei_vrpv8` driver, detection
signature or template pack. The umbrella still references the package, so a host adds it next to the default ones, with
the verbs of the package, and opts in there:

```csharp
#pragma warning disable GBNP0001 // This host accepts the experimental platforms.
services.AddNetTiller("NetTiller")
    .ConfigureDrivers(static drivers => drivers
        .AddDefaultDrivers()
        .AddHuaweiDrivers())
    .UseTextExtractTemplates(static templates => templates
        .AddDefaultTemplates()
        .AddHuaweiTemplates());
#pragma warning restore GBNP0001
```

A pack added this way is an explicit claim of its platform, not a pack of a group, so two template engines that both
hold it stop the host from starting ([the template engine seam](02-projects-and-packages.md#the-seams)). A device type
given as text (`"huawei"`) raises no diagnostic; without the verb above it is refused as
unsupported.
