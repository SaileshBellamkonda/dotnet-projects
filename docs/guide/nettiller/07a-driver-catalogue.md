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
  3 keys of the generic platform and `endpoint_only`, and with every vendor driver added there are 25. A key names a platform and never a
  protocol, so a base type followed by a protocol suffix (`_ssh` or `_telnet`) is an unsupported device type.
- The protocol of a call is the one the credential domain selected (`UseSshProtocol`, `UseTelnetProtocol`), and the
  platform has to accept its **login style**: `PlatformDescriptor.AcceptedLogins`, a list of `TransportLoginStyle`
  values whose default is `[TransportAuthenticated]`, must hold the style of the protocol. SSH is
  `TransportAuthenticated`; Telnet is `InBandDialog` (the login is a dialog in the session). A platform that does not
  accept the style is refused, and so is a domain that selected no protocol (both `DeviceUnsupportedException` with a
  fixed text, [section 2](02b-seams-and-a-host.md#a-host-end-to-end)). Every platform accepts a transport-authenticated login; `generic`, the
  Cisco IOS family, `cisco_xr`, `cisco_nxos`, `arista_eos`, `huawei`, `paloalto_panos` and `juniper_junos` accept the
  in-band dialog as well. `cisco_ios` therefore connects over SSH on port 22 in a domain that selected SSH and over
  Telnet on port 23 in a domain that selected Telnet (the port rule is in [section 1.3](01-standalone-use.md#13-using-the-client)), and
  `TelnetOptions.Allow` stays the only cleartext gate.
- The two protocols of the testing package, `replay` and `fake`, are `TransportAuthenticated` as well (no user name
  required, no declared secret kind, no file channel, no connection without a shell, nominal port 22, telemetry names
  `replay` and `fake`), so they stand in for a device on every driver (section 13 of `docs/dev/nettiller/testing.md`).
- A driver is added with `IDriversBuilder.Add(owner, new DriverDefinition(group, descriptor, factory))` inside a
  `ConfigureDrivers` callback ([section 14](14-adding-a-platform.md#14-adding-a-driver)), or with the verb of a vendor package
  ([Vendor packages](#vendor-packages)); it is registered under the name of its description and
  under each alias, exactly the keys it gives and no variant of them. `AddAlias(alias, existing)` registers `alias` on the
  registration of `existing`; `RemoveDriver(key)` removes the key and everything attached to it. A key that another owner
  holds is a problem of the feature log and the driver is not added (`Add` changes nothing else; a vendor verb still puts
  its other data in force, see [Vendor packages](#vendor-packages)). Template packs are not attached to a driver: a pack stays
  added, and a lookup by platform and command skips it for a platform that no registered driver lists
  ([template packs](04b-parsing-templates.md#template-packs)).
- The keys of a platform are derived from its descriptor: its name and every alias. `DefaultDriverKeysTests` fails the
  build when the keys of the built-in set and the descriptors drift apart.
- `DeviceDriverRegistry.TryGetPlatform(deviceType, out platform)` returns the immutable `PlatformDescriptor` of a device
  type without creating a driver for every call: the registration builds its driver once, on the first lookup, and keeps
  the descriptor (the keys of one registration share it). It answers every registered key and nothing else: a name with
  a protocol suffix names no platform. It is a lookup of data, not a check that a session can be opened (that is the
  accepted login styles against the protocol of the credential domain), and it is the one public read of the data of a
  platform: the descriptor a driver holds is internal to the engine (and protected for its subclasses), and the registry
  answers the merged descriptor with the extensions attached to the platform (platform extensions in
  [The feature model](02a-layering-and-feature-model.md#the-feature-model)). The data of a use case built on NetTiller is read from there and not from the
  core: the port-state profile that applies to a key is read with `registry.GetPortStateProfile(deviceType)` of
  `NetTiller.Profiles` ([The profiles package](02c-third-party-package-and-standalone-guarantee.md#the-profiles-package)), which returns `null` when the platform has none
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
**platform** is one registered `PlatformDescriptor`. `NetTiller.Core` ships **two platforms**, `generic` and
`endpoint_only` (a device without a shell), so `AddNetTiller()` alone resolves 4 device-type keys and **detects nothing**: every detection signature belongs to a
vendor platform. With every driver added (`AddDefaultDrivers()` of the `NetTiller.Drivers` package, then `AddHuaweiDrivers()` for
the experimental platforms that it leaves out, [section 7.4](07b-platform-notes-and-experimental-drivers.md#74-experimental-drivers)) the registry has
**17 platforms**, 17 driver classes (`generic`, `generic_termserver` and `terminal_server` share one descriptor;
`huawei` and `huawei_vrpv8` are two descriptors) and **25 device-type keys**, the names and aliases of the platforms.
`AddDefaultDrivers()` alone gives 15 platforms and 22 keys. SSH reaches all of them but `endpoint_only`; 14 of the keys (8 platforms) accept the in-band dialog login, and so Telnet, as well. In the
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

**Experimental** (`huawei`, `huawei_vrpv8`): the commands and the expected device output come from documentation and scripted simulators and have not been verified on a real device.
[What ends the status](07b-platform-notes-and-experimental-drivers.md#74-experimental-drivers) is a lab capture.
Their package does not compile into a project until it opts in: [section 7.4](07b-platform-notes-and-experimental-drivers.md#74-experimental-drivers).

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
  workflow and Durable Task integration projects, see [the ContainerLab guide](../containerlab/index.md)); the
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
  `linux` declare none (a shell's replies vary too much to bind), so a configuration send to them with no
  `ConfigOptions.ErrorPattern` is refused before anything is written. `fortinet` and `mikrotik_routeros` keep their
  pattern for a configuration line
  in the driver (`DefaultErrorPattern`; the descriptor of RouterOS has no configuration part to scope it to). A request
  `ErrorPattern` always wins; an explicit empty string turns detection off, which is also the way to accept a platform without a default.
- **Detection signatures.** The probes of device type detection ([section 4.5](04d-structured-chain-and-detection.md#45-device-type-detection)); `generic`
  has none and is never detected.

**Telnet and the Telnet gate.** A credential domain that selected Telnet reaches a device type whose platform accepts
the in-band dialog login (14 of the 25 keys with every driver added) over the transport named `telnet`, which the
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
`Unsupported` failure, [section 11.4](11b-conventions-failures-and-options.md#114-failure-taxonomy)).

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

`NetTiller.Core` ships the generic driver, in the group `Generic`, which is protected from removal, and that of
`endpoint_only`, in the group `EndpointOnly`, which a host can remove. Every other
platform comes from one of 11 vendor packages `GoldBull.NetTiller.Drivers.<Vendor>`, each with verbs on
`IDriversBuilder` that are called inside `ConfigureDrivers`. The umbrella package `GoldBull.NetTiller.Drivers` holds no
driver of its own: `AddDefaultDrivers` adds the drivers of the 10 packages that are not experimental (`RemoveDefaultDrivers` removes them;
`Huawei` is added with its own verbs, [section 7.4](07b-platform-notes-and-experimental-drivers.md#74-experimental-drivers)) and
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
  ([section 7.3](07b-platform-notes-and-experimental-drivers.md#73-linux-sudo-and-runningconfigcommand)), `UpdateJuniperDriver` and `UpdatePaloAltoDriver`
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
  packages in [section 4.4](04b-parsing-templates.md#44-parsing-structured-output). The rows that mask secrets are built into `NetTiller.Core`
  and are in force whether or not a driver is registered.

### 7.1 Platform notes and quirks

Moved to [Driver catalogue: platform notes, secrets, Linux and experimental drivers](07b-platform-notes-and-experimental-drivers.md#71-platform-notes-and-quirks).

### 7.2 Enable secrets

Moved to [Driver catalogue: platform notes, secrets, Linux and experimental drivers](07b-platform-notes-and-experimental-drivers.md#72-enable-secrets).

### 7.3 Linux, sudo and `RunningConfigCommand`

Moved to [Driver catalogue: platform notes, secrets, Linux and experimental drivers](07b-platform-notes-and-experimental-drivers.md#73-linux-sudo-and-runningconfigcommand).

### 7.4 Experimental drivers

Moved to [Driver catalogue: platform notes, secrets, Linux and experimental drivers](07b-platform-notes-and-experimental-drivers.md#74-experimental-drivers).
