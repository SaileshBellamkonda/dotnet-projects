# ContainerLab — labs

### 10.7 Mixed-NOS labs (Part M)

`MixedContainerLabTests` drives **one lab of several vendors through one NetTiller worker host**: the real `Fleet/*`,
`Config/*`, `Device/*` and `Port/Down` workflows reach Nokia SR Linux, FRRouting, two Linux hosts and, when its image
can be had, VyOS in the same run, each device through its own driver and its own credential domain. It is one partial
test class (`MixedContainerLabTests.cs` and the parts `.Backup.cs`, `.Push.cs`, `.Link.cs`, `.Bgp.cs`, `.Traffic.cs`
and `.Changes.cs`) over one lab fixture, `MixedLab`, because the tests share the deployed devices; a new Part M test is
added as another part of the class, not as a class with a lab of its own. `MixedAddressing` and `MixedLinks` hold the
per-vendor helpers, and `LinkFaultWorkflow` is the test-only parent of the link tests. The hermetic `MixedLabTests` pin
the node and link tables (every end inside its subnet, no address twice, no overlap with each other, the loopbacks or
the management range, each credential set keyed once), a lab without the VyOS image, and the connection-override
switch of a domain.

**Status.** Every case of the class passed in one run on a fresh lab with VyOS, on the reference dev box, with an earlier
state of the code. No run of the class on the code as it stands is recorded here.

#### What the mixed lab is

```
  h1 --eth1-- L1 --e1-1-- srl --e1-2-- L2 --eth1-- frr --eth2-- L3 --eth1-- h2
                                                    frr --eth3-- L4 --eth1-- vyos    (only with the VyOS image)
```

| Node | Image and kind | Device type, service key | SSH (container port) | Loopback | BGP AS |
|---|---|---|---|---|---|
| `h1`, `h2` | OpenSSH Linux host (`linux`), `NET_ADMIN` | `linux`, `linux` | 2222 | none | none |
| `srl` | SR Linux (`nokia_srlinux`) | `nokia_srl`, `srl` | 22 | `10.255.0.2` (`lo0`) | 65002 |
| `frr` | FRRouting (`linux` kind) | `frr`, `frr` | 22 | `10.255.0.3` (`lo`) | 65003 |
| `vyos` | VyOS (`vyosnetworks_vyos`), only when the image resolves | `vyos`, `vyos` | 22 | `10.255.0.4` (`lo`) | 65004 |

| Link | Ends (topology interface; the CLI name where it differs) | Subnet | Addresses |
|---|---|---|---|
| `L1` | `h1:eth1` - `srl:e1-1` (`ethernet-1/1`) | `192.168.1.0/24` | h1 `.10`, srl `.1` |
| `L2` | `srl:e1-2` (`ethernet-1/2`) - `frr:eth1` | `10.0.23.0/30` | srl `.1`, frr `.2` |
| `L3` | `frr:eth2` - `h2:eth1` | `10.0.34.0/30` | frr `.1`, h2 `.2` |
| `L4` | `frr:eth3` - `vyos:eth1` | `10.0.35.0/30` | frr `.1`, vyos `.2` (only with VyOS) |

None of the subnets overlaps containerlab's management network. The far end of the line is two nodes, so that one lab
serves both sets of tests: `h2` (Linux, free images only) on `L3` and `vyos` on a link `L4` of its own to a spare port of
`frr`.

**VyOS is optional.** The fixture resolves the image without skipping the class
(`ClabLabs.ResolveVyosImageAsync(CancellationToken)` would skip every test): when the registry denies or does not know
it, `HasVyos` is false, the lab has no `vyos` node and no `L4`, and a test that needs VyOS calls `RequireVyos()` and is
skipped. A malformed override, any other pull error, or an image that is present but does not boot **fails** the
fixture, as in [section 11.2](testing.md#112-skip-vs-fail-discipline). Adding the VyOS node switches the **whole lab's**
management network to IPv6-auto (a requirement of the kind), and `Lab_RecordsTheImageThatRanAndWhatTheDeployCost`
records the image id and digest, because `:latest` moves. Without the image three cases skip: the VyOS row of the
redaction theory, the VyOS link test and the VyOS BGP test; the other tests that have a VyOS part run on four
nodes.

**Class setup** (`PrepareAsync`, before any test). FRR gets its default route and `admin` password back
(`PrepareFrrAsync`); every SSH port is awaited; each Linux host gets a seeded configuration file
(`/var/tmp/nt-running.conf`, what the `linux` driver's running-configuration command `cat /var/tmp/nt-running.conf`
reads) and a `show` shim (`/usr/local/bin/show` prints `mixed-lab-linux-host <host> <arguments>`, so `show version`
works on every device); the ed25519 host key of every node is read inside the node; and every link and loopback is
**addressed with the vendor's own means**, then awaited until it has carrier. Linux hosts use `ip addr`; SR Linux an
`sr_cli` script run as `admin` (subinterface `0` with an IPv4 address on each linked port and on `lo0`, all in the
default network instance); FRR one `vtysh` call (the running configuration only, nothing is written to disk); VyOS a
NetTiller client commit (`MixedVyosClient`), because it has no exec oracle for writing. The addresses stay for the whole
class, so a test starts from links that are up and a baseline configuration that is stable.

**FRR runs only `zebra`, `staticd` and `mgmtd`.** A BGP test starts `bgpd` first
(`MixedAddressing.EnableFrrDaemonAsync`: `/usr/lib/frr/bgpd -d -F traditional -A 127.0.0.1`, then a wait for its `vtysh`
socket). It is started by hand beside `watchfrr`, so nothing restarts and the addresses are kept; it is not supervised
and is gone with the lab.

#### Credential domains and the multi-domain host

One NetTiller credential domain is needed per credential **set**, not per device type, and each target (`DeviceTargetV2`)
carries its own host, port, device type and service key, so one workflow run reaches four different drivers.
`MixedLab.StartHostAsync` starts the worker host with every domain of the lab, the `linux` running-configuration command
and any test-only workflow (`NetTillerWorkerHost.StartAsync(domains, extraWorkflows, linuxRunningConfigCommand)`,
[section 10.2](integration-tier.md#102-the-workflow-host)). Every node is reached through the same helper host with its own Docker-assigned
port, so a host-key pin is `host:port`.

| Service key | Credentials | Notes |
|---|---|---|
| `linux` | user `nt`, a generated password that is also the `sudo` secret | Both hosts; `Strict` host-key pins for both (`host:port`), since a pin keyed by host alone could not tell them apart. With a sudo secret the `linux` driver runs `sudo -s` first |
| `srl` | `admin` / `NokiaSrl1!` | Any host key is accepted unless the router domains are pinned |
| `frr` | `admin` / a generated password (letters and digits) | 30 s read timeout |
| `vyos` | `admin` / `admin` | 90 s read timeout; `ScannedSecrets = []` (the password is part of ordinary output) |
| `locked` | the FRR node and credentials | Added only by the override test: `AllowRequestConnectionOverride = false` |

`MixedLab.Domains(lab, pinRouters)` leaves the router domains accepting any key by default, which is what lets a request
sent through the **wrong** domain reach the login and fail as `AuthFailed`; with `pinRouters: true` every router domain
is `Strict` with a `host:port` pin of its own router, and the same mistake is refused one step earlier. The host's
secrecy scan covers the passwords of every domain except VyOS's, so the VyOS tests look for their own distinctive
secrets by hand.

`Fleet/Push` and `Fleet/RunCommands` carry **one** spec or one `ConfigChangeV2` to every target of a fleet, and no
single change is valid on both SR Linux (`set / ...`) and VyOS (`set ...`). A mixed network is therefore pushed as **one
fleet per vendor, side by side** (the Push group, different devices, so no device sees two sessions), and the one run across all
vendors uses a command every device answers, `show version` (the RunCommands group). `Fleet/Backup` is natively mixed: each driver supplies
its own configuration command.

#### Independent oracles

A test never asks the driver it is testing whether the driver worked. Each node is read, and restored after a failure,
with its own tool through `ExecAsync`:

| Node | Oracle | Notes |
|---|---|---|
| Linux hosts | `sh -c "..."` (`ip -o link show`, `ip -4 route`, `cat`) | The quoting rules of [section 7](../../guide/containerlab/index.md#7-netem-and-exec): no double quote, backslash or `$(...)` inside a script |
| SR Linux | A read: `sr_cli "<command>"` as `root` (the running and state datastores look the same to every user). A write, or anything about the candidate: an `sr_cli` script in a file, run as `su admin -s /bin/bash -c 'sr_cli < file'` | The private candidate belongs to the **account**: as `root` the lines would land in `private-root`, and NetTiller logs in as `admin`. Script lines are limited to plain words, digits, spaces and `/ _ . : -` |
| FRR | `vtysh -c "<command>"` as `root`, one `-c` per configuration line after `configure terminal` | The `vtysh.conf` complaint goes to stderr |
| VyOS | `/opt/vyatta/bin/vyatta-op-cmd-wrapper <command>` as `root`, for example `show configuration commands` (the set-format running configuration, nothing masked) | Read-only, and much cheaper than a NetTiller session. Writes go through `MixedVyosClient`, a NetTiller client in a DI container of its own (same `vyos` driver) |

#### The tests

The first column names the test group of each test (the part of its method name before the underscore, or the `LinkFault_*` family). Whichever test runs first also pays for the deploy and the class setup.

| Group | Test method (`MixedContainerLabTests`) | What it proves |
|---|---|---|
| Lab | `Lab_RecordsTheImageThatRanAndWhatTheDeployCost` | Writes the image digest and the deploy and setup cost to the run log; the node list matches `HasVyos` |
| Lab | `Lab_EveryLinkIsAddressedAsDocumentedAndAnswersAPingFromTheOtherSide` | From each Linux host and from FRR, the address of the node on the other end of every link answers a ping; the SR Linux, FRR and VyOS configurations hold their loopbacks |
| Lab | `Lab_EnablingTheFrrBgpDaemon_LetsVtyshConfigureBgpAndKeepsTheAddresses` | `bgpd` can be started beside the running daemons; `router bgp` is accepted, the addresses stay, and removing it gives back the original running configuration |
| Backup | `FleetBackup_BackToBackRuns_AreStableForEveryVendorAndTheNormalizerRemovesNothingButTheFrrBanner` | Back-to-back `Fleet/Backup` runs give identical hashes on every vendor (no volatile line reaches the hash); the normalizer removes no line of the SR Linux and VyOS text and only `Building configuration...` from FRR's |
| Backup | `FleetBackup_ChangeOnEachVendorInTurn_MarksOnlyThatEntryChangedAndTheRestorationBringsTheBaselineBack` | One push per vendor changes only that device's hash; the device itself shows the change and shows it gone after the removal; the whole fleet returns to its baseline hashes |
| Backup | `ConfigBackup_IncludeText_RedactsTheSecretsOfEachVendor` (theory: `srl`, `frr`, `h1`, `vyos`) | Secrets that really are in the device (read back with the vendor's own tool) are neither in the backup text nor in any history, input, output or status of the run; nothing planted is left |
| LinkFault | the `LinkFault_*` tests (below) | Cross-vendor cause and effect: `Port/Down` restores or reports `StillDown` |
| Bgp | `Bgp_SrlAndFrrPushedTogether_ConvergeAndAllBgpConfigurationIsRemovedAfterwards` | eBGP over `L2` established, verified by polling each device, then removed; both configurations byte-identical to before |
| Bgp | `Bgp_WrongPeerAs_NeverEstablishesSoBothSidesRollBackAndLeaveNoBgpBehind` | A wrong peer AS never establishes: both sides `RolledBack` with `VerifyFailed`, the rollback ran, the neighbour is gone |
| Bgp | `Bgp_VyosAndFrrPushedTogether_ConvergeAndAllBgpConfigurationIsRemovedAfterwards` | The same over `L4`, with VyOS as the second router |
| Traffic | `Traffic_StaticRoutesOnEveryHop_LetHostOnePingHostTwoAndTheirRemovalStopsIt` | Four static routes pushed by NetTiller make `h1` reach `h2` through both routers; their removal stops it |
| Traffic | `Traffic_PingFailsWhileTheMiddleLinkIsDisabledAndWorksAgainAfterPortDownRestoresIt` | The same ping fails while the middle link is provably down and works again after `Port/Down` restores it |
| Reachability | `WaitUntilReachable_EveryNodeOfTheMixedLab_LogsInWithItsOwnDriverAndReportsItsOwnIdentity` | Each node logs in with its own driver and reports its own device type, prompt, server banner and ed25519 fingerprint (read inside the node); a distinct prompt per node; one probe each, no timer |
| Reachability | `WaitUntilReachable_WrongServiceKey_FailsWithAuthFailedAtOnce` | A request through another device's domain ends `AuthFailed` after one probe (non-retriable) although the wait was allowed far longer; SR Linux's shared `admin` is deliberately not the target |
| Reachability | `WaitUntilReachable_WithStrictPinsOnEveryDomain_ReachesEveryNodeAndRefusesAnotherDomainsRequest` | The pins match what SSH.NET negotiates with all three routers, and the same mistake now ends `HostKeyRejected` before any password is sent |
| Reachability | `WaitUntilReachable_DomainWithOverridesOff_ServesOnlyItsOwnDeviceAndRefusesTheRestBeforeAnyLogin` | A domain with overrides off serves its own device and refuses another type, another port, or a host on no network (`203.0.113.1`) as `Unsupported`, before any connection attempt |
| Push | `FleetPush_OneFleetPerVendorRunningSideBySide_EachAppliesItsOwnChangeAndRemovesItAfterwards` | One fleet per vendor (SR Linux and VyOS commit; FRR and the two Linux hosts do not; four fleets with VyOS, three without) run at once, the Linux fleet canary first; each device shows its own change, then shows it gone |
| RunCommands | `FleetRunCommands_ShowVersionOnEveryVendor_EachEntryHoldsItsOwnDevicesOutputAndPrompt` | One `show version` spec reaches every device of the lab; each entry holds its own device's output (matched against its vendor's marker and none of the others') and prompt |

The Backup redaction theory plants a secret per vendor and removes it afterwards: SR Linux needs none, its default
configuration carries distinct `$y$` and `$aes1$` secrets; FRR gets a `password` and an `enable password`; a Linux host
gets an SNMP community, a hash and a password in its configuration file; VyOS gets an SNMP community and a trap
community. `Fleet/Backup` returns text only with `IncludeText` and for a short list (each entry otherwise holds hashes and a changed flag,
[`nettiller/12a-catalogue-replay-and-push-flow.md` section 12.1](../../guide/nettiller/12a-catalogue-replay-and-push-flow.md#121-catalogue)), which is why redaction is asserted through a single
`Config/Backup` with `IncludeText`. VyOS `show version` prints no host name, so the prompt is the one discriminator all
four drivers share in the RunCommands group.

#### Cross-vendor link cause and effect

The LinkFault group asks a question no single-vendor lab can: when one vendor's NetTiller-pushed change takes a port down, does the
**other** vendor's `Port/Down` see it, bounce its own end and end `Restored`? A sequential test cannot ask it. Pushing
the cause and then running `Port/Down` on the other device gives `StillDown` (the cause is still disabled for the whole
recovery window) or, if the cause is put back first, `AlreadyUp`; the recovery has to happen **during** the bounce.

`LinkFaultWorkflow` (`NetTillerTest/LinkFault`, registered through `extraWorkflows`; test-only) is the parent that makes
that happen. It schedules the real `NetTiller/Config/Push` and `NetTiller/Port/Down` workflows by name, with fixed child
instance ids derived from its own, as `PortDownWorkflow` schedules its own pushes. Its body is deterministic (durable
timers only), and only devices that are different overlap, so no device sees two sessions at once.

1. Push "disable the port" on the **cause** (device A), so that B, on the other end of the link, loses carrier.
2. Diagnose B with `Port/Down` (diagnose only), repeating up to five times on 2 s durable timers until it reports
   `OperDown` (the carrier loss of some vendors lags the cause's commit).
3. `Task.WhenAll` of two things: `Port/Down` **with remediation** on B (no hold-down, one bounce, a 20 s bounce delay, a
   60 s recovery window, a 5 s stabilization period), and, on the other device, A waiting for an external `restore`
   event with `ReceiveEvent<string>`, raced against a 240 s durable timer and cancelled when the event wins, before it
   pushes "enable the port".

The test thread raises `restore` with `NetTillerWorkerHost.RaiseEventAsync` only once B's **shutdown push has finished**
(the history of B's `Port/Down` child shows one finished `NetTiller/Config/Push`) and after it has asserted, with each
device's own tool, that both ends are administratively disabled and that the cause has no carrier. A fixed timer could
not know when B's first push is done, and an A that came back before B's first status read would turn the whole run
into `AlreadyUp`. A comes back during B's bounce delay, B's recovery poll sees the carrier, and the run ends `Restored`.
The timer race also means a test that never raises the event still ends and leaves the lab whole, and because
`ReceiveEvent<T>` buffers an event that arrives before the wait starts, an early event is not lost.

Every `Restored` row asserts `BounceAttempts = 1`, the final state `Up` and no operator needed; that the enable push
appears in the parent's history **after** the external event; that both ends are enabled with carrier, read with the
vendors' own tools; and that both nodes' configurations are byte-identical to the snapshots taken before the run. A
Linux effect device needs an allow pattern (`^eth1$`) because the `linux` profile bounces nothing without one, and a
Linux change needs an `ErrorPattern`, because the `linux` driver has none. The `StillDown` variant never raises the
event: the cause stays disabled, a short bounce (3 s delay, 10 s window) ends `StillDown` after one real bounce with B's
port **enabled** and without carrier, and the test enables the cause itself with the vendor's own tool.

#### Carrier effects observed

The effect each `LinkFault_*` test is written against, as observed on the real images. Every
pair is exercised in both directions except FRR and VyOS (see below the table). "Cause" is the device whose port is
administratively disabled; "effect" is the device on the other end, which bounces its own end.

| Link | Cause (change) | Effect, and what it reports |
|---|---|---|
| `L3` | FRR `eth2`: `shutdown` | `h2`: `NO-CARRIER` on `eth1`; `Restored` |
| `L3` | `h2` `eth1`: `ip link set dev eth1 down` | FRR `eth2`: `line protocol is down`; `Restored` |
| `L2` | SR Linux `ethernet-1/2`: `admin-state disable` (committed) | FRR `eth1`: `line protocol is down`; `Restored` |
| `L2` | FRR `eth1`: `shutdown` | SR Linux `ethernet-1/2`: still enabled, `oper-state down`, reason `lower-layer-down`; `Restored` |
| `L1` | SR Linux `ethernet-1/1`: `admin-state disable` | `h1`: `NO-CARRIER`; `Restored` |
| `L1` | `h1` `eth1`: `ip link set dev eth1 down` | SR Linux `ethernet-1/1`: `lower-layer-down`; `Restored` |
| `L4` | VyOS `eth1`: `set interfaces ethernet eth1 disable` (committed) | FRR `eth3`: `line protocol is down`; `Restored` (VyOS image needed) |
| `L3` | FRR `eth2`: `shutdown`, left shut | `h2` bounces in vain: `StillDown` after one bounce |
| `L2` | SR Linux `ethernet-1/2`: left disabled | FRR bounces in vain: `StillDown` after one bounce |

Between SR Linux, FRR and the Linux hosts the effect is therefore both ways. For VyOS the cause-to-FRR direction is
tested; the opposite one (FRR `shutdown` leaving VyOS's `eth1` at `NO-CARRIER`) was seen while the tests were developed
but no test uses VyOS as the bouncing device, because a NetTiller session on VyOS is slow. The slowest rows in that run were the
ones where SR Linux bounces its own port.

#### BGP configuration per vendor

The Bgp group configures eBGP between two routers with two `Config/Push` runs that start together (different devices). Each applies
its side and then **polls its own device** with a `Verify` (every 3 s, no back-off, 90 s window; durable timers), so a
side finishes only when the session is really up. The configuration, with the neighbour of the `L2` pair (SR Linux, AS
65002, and FRR, AS 65003); the `L4` pair uses `10.0.35.x` and AS 65004 for VyOS:

| Vendor | Configuration (one line per command) | Verify command and pattern | Removal |
|---|---|---|---|
| SR Linux | `set / network-instance default protocols bgp` followed by `admin-state enable`, `autonomous-system 65002`, `router-id 10.255.0.2`, `afi-safi ipv4-unicast admin-state enable`, `group nt-m3-peers peer-as 65003`, `neighbor 10.0.23.2 peer-group nt-m3-peers`; committed. No policy is needed for the session | `info from state / network-instance default protocols bgp neighbor 10.0.23.2 session-state` matching `session-state\s+established` | `delete / network-instance default protocols bgp`, committed |
| FRR (`bgpd` started first) | `router bgp 65003`, `bgp router-id 10.255.0.3`, `no bgp ebgp-requires-policy`, `timers bgp 3 9`, `neighbor 10.0.23.1 remote-as 65002`, `neighbor 10.0.23.1 timers connect 5` | `show bgp neighbors 10.0.23.1` matching `BGP state = Established` | `no router bgp 65003` |
| VyOS | `set protocols bgp system-as 65004`, `set protocols bgp neighbor 10.0.35.1 remote-as 65003`, `set protocols bgp neighbor 10.0.35.1 address-family ipv4-unicast`; committed | `show ip bgp neighbors 10.0.35.1` matching `BGP state = Established` | `delete protocols`, committed (not `delete protocols bgp`: it leaves an empty `protocols` node, which changes the VyOS backup) |

FRR's 5 s connect timer is what drives convergence: the other vendors' default connect retry is much longer. After the
session the test reads the neighbour from each device and checks the other router's id and AS. With a **wrong peer AS**
(FRR told that SR Linux is AS 65099) and a 30 s window, neither verification passes: both runs end `RolledBack` with
`VerifyFailed` and `RollbackAttempted`, and the neighbour is absent from both running configurations. The VyOS
`delete protocols` removal assumes the lab has no other `protocols` configuration, which the test asserts before it
starts.

#### The traffic check and the Rancher ping proxy

The Traffic group gives every hop a route with NetTiller (it has its own static routes, because the Bgp group removes its BGP configuration):

| Device | Route pushed | Notes |
|---|---|---|
| `h1` | `ip route add 10.0.34.0/30 via 192.168.1.1` | `Config/Push` with the Linux `ErrorPattern`; removal `ip route del` |
| SR Linux | `set / network-instance default static-routes route 10.0.34.0/30 next-hop-group nt-m4-via-frr` and `set / network-instance default next-hop-groups group nt-m4-via-frr nexthop 1 ip-address 10.0.23.2`; committed | Removal deletes the **containers** `static-routes` and `next-hop-groups` |
| FRR | `ip route 192.168.1.0/24 10.0.23.1` | Needs `net.ipv4.ip_forward=1` in its kernel: the image ships it **off** |
| `h2` | `ip route add 192.168.1.0/24 via 10.0.34.1` | |

The test sets FRR's forwarding with `sysctl -w net.ipv4.ip_forward=1` through `ExecAsync` and puts the recorded value
back; it does not use zebra's `ip forwarding`, whose `no ip forwarding` leaves a line in the configuration. The ping is
a `Device/RunCommands` on `h1` (`ping -c 3 -W 1 10.0.34.2`) with the error pattern `100% packet loss|unreachable`.

**A reply proves nothing here: Rancher Desktop's network proxy answers pings.** An echo request that leaves the machine
through the management default route is answered by the proxy, even for an address that exists only inside the lab
(`10.0.34.2`, `h2`, in the traffic test), so a ping from `h1` to `h2` "succeeds" with **no route at all**. The
discriminator is the TTL of the reply. BusyBox starts at 64; a reply that crossed both routers (FRR and SR Linux)
arrives with TTL **62**, and the proxy's arrived with **63** in the recorded runs. The tests therefore accept a reply as
having come through the lab only when every reply carries TTL 62, and assert that no TTL-62 reply exists without
routes. That the proxy behaves this way outside Rancher Desktop was not tested; the negative assertions (no TTL-62
reply) hold either way, the positive one assumes the line adds exactly two hops.

The link-fault variant of the Traffic group reuses the LinkFault group (SR Linux disables `ethernet-1/2`, FRR bounces `eth1`): the ping **fails**
while the link is provably down on both ends (with `100% packet loss`, and the first-hop control ping still answers),
and gets through again after `Restored`, retried for up to a minute because the router needs a moment to resolve its
next hop once the link returns.

#### The exec parser and number-only output

The forwarding switch is where the traffic test found a defect in `ContainerLab`:
`containerlab exec --format json` writes the standard output of a command that prints **only a number** as a JSON
number, not a string (`cat /proc/sys/net/ipv4/ip_forward` gives `"stdout": 0`, without the trailing newline), and the
string-typed property failed the parse as `[CLAB:Unknown]` for a perfectly successful command. `Stdout` and `Stderr` are
now read through `ContainerLabExecTextConverter`: a string is kept as is, `null` becomes the empty string, and any other
token is kept as its raw JSON text. Only the number case was seen live; whether containerlab also turns object-like or
array-like output into JSON objects or arrays is not verified, and the converter keeps their raw text rather than
failing. Hermetic parser tests in `ContainerLab.Tests` cover it.

#### Restoring exactly, and lab residue

The devices are shared and the tests run one after another, so **every test puts back what it changed and asserts that
it did**, with an oracle read of the device itself rather than a NetTiller read. The link, BGP and traffic tests take a
snapshot of each node they will change before they start (SR Linux `info from running /`, FRR `show running-config`,
VyOS `show configuration commands`, a Linux host's IPv4 addresses and routes) and compare byte for byte afterwards,
naming the first lines that differ; the Backup and Push groups read the change itself from the device, and Backup also compares the whole
fleet with its baseline hashes. A `finally` block repairs a failed test with the vendor's own tool
(`MixedLinks.ForceEnableAsync`, `ForceBgpRemovalAsync`, `StaticRoutes.ForceRestoreAsync`, `ForceRevertAsync`) so one
failure cannot poison the next.

Residue and pitfalls that would break the comparison, and what avoids them:

| Residue or pitfall | Avoided by |
|---|---|
| SR Linux, deleting only the children of a container | Delete the container (`static-routes`, `next-hop-groups`, the whole `protocols bgp` tree): otherwise an empty `static-routes {}` or `next-hop-groups {}` stays in `info from running /` |
| VyOS, `delete protocols bgp` | `delete protocols`: the former leaves an empty `protocols {}` node, which changes the backup |
| FRR, `no ip forwarding` | Set the kernel switch with `sysctl -w` and put the recorded value back: the zebra form leaves a line in the running configuration |
| FRR, `bgpd` | Started by hand for the BGP tests and left running; `no router bgp` removes the configuration, so the snapshots match |
| SR Linux candidate | A script run as `root` stages lines in `private-root`, not in the account's `private-admin`: scripts run as `admin`. NetTiller itself enters `nettiller-<id>`, so what it staged is checked in the list of candidates |

One hazard remains by design: on a test that has **already failed**, the repair in the `finally` block can run an
`sr_cli` script as `admin` while a NetTiller SR Linux session is still in flight (the worker host is disposed after the
`finally`). The passing path never does that.

#### Measured costs and CI

No cost of the mixed lab has been measured on the code as it stands ([section 10.5](integration-tier.md#105-measured-costs)); the class reports its own deploy
and setup durations in the run log (Lab group). In the earlier measured run the class was the longest of the tier, the change-sensitivity test of the Backup group
dominated its first groups, the VyOS legs were the slowest part of the Backup, LinkFault, Bgp and Push groups, and the slowest link rows were
the ones where SR Linux bounces its own port. Those are the trim candidates, in that order, if a CI limit bites.

**CI.** The ContainerLab tier is not run as one job: CI splits it by the `Lab` trait, running the heavy families
(`VyOS`, `Mixed`, `SrLinux`, `MikroTik`) in jobs of their own and every other `Category=ContainerLab` class in one more, so the
longest family decides the wall-clock time instead of the sum of all of them. `LabTraitCoverageTests` keeps every live
class inside exactly one of those filters, and each leg has a `timeout-minutes` of its own
([section 10.5](integration-tier.md#105-measured-costs)). The pipeline itself is described in
[the CI pipeline](../ci.md#ci-pipeline); no run of the tier on a hosted runner is recorded here.

**Not established.** Any run on the code as it stands; the ping-proxy TTL behaviour off Rancher Desktop; the FRR-to-VyOS carrier
direction by a test; whether SR Linux locks `admin` after bad passwords (the wrong-key test avoids it) and how two
concurrent sessions of its one account share the candidate; and the composition of object-like or array-like exec
output.

### 10.8 The RouterOS node of the standalone live tier

`MikroTikLiveTests` (`NetTiller.Integration.Standalone.Tests`, `Live/` folder, `Lab=MikroTik`) drives a real RouterOS 7
Cloud Hosted Router through the public NetTiller API alone, with the device type `mikrotik_routeros`. Like the other
router classes of that folder it derives from `RouterLiveTests<TLab>` (open and a show command, a rejected line,
cancellation, close, two sessions) and its lab, `MikroTikRouterLab`, derives from `RouterLab`: one node `r1`, the
SSH port published by number alone, the deploy under the machine-wide deploy lock, and the same skip-vs-fail rule
([section 11.2](testing.md#112-skip-vs-fail-discipline)).

**The node.** Kind `linux`, no `cmd`, no capability, no peer and no link; the image is
`evilfreelancer/docker-routeros@sha256:f8a8fd412668f5e995d239621caa98b70ba178d2fb0f6eb938fe977e97b166d9` (RouterOS 7.23.8
long-term, 95 MB, anonymously pullable), or the image that `NETTILLER_IT_MIKROTIK_IMAGE` names ([section 11.1](testing.md#111-environment-variables)).
The image runs the vendor's disk image in QEMU without KVM, so the node needs about half a minute after the container
starts before its guest answers on SSH (a connection made earlier is accepted by the container and then hangs, so the
readiness checks use short attempts). A run records the id and the repository digests of the image that ran, as the VyOS
class does. The default image is pinned by digest, so the exact-version assertion (`version` contains `7.23.8`) holds
for it only; for an override the class asks for a `7.` version. A pull the registry denies or does not know skips the
class; the pull of a digest reference was not exercised, because the image was already present on the machine that ran
the class.

**One network card, so no data link.** The guest has a single network card (QEMU user-mode networking), which is
`ether1` and carries the SSH session. A containerlab link adds an interface to the container that the guest never sees,
so the lab has no peer and no link, and the class never touches `ether1`. The state of an interface is covered through
administrative state instead: the rows create a bridge, and a VLAN on it, and read the flag column of the terse listing
(`R` running, `X` disabled) after `/interface disable` and `/interface enable`; an unknown name prints nothing. A real
link-down caused by a peer, the carrier of a port, and the Port/Down flow itself are not covered.

**A fresh router needs two steps before NetTiller connects** (`RouterOsFirstLogin`, in `NetTiller.TestKit`, run by the lab
after the SSH banner is seen; the Workflow and DTFx labs run the same code, [section 10.9](#109-the-routeros-node-of-the-workflow-and-durable-task-lab-tiers)): (1) an SSH exec request as `admin` with the empty password sets a random per-run password
(`/user set admin password=...`); (2) one throw-away interactive login with the same login-name options NetTiller uses
(`admin+ct512w1000h`) reads up to `Do you want to see the software license? [Y/n]:`, answers `n`, reads to the prompt
and quits. The second step cannot be left to NetTiller: the Enter that every session writes when it opens would answer
the question with its default and the router would start paging the licence text. With a password set the forced
password change is gone, and the first interactive login is the only one that asks about the licence
([platform notes and quirks, section 7.1](../../guide/nettiller/07b-platform-notes-and-experimental-drivers.md#71-platform-notes-and-quirks)).

**The router throttles SSH logins** (measured on 7.23.8, on the reference box). About twenty logins from one address are
accepted in a short time, while the time to open a session climbs from about 1.6 s to about 3.3 s; after that the router
answers most logins like a wrong password (`Permission denied`, with nothing in its log) and accepts about one in ten
seconds, and it recovers while idle (a pause of 40 s let six logins through in a row). Raising `max-sessions` of the SSH
service from 20 to 1000 and turning connection tracking off changed nothing. The cause was not found. A class that opens
dozens of sessions therefore cannot succeed without help, so the node is flagged (`RouterNode.RetriesRefusedLogins`) and the
clients of its rows (`RouterClient.Create(RouterNode)`, also the restore of a row that failed) use a session factory that
retries a login failing with `DeviceAuthenticationException` every five seconds for up to 90 seconds
(`RefusedLoginRetryFactory`, in `NetTiller.TestKit`, which reports each refusal in the test output and can count them). Nothing else is retried, the lab has used
the password successfully before the first row, and a wrong password still fails once the time is up. The other router
classes use no retry. The retry costs time: the whole class, the lab's deploy and boot included, took 3 min 36 s on the
reference box.

**What the class covers.**

| Row | What it shows on the real router |
|---|---|
| the five inherited rows | the session opens and `/system resource print` answers at `[admin@CHR] >`; a rejected line (`bad command name`) in the bounded fields of `DeviceConfigException` only; a `/ping` cancelled within a second; close and the connection count of the node (`/proc/net/tcp`, port 22); two sessions side by side |
| version | `/system resource print` through the client: `version` contains the version of the image, `platform: MikroTik` |
| identity | `/system identity print` against the prompt; `/system identity set` as a command and as a configuration line changes the prompt at once, the following lines are read at the new prompt, and the old name is set back |
| export | `GetConfigAsync(Running)`: the first non-blank line is the date header (`# 2026-10-31 16:35:37 by RouterOS 7.23.8`; the line before it is blank), the line after it is `# system id = ...`; the normalizer of a container with the default drivers (which holds the RouterOS header rules of the MikroTik package; a normalizer made with its public constructor does not apply them) drops the header and keeps the system id line; two exports a second apart differ only in the header. The system id differs per router, so no row asserts or prints it |
| listings and port state | `where name=` on a bridge the row creates; flags `R`, `X`, `R` for a bridge and for a VLAN on it; an unknown name prints nothing |
| failures | `/bogus` as a command returns `bad command name bogus (line 1 column 2)` without an exception; as a configuration line it throws `DeviceConfigException` (line 0); a rejected line leaves the lines after it unwritten and the one before it on the router; the session answers the next command and send afterwards |
| cancellation | after a cancelled `/ping` the session cannot vouch for its shell (`IsShellStateKnown` is false), a further operation on it fails, the router drops the connection, and a new session sees the identity it had |
| missing argument | `/ip address add address=1.2.3.4` leaves `interface:` open; the session cancels it with Ctrl-C and fails the command (`DeviceReadException`) or the line (`DeviceConfigException`, the question as `MatchedError`); nothing is applied, the next line of a send is never written, the shell state stays known and the next command is answered |
| templated commands | the 30 commands of `MikroTikCaptureParsingTests`, sent in one session whose output parser is that of a container with the default drivers and the default templates of the umbrella package (`AddDefaultTemplates()`; the MikroTik templates are in the MikroTik package and are served while its driver is registered), reach the same template and end the same way as their captures: `/system identity print`, the terse interface listing (`ether1`, `lo` and the row's bridge) and the `where name=` read of that bridge parse; an unknown name and the empty listings are a failed parse that names the template; `/interface print without-paging`, `/ip firewall filter print` and `/log print` have no template; the other 18 fail with the same diagnostic code (`TX1001`, `TX1010`). The row asserts the template and the code, never the rows that depend on the state of the router, and never a MAC address, a time or the system id |

Every row that changes the router puts it back in a `finally` block with a send that does not fail when the object is
already gone (`remove [find name=...]`). Not covered by this class: device-type detection (scripted only), the Port/Down profile and workflow (the
Workflow and DTFx lab tiers run them on the same node, [section 10.9](#109-the-routeros-node-of-the-workflow-and-durable-task-lab-tiers)), an
EoIP tunnel (an unreachable tunnel is administratively up and not running; the Workflow and DTFx classes create one), Safe
Mode and RouterOS 6.

**CI.** The `test-live` job runs this tier as a matrix over two legs, one runner each: `mikrotik`
(`--filter-trait Lab=MikroTik`) and `other` (`--filter-trait Category=ContainerLab --filter-not-trait Lab=MikroTik --filter-not-trait Lab=Gated`, the
FRR, SR Linux and VyOS classes; the Gated tier of [section 10.10](#1010-the-gated-tier-ceos-and-cisco-iol) is excluded). The `mikrotik` leg first pulls the RouterOS image and says in the job summary when that
fails, because the class then skips. Both legs share the job's one literal `timeout-minutes` of 25
([the lab job timeouts](../ci.md#timeouts-of-the-lab-jobs)). No run on a hosted runner is recorded.

```bash
export TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1    # Rancher Desktop/WSL2 only
dotnet test --project test/nettiller/Integration/Standalone/NetTiller.Integration.Standalone.Tests.csproj --filter-trait "Lab=MikroTik"

# the opt-in Gated tier (cEOS and IOL; the images must be in the local image store, section 10.10; CI never runs it)
dotnet test --project test/nettiller/Integration/Standalone/NetTiller.Integration.Standalone.Tests.csproj --filter-trait "Lab=Gated"
```

### 10.9 The RouterOS node of the Workflow and Durable Task lab tiers

`MikroTikContainerLabTests` (`Category=ContainerLab`, `Lab=MikroTik`) exists in the `ContainerLab/` folder of both
`NetTiller.Integration.Workflow.Tests` (the workflows and steps) and `NetTiller.Integration.DTFx.Tests` (the orchestrations
and activities); as for every other lab family, the two classes are the same tests over the two engines, with the same
names and the same assertions. They run the `mikrotik_routeros` driver and its PortDown profile against a real RouterOS 7
Cloud Hosted Router, the image of [section 10.8](#108-the-routeros-node-of-the-standalone-live-tier) and
[section 10.4](integration-tier.md#104-images-credentials-and-node-facts).

**The lab.** `MikroTikLab` is a `ClabLabFixture` with one node, `n1`: kind `linux`, port 22 published, no peer and no
link, because the guest has a single network card and a containerlab data link never reaches it. The image comes from
`ClabLabs.ResolveMikroTikImageAsync`, which follows `ResolveVyosImageAsync` (`NETTILLER_IT_MIKROTIK_IMAGE` or the default
pinned by digest; a pull the registry denies or does not know skips the class, any other failure fails it) and is recorded
by `ClabImages.DescribeAsync` (id and digests). `PrepareAsync` waits up to four minutes for the SSH banner (the default
wait of 30 s is shorter than the guest needs to boot), then runs `RouterOsFirstLogin`: the random password and the
declined licence question, before any test. `RouterOsFirstLogin`, `RouterOsListing` (the reader of terse listings) and
`RefusedLoginRetryFactory` are in `NetTiller.TestKit` (`Live/`), shared by the standalone, Workflow and DTFx projects instead
of copied; the TestKit reaches SSH.NET through `NetTiller.Protocol.Ssh`, so it declares no new reference.

**States a router with one network card can produce.** The tests create the interfaces they touch, each test its own, and
never touch `ether1`; every state below is one RouterOS prints, read from the flags of the terse listing:

| Created with | Flags | `PortState` | Outcome the PortDown run reaches |
|---|---|---|---|
| a bridge (`/interface bridge add`) | `R` | `Up` | `AlreadyUp` |
| the loopback `lo` | `R` | `Up` | `AlreadyUp` (it runs, so the policy is never asked) |
| a name the router does not have | nothing printed | `NotFound` | `NotFound` |
| a disabled bridge | `X` | `AdminDown` | `SkippedAdminDown` |
| an EoIP tunnel to an address that does not answer | none: enabled, never running | `OperDown` | `Diagnosed`, `Planned`, `StillDown`, or, named like a tunnel interface of the built-in deny list (`tunnel7`), `SkippedByPolicy` |
| a VLAN on a disabled bridge | none while the bridge is disabled | `OperDown` | `Restored`, once the bridge is enabled during the bounce |

The loopback `lo` is the obvious candidate for the policy test, but it cannot reach the policy: it runs, and the policy is
asked only about an interface that is operationally down (`lo` is in the built-in deny list for the case where it is
not). The deny list is therefore exercised on the tunnel `tunnel7`, as the FRR class does with a down interface named
`eth0.7`. No test interface may match the deny list by accident (`vlanN`, `tunnelN`, `loN`, `poN`...), which is why the
others are named `nt-wf-...` (`nt-dx-...` in the Durable Task project).

**What the classes cover.**

| Test | Router state | What it shows |
|---|---|---|
| `Lab_RecordsTheImageThatRan` | | The id and digests of the image that ran, the version (exactly 7.23.8 for the default image, any 7.x for an override) and `platform: MikroTik`. |
| `WaitUntilReachable_...` | | The probe logs in with the password of the preparation: `Connected`, device type `mikrotik_routeros`, the prompt `[admin@...] >`, the server version `SSH-2.0-ROSSSH` and a host key. |
| `RunCommands_...` | | The version, the identity and an interface listing come back clean (no echo, no prompt); `/bogus` is answered `bad command name bogus (line 1 column 2)` and a request that names that text flags exactly that command (`COMMAND_REJECTED`). |
| `Push_OfOneLine_...` | a bridge | A one-line push is verified by the listing, the router reads the bridge back running, the hash changed, the guarded repeat is `AlreadyApplied` (nothing is sent), and the removal is verified by the bridge being gone. |
| `Push_WithARejectedLine_RollsTheAppliedLineBack` | two bridges | Line one applies at once (no candidate), line two is rejected, line three is never written: `RolledBack`, `CONFIG_REJECTED`, and the router has neither bridge. |
| `Push_WithARejectedLineAndNoRollback_...` | two bridges | The same change without rollback commands is `Failed`, `PartiallyApplied`, and the router really holds the first bridge and not the third. |
| `Backup_OfTheExport_...` | a bridge | Two backups seconds apart print different date headers and give the same hash (the normalizer drops the header, the stored text keeps it, and keeps the `system id` line); a bridge changes the hash and removing it brings the first hash back. |
| `PortDown_WithARunningBridgeTheLoopback...` | a running bridge | `AlreadyUp` for the bridge and for `lo`, `NotFound` for the unknown name, nothing pushed. |
| `PortDown_WithADisabledBridge_...` | a disabled bridge | `SkippedAdminDown`, the diagnostics read, no push, still `X` afterwards. |
| `PortDown_WithADownTunnel...BuiltInDenyList` | the tunnel `tunnel7` | `OperDown`, `SkippedByPolicy`, no bounce, no child run, flags unchanged. |
| `PortDown_DiagnoseOnly_...` | an EoIP tunnel | `OperDown`, `Diagnosed`, both diagnostic commands succeed and print the tunnel, nothing changed. |
| `PortDown_DryRun_...` | an EoIP tunnel | `Planned` with `/interface disable <name>` and `/interface enable <name>`, nothing changed. |
| `PortDown_WhenTheTunnelNeverRuns_...` | an EoIP tunnel | The bounce disables and enables the tunnel (two child pushes), it never runs, and the outcome is `StillDown` after the one attempt; the tunnel is left enabled. |
| `PortDown_WhenTheBridgeOfTheVlanIsEnabledDuringTheBounce_...` | a VLAN on a disabled bridge | The shutdown push disables the VLAN (`X`); as soon as it has finished in the history, a second client enables the bridge on a session it opened before the run started; the `enable` of the bounce then brings the VLAN up and the outcome is `Restored`. |

**The login throttle.** The router refuses most logins after a burst of about twenty ([section 10.8](#108-the-routeros-node-of-the-standalone-live-tier)),
and one PortDown bounce is many sessions (the status batch, the diagnostics, the guard, send and verification of each of the
two pushes, every recovery read). The classes use both remedies, each for a reason of its own:

- **The worker retries a refused login at the level of its dependency injection.** `NetTillerDomain.RetriesRefusedLogins`
  makes the worker host call `AddRefusedLoginRetry` after `AddNetTiller`, which replaces the unkeyed `IDeviceSessionFactory`
  (the one `AddNetTiller` registers is internal, so it is wrapped, not replaced) with a `RefusedLoginRetryFactory`: a login
  that fails with `DeviceAuthenticationException` is tried again every 5 s for up to 90 s, and nothing else is retried. The
  workflow product, the steps and the orchestrations are untouched; a long sleep would have hidden the throttle instead of
  handling it. Only the default (key-less) domain may set the flag, because a keyed domain without a session factory of
  its own falls back to the unkeyed one, and the host refuses the combination. The host takes the hook
  (`WorkflowHostOptions.ConfigureServices`) in the Workflow project and applies it in its own `StartWorkerAsync` in the Durable
  Task project. The session pool was not used: the point of these classes is the logins the steps and activities make.
- **A test keeps its own logins low.** Everything a test reads or changes on the router outside the engine goes through
  one session of an oracle client (`MikroTikNode.UseSessionAsync`, a client of its own with the same retry), and the
  flags are read from the terse listing itself, which does not depend on the PortDown profile under test. The session of
  the `Restored` test is open before the workflow starts, so the bridge is enabled at the critical moment without a login
  that could be refused.

Each test writes the logins of its worker and of its oracle client, and how many the router refused
(`RefusedLoginCounter`), to its output. Measured on the reference box (Workflow project, three runs, RouterOS 7.23.8; the
ranges are those of the runs):

| Scenario | Worker logins (refused) | Oracle logins (refused) | Time |
|---|---|---|---|
| probe, `RunCommands`, a push without backups (rejected line, with and without rollback) | 1 | 0 or 1 | 3 to 7 s |
| `AlreadyUp` / `NotFound`, `SkippedAdminDown`, `SkippedByPolicy`, `Planned` | 1 to 2 (0 to 1) | 1 | 10 to 19 s |
| `Diagnosed` | 3 to 4 (1 to 2) | 1 to 2 (0 to 1) | 29 to 30 s |
| `Backup` (four backups) | 6 (2) | 2 | 44 to 48 s |
| `Push` (three pushes, backups on the first) | 11 to 12 (3 to 4) | 2 to 3 (0 to 1) | 73 to 80 s |
| `Restored` | 10 to 11 (1 to 2) | 2 (1) | 64 to 68 s |
| `StillDown` | 16 to 17 (5) | 1 to 2 (0 to 1) | 98 to 111 s |

Over the two counted runs of the Workflow class a run made 57 and 60 worker logins and 17 of its own, and the router
refused 12 and 15 of the worker's and 3 of the oracle client's; no connection needed more than one retry (every refusal
was followed by an accepted login 5 s later). The first refusals come in the push test, which follows about twenty logins
of the class, the preparation's included. The class took 7 min 14 s and 7 min 35 s, the lab's boot (44 s) included; the Durable Task
twin took 7 min 1 s and 6 min 55 s, with 56 worker logins (10 refused) and 14 of its own in its first run.

**CI.** `test-clab` and `test-clab-dtfx` each have a `mikrotik` leg (`--filter-trait Lab=MikroTik`, 25 minutes) and the
`other` leg of each excludes it (`--filter-not-trait Lab=MikroTik`). The leg pulls the RouterOS image first and says in
the job summary when that fails, because the class then skips. `LabTraitCoverageTests` requires `MikroTik` among the
families in use, and `CiTimeoutTests` fails when a family has a leg and the catch-all does not exclude it, or the reverse,
in any of the three lab jobs.

```bash
export TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1    # Rancher Desktop/WSL2 only
dotnet test --project test/nettiller/Integration/Workflow/NetTiller.Integration.Workflow.Tests.csproj --filter-trait "Lab=MikroTik"
dotnet test --project test/nettiller/Integration/DTFx/NetTiller.Integration.DTFx.Tests.csproj --filter-trait "Lab=MikroTik"
```

**Not covered.** A real link-down caused by a peer, carrier and flapping (the guest has no data link); a PortDown run that
detects the device type (the signature of RouterOS is exercised by the scripted tier only); the fleet workflows; Safe Mode
and RouterOS 6; the session pool.

### 10.10 The Gated tier: cEOS and Cisco IOL

`AristaEosLiveTests` (`arista_eos`) and `CiscoIosLiveTests` (`cisco_ios`) in the `Live/` folder of
`NetTiller.Integration.Standalone.Tests` are the **Gated tier**: router classes whose images no registry serves, because the
vendor hands them out to an account only. They carry `Category=Docker`, `Category=ContainerLab` and `Lab=Gated`, belong to the
router-lab collection, and derive from `RouterLiveTests<TLab>` like the other router classes; their labs, `CeosRouterLab` and
`IolRouterLab`, derive from `GatedRouterLab`, which derives from `RouterLab`. **CI never selects them** (below).

> **Status: written, not run.** No cEOS or IOL image was available when the two classes were written. They were written
> from the `arista_eos` and `cisco_ios` drivers and their hermetic tests, the templates of the Arista and Cisco driver packages, and the containerlab pages
> listed under "Sources", and they have **not been run against a real image**. What did run: the hermetic tests of the labs
> (`RouterLabTests`: the topologies, the image variables, the skip path and the fail path with a fake image store and a fake
> deploy, the record fields the templated rows read), `LiveTraitCoverageTests`, and the classes themselves with the image
> absent, which skip. Treat the first run against a real image as the verification; the assumptions it may disprove are listed
> under "Unverified".

**Parser and normalizer.** The templated rows read the output with the parser of a container with the default drivers and
the default templates of the umbrella package (`AddDefaultTemplates()`; the Arista and Cisco templates are in their own
packages), and the export rows normalize with the normalizer of a container with the default drivers, which holds the
rules that the vendor packages contribute.

**The images.** The user puts each image into the local image store under a tag of this repository's naming; the tests never
pull (`LiveImage.ResolveLocalAsync` looks in the local store only, so the tier needs no network and no registry account).

| Class | Kind | Variable | Default tag | How to prepare the image |
|---|---|---|---|---|
| `AristaEosLiveTests` | `arista_ceos` | `NETTILLER_IT_CEOS_IMAGE` | `nt-it-ceos:local` | Download the cEOS-lab archive for the release you want from the software downloads of your Arista account, then `docker import cEOS64-lab-<version>.tar.xz nt-it-ceos:local` (the containerlab page imports it as `docker import cEOS64-lab-4.32.0F.tar.xz ceos:4.32.0F`). |
| `CiscoIosLiveTests` | `cisco_iol` | `NETTILLER_IT_IOL_IMAGE` | `nt-it-iol:local` | Take the IOL binary of your Cisco account (the containerlab page says it comes from the CML reference-platform ISO, with an `iol` prefix; the `ioll2` binary is the layer-2 image, which this tier does not use), copy it into the `cisco/iol` directory of `srl-labs/vrnetlab` as that README describes (a CML 2.10 or later archive such as `iol-xe-17-18-02.tar.gz` unchanged, tag `17.18.02`; a CML 2.9 or earlier binary renamed to `cisco_iol-17.12.01.bin`, tag `17.12.01`), run `make docker-image`, then `docker tag vrnetlab/cisco_iol:<tag> nt-it-iol:local`. |

A variable that is set and not empty replaces the default tag. The skip reason of a class names the tag it looked for, the
instructions above and the variable.

**Skip or fail** ([section 11.2](testing.md#112-skip-vs-fail-discipline)): the precedent is the optional VyOS image, without the pull. No
Docker engine skips (the precheck of `RouterLab`); an engine on a WSL kernel without `TESTCONTAINERS_HOST_OVERRIDE` fails at
once. With an engine, **an image tag that is absent from the local image store skips every test of the class**, with the
instructions to import or build it; **an image that is present but whose lab fails to deploy, whose SSH port never answers, or
whose router does not answer a login and `show version` within three minutes of the SSH banner fails every test of the
class** (the failure is cached). The readiness wait exists because the banner proves only that the SSH server runs, not that
the router's management agents answer; `GatedRouterLab.CreateNodeAsync` retries a login and the show command every five seconds
until then.

**Why CI never selects the tier.** The images cannot be downloaded anonymously, so a hosted runner cannot have them, and a
class that skipped there would show green without having tested anything. So `Lab=Gated` has no leg in any lab matrix, every
catch-all (`other`) leg of `test-clab`, `test-clab-dtfx` and `test-live` excludes it with `--filter-not-trait Lab=Gated`, and
two architecture tests keep it that way: `CiTimeoutTests` (the split rule: no leg selects `Lab=Gated`, every catch-all leg
excludes it, and the exclusion is allowed although no leg of the family exists) and `CiTestSelectionTests` (it evaluates the
filter of every test step of the lab projects against a class with `Category=Docker`, `Category=ContainerLab` and `Lab=Gated`
and fails for any step that would run it). Both read the family from one list, `CiTimeoutRules.NeverSelectedFamilies`.

**The nodes.** One node `r1`, its SSH port 22 published by number alone, no `cmd`, no capability, no peer and no link; the
deploy runs under the machine-wide deploy lock. The facts below come from the containerlab pages and default startup templates
(Sources), not from a run.

| | cEOS | IOL |
|---|---|---|
| Kind | `arista_ceos` | `cisco_iol` (the layer-3 image; no `type`) |
| Login | `admin` / `admin` (the page; the template has `username admin privilege 15 secret admin`) | `admin` / `admin` (the page; the template has `username admin privilege 15 secret admin`) |
| Host name | the template sets `hostname {{ .ShortName }}`, and the page says nodes come up with the node name | the template sets `hostname {{ .Hostname }}`; the page does not say what that is |
| Prompt the rows expect | `r1#` | `r1#` |
| SSH | the page does not state that SSH is on or its port (it shows `docker exec`, NETCONF on port 830 and gNMI), and the template has no `management ssh` block | the default template has `ip ssh version 2`, `login local` and `transport input ssh` on `line vty 0 4`; the management interface is in the VRF `clab-mgmt` |

**What the classes cover** (each also runs the five rows every router class runs: open and `show version`, a rejected
configuration line, a cancelled long command, close, and two sessions):

| Row | `arista_eos` on cEOS | `cisco_ios` on IOL |
|---|---|---|
| version | `show version` has a `Software image version: <digits>.<digits>` line and the vendor name; the prompt is `r1#`. No build number is asserted | `show version` names `Cisco IOS Software` or `Cisco IOS XE Software` and `Version <digits>.<digits>`; the prompt is `r1#`. No build number is asserted |
| export | `GetConfigAsync(Running)`: after normalization the line `hostname r1` is there once, no `! Command:` or `! Time:` header remains, and two exports taken a second apart are equal. No line of the configuration is ever printed (it holds password hashes) | the same, with the IOS volatile lines (`Building configuration...`, `Current configuration : N bytes`, `! Last configuration change at ...`) |
| templated command | `show hostname` through `arista_eos_show_hostname`: one record whose `hostname` is `r1` | `show ip interface brief` through `cisco_ios_show_ip_interface_brief`, after the row creates `Loopback96` with `192.0.2.96/32`: the record of that loopback has that address and `up`/`up`; nothing is asserted about the other interfaces |
| commit model | a named configuration session (`ConfigModeCommand = "configure session ..."`): a `commit` line last applies the lines and the session is back at `r1#`; an `abort` line last discards them. The driver commits nothing on the caller's behalf | the platform has no commit model: lines take effect as entered, read back in the same session, and the session is back at `r1#` |
| failed command | `show nt-live-bogus` returns the device's `% Invalid input` with no exception; a rejected configuration line (base row) raises `DeviceConfigException` with the text only in its bounded fields | the same with `% Invalid input detected at` |
| detection | with no hint, `arista_eos` is the best match | with no hint, `cisco_ios` is the best match |

Every row that changes the router removes what it created in a `finally` block. The save (`copy running-config startup-config`,
`write memory`) is not exercised: it writes the node's startup configuration, which nothing in the tier needs.

**Unverified** (assumed from the sources above, to be confirmed by the first run):

- that the IOL host name is the node name, and that both logins land at the privileged prompt `r1#` (the base rows and most of
  the rows compare the prompt);
- that port 22 of the container reaches the SSH server of each router, and that `/proc/net/tcp` of the container shows its
  SSH sessions (the close and two-sessions rows of the base class count them there, as the MikroTik rows do);
- that `ping 127.0.0.1 repeat 100000` (EOS) and `ping vrf clab-mgmt 192.0.2.1 repeat 2147483647 timeout 3` (IOS) keep running
  for more than two seconds, so that the cancellation row cancels a running command;
- the wording after `% Invalid input` (the rows match the beginning only), and that `show hostname` prints the two lines its
  template expects (the template was converted from ntc-templates, and no capture of it is in this repository);
- that cEOS and IOL boot inside the 10-minute deploy deadline and the 4-minute SSH wait of `RouterLab` on the machine that
  runs them.

**Running it.**

```bash
export TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1    # Rancher Desktop/WSL2 only
docker import cEOS64-lab-<version>.tar.xz nt-it-ceos:local          # once; your own archive
docker tag vrnetlab/cisco_iol:<tag> nt-it-iol:local                  # once; after the vrnetlab build
dotnet test --project test/nettiller/Integration/Standalone/NetTiller.Integration.Standalone.Tests.csproj --filter-trait "Lab=Gated"
```

Without the images every test of the two classes skips and the skip reason says what to do. The run competes for CPU with
any other lab tier on the same Docker engine; the deploys themselves are serialized by the machine-wide deploy lock
([section 10.1](integration-tier.md#101-shared-labs-one-collection-one-deploy-lock)).

**Other platforms that could follow.** The containerlab kinds page lists these kinds that NetTiller has a driver for: Cisco
IOS XR as `cisco_xrd` (container) and `cisco_xrv9k` (VM), NX-OS as `cisco_n9kv` (VM), Junos as `juniper_crpd` (container) and
`juniper_vjunosrouter` (VM), `fortinet_fortigate` and `paloalto_panos` (VMs), and Arista vEOS as `arista_veos` (VM). That page
confirms only that they are kinds; it states nothing about how any image is obtained, so whether one needs a vendor account is
not confirmed here, and no class exists for them. A kind whose image needs one would join this tier by the same recipe: a
`GatedRouterLab` with a local default tag, a class with `Lab=Gated`, and no change to the workflow.

**Sources** (read for this section; everything not confirmed there is marked unverified above):
`https://containerlab.dev/manual/kinds/ceos/` and `https://containerlab.dev/manual/kinds/cisco_iol/` (kind names, default
credentials, image import, the SSH server of IOL; the page says only that the management interface has a VRF of its own), `https://containerlab.dev/manual/kinds/` (the list of kinds),
`https://github.com/srl-labs/vrnetlab/blob/master/cisco/iol/README.md` (the IOL build),
`https://github.com/srl-labs/containerlab/blob/main/nodes/ceos/ceos.cfg` and
`https://github.com/srl-labs/containerlab/blob/main/nodes/iol/iol.cfg.tmpl` (the default startup configurations, and the name of the IOL management VRF).

### 13.2 What a lab built from free images can and cannot give

The reference box has no KVM, no passwordless `sudo`, and no vendor-licensed images, so the lab is limited to images
that boot as ordinary containers and can be pulled without an account.

| containerlab kind | Image used | Boots here | Status |
|---|---|---|---|
| `linux` | `alpine:3.20`; `lscr.io/linuxserver/openssh-server:10.3_p1-r1-ls237`; `quay.io/frrouting/frr:containerlab-10.7.1`; `evilfreelancer/docker-routeros@sha256:f8a8...` | Yes | Deployed by the lab classes: Linux hosts with real `sshd`, real FRRouting, and, in the standalone live tier and the Workflow and DTFx lab tiers, a real RouterOS 7 Cloud Hosted Router (a QEMU virtual machine inside the container, without KVM; [section 10.8](#108-the-routeros-node-of-the-standalone-live-tier)) |
| `nokia_srlinux` | `ghcr.io/nokia/srlinux:26.7.2` | Yes (a container, no KVM) | Deployed by the lab classes: the first non-`linux` kind, with a real SR Linux CLI |
| `vyosnetworks_vyos` | `ghcr.io/gold-bull/vyos-stream:latest` | Yes, without KVM, on an IPv6-enabled management network | Deployed by the lab classes |
| Kinds whose images wrap a virtual machine (the VM kinds of the vrnetlab family; the containerlab kinds page lists `cisco_iol` as a container, though vrnetlab builds its image) | none | No: they need hardware virtualisation, which this box lacks | Not tried |
| Kinds whose images need a vendor account or licence to download | none (Arista cEOS and Cisco IOL are written against, with the image supplied by the user) | Not obtainable here | The Gated tier ([section 10.10](#1010-the-gated-tier-ceos-and-cisco-iol)) is written and has not been run; the rest are not tried |

"Boots here" records the observations on the reference box; the last two rows are general containerlab knowledge, not
something this repository tested.

What that buys, concretely:

- **Real CLIs and real error text** for Linux, FRRouting, SR Linux and VyOS: prompts, paging, banner noise, rejected
  commands, commit and discard behaviour, the output NetTiller's drivers (`frr`, `nokia_srl`, `vyos`, `linux`) and
  PortDown profiles are written against (captured from these images and used as test fixtures).
- **Real links**: a veth between two nodes propagates carrier state, so taking a peer's end down gives the device a real,
  externally caused port-down (SR Linux reports `lower-layer-down`). That is what the PortDown tests need.
- **Real SSH behaviour**: host keys and pins, jump hosts, an `sshd` that stops and returns mid-run, throttling.
- **Real link impairment** where the host kernel has `netem` ([section 7](../../guide/containerlab/index.md#7-netem-and-exec)).

What it cannot give: the real CLIs of every other platform NetTiller supports (IOS, NX-OS, IOS XR, Junos, EOS, ASA,
Huawei, PAN-OS...). Those stay on scripted vendor simulations, and, for PortDown, on the hybrid
kernel-backed tier (Part H, [section 10.3](integration-tier.md#103-the-lab-classes)), where the vendor CLI is simulated but the interface
state is the real kernel's. RouterOS 7 (`mikrotik_routeros`) has captured transcripts (RouterOS 7.23.8) replayed by a
scripted device and is also deployed as one node with no data link ([section 10.8](#108-the-routeros-node-of-the-standalone-live-tier),
[section 10.9](#109-the-routeros-node-of-the-workflow-and-durable-task-lab-tiers)): it gives the PortDown flow no link-down caused by a peer. A lab built from these images is also not a performance or scale environment: the boot times
([section 10.5](integration-tier.md#105-measured-costs)) and a shared box's CPU set the pace.
