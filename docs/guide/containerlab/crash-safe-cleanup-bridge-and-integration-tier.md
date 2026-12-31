# ContainerLab: crash-safe cleanup, the NetTiller bridge, the integration tier and testing

## 8. Crash-safe cleanup

**What is built**: the internal `ResolveTopologyForDeploy` tags every node with two labels,
`goldbull.containerlab=<resolved-lab-name>` and `goldbull.containerlab.run-id=<labId>`, and the helper container
itself also carries `goldbull.containerlab=<resolved-lab-name>` (but not the run-id label) and
`goldbull.containerlab.owner`, which names the process that started it (machine, process ID and start time). No
resource reaper runs: when that process is killed, the helper, the nodes and the management network stay until
something removes them.

**`ContainerLabOrphanSweeper.SweepOrphansAsync`** is the maintenance/crash-recovery utility for that, and it removes
**true orphans only**: labs with no live helper container, a running helper whose owning process has ended counting as
gone. Nothing runs it on its own: a caller calls it. The sweeper talks to the Docker daemon directly through the
container runtime (not through a helper container) and works like this:

1. It lists every container, in any state, carrying the `goldbull.containerlab` label (any value, a key-exists
   filter). A container with that label and *without* the run-id label is its lab's helper (the run-id label is only
   ever set on node containers); the label's value is the lab name.
2. A lab whose helper is in a **live state** (`IsLiveHelperState`: `running`, `restarting`, `paused`, or `created`; a
   helper in the middle of being started, which a sweep must never remove from under a deploy) is in use and is left
   out completely: helper, nodes and network. An `exited` or `dead` helper counts as gone, and so do a helper whose
   owning process has ended and a lab with no helper at all.
3. For each remaining (orphaned) lab name it unions in every container carrying containerlab's own auto-injected
   `containerlab=<lab-name>` label: an exact key=value match, scoped to a lab name already confirmed owned, never a
   bare, host-wide match on the `containerlab` key alone, which could catch an unrelated, hand-run containerlab lab on a
   shared Docker host.
4. It force-removes every container in that set and the default management network (`clab-mgmt-<labId>`) of each
   orphaned lab ID, best-effort (swallowing per-item failures, the same philosophy `DestroyBestEffortAsync` uses), and
   returns `ContainerLabOrphanSweepResult { RemovedContainerIds, RemovedNetworkIds }`.

**It is safe to call while other labs are in use** anywhere on the same Docker daemon (another test assembly, another
terminal, the NetTiller integration tier), because a live lab is never touched. (Earlier versions removed every
`goldbull.containerlab`-owned resource host-wide, live or not; that rule, and the advice never to run two tiers at the
same time that came with it, no longer applies.)

**When it can tell that an owner ended.** Only for a process of the same machine, PID namespace and WSL distribution as
the sweeping one, or of this distribution before its last restart. A helper started anywhere else (another machine or
container, another distribution, Windows seen from WSL) is treated as live however long ago its process died; remove
its lab by hand, or sweep from where it was started.

**What it does not sweep**: the shared-workdir directories under `SharedWorkdirBasePath` (a deliberate, documented
scope cut) or a lab's own caller-supplied `Mgmt` network, only the default `clab-mgmt-<labId>` name
`ResolveTopologyForDeploy` generates.

`test/foundation/ContainerLab/Docker/ContainerLabOrphanSweeperDockerTests.cs` confirms it against a real daemon: with a
live lab and a lab whose helper is gone, a sweep removes only the orphaned lab, and it removes a running helper of an
ended process while it keeps one of the running process. Its class sits in the
`"ContainerLab Docker"` xUnit collection with every other Docker-tier class of `ContainerLab.Tests` so that labs deploy
one after another and so that no engine probe runs while `ContainerLabOrphanSweeperDockerDaemonUnavailableTests`
briefly changes the process-wide `DOCKER_HOST`; the sweeper does not rely on serial execution to leave a lab alone.

**Not built**: a resource reaper, or any other automatic cleanup. `ContainerLabOrphanSweeper` remains a
separately-invoked utility (a test assembly's own teardown, or a maintenance script), never called automatically by
`DeployAsync`, `DeployedContainerLab.DisposeAsync`, or any other library code.

See [section 14](troubleshooting.md#14-troubleshooting) for a manual cleanup recipe, and prefer `SweepOrphansAsync` over
it: unlike the sweeper, the manual recipe also removes labs that are in use.

## 9. The NetTiller bridge

`GoldBull.NetTiller.ContainerLab.NetTillerContainerLabExtensions` is one extension method:

```csharp
public static NetTillerOptions ToNetTillerOptions(this DeployedContainerLab deployedContainerLab, string nodeName, int containerPort)
```

It resolves `GetNodeEndpoint(nodeName, containerPort)` and returns a `NetTillerOptions` with `Host`/`Port` set from
the resolved, reachable endpoint; every other option (credentials, timeouts) is left at its default for the caller to
fill in, and the SSH settings are not options of the core at all (below). This lets a test go straight from "deploy a
lab" to "open a NetTiller session to node X" without hand-wiring the published port. The internal `ResolveNetTillerOptions(ContainerLabNodeEndpoint)`
factors out the pure mapping: `DeployedContainerLab`'s own constructor is internal, but `ContainerLabNodeEndpoint`
is a plain public record a test can construct directly, so the mapping is unit-testable without a real deployed
lab. See [section 2](index.md#2-projects-packages-and-layering) for why this is a separate package rather than folded into
`ContainerLab` itself.

**Host keys.** The host-key policy is an option of the SSH transport package, not of the core: `SshOptions` in
`NetTiller.Protocol.Ssh` holds `HostKeyVerification` (`Strict` by default, which refuses an endpoint that has no pin
before a socket is opened, or `AcceptAny`), `HostKeyFingerprints` (SHA-256 pins keyed `host:port`, `host@port` or the bare
host) and `JumpHost` ([SSH options](../nettiller/03-options.md#sshoptions), [host-key pins](../nettiller/03-options.md#host-key-pins)). The bridge
references `NetTiller.Core` only, so it sets none of them; a caller registers the SSH package (`UseSshProtocol`) with the policy
it wants. A lab node generates its host key when it starts, and every node of a lab is reached through the helper's one
host name, so the lab fixtures either read the key inside the node and pin it under `host:port`, or accept any key:

| Fixtures | Policy |
|---|---|
| `ClabLabs.DeviceOptions` and the lab classes of `NetTiller.Integration.Workflow.Tests` and `NetTiller.Integration.DTFx.Tests` | `Strict` with a pin under `host:port` when the caller passes the node's fingerprint (read inside the node, `ClabLabs.ReadFingerprintAsync`), `AcceptAny` when it does not. The fleet-pins and jump-host classes pin every hop; in the mixed lab the Linux hosts are pinned and the routers accept any key unless a test asks for pins (`MixedLab.Domains(lab, pinRouters: true)`, section 10.7 of `docs/dev/containerlab/labs.md`). |
| The `Live/` router classes of `NetTiller.Integration.Standalone.Tests` | `AcceptAny` for the router node; the Linux sshd class of the same folder uses the OpenSSH target below. |
| The OpenSSH Docker tiers (`SshTarget` of `NetTiller.TestKit`) | Always `Strict`; the pin is the fingerprint read inside the container, or `NETTILLER_IT_HOST_KEY` for a bring-your-own host. |

The lab helpers still hand out a `NetTillerOptions`, so the SSH settings of a domain are kept beside it: `LabSshSettings.For(options)`
returns the `SshOptions` that belong to that options object, and `NetTillerWorkerHost` copies them into the SSH options of
the credential domain (`CopySshOptions`: the policy, the pins, the jump host and the other scalars), so a pin set on the
helper's options reaches the steps (section 10.2 of `docs/dev/containerlab/integration-tier.md`).

## 10. The NetTiller integration tier

Contributor material, moved to `docs/dev/containerlab/integration-tier.md`.

### 10.1 Shared labs, one collection, one deploy lock

Contributor material, moved to `docs/dev/containerlab/integration-tier.md`.

### 10.2 The workflow host

Contributor material, moved to `docs/dev/containerlab/integration-tier.md`.

### 10.3 The lab classes

Contributor material, moved to `docs/dev/containerlab/integration-tier.md`.

### 10.4 Images, credentials, and node facts

Contributor material, moved to `docs/dev/containerlab/integration-tier.md`.

### 10.5 Measured costs

Contributor material, moved to `docs/dev/containerlab/integration-tier.md`.

### 10.6 Writing a new live test

Contributor material, moved to `docs/dev/containerlab/integration-tier.md`.

### 10.7 Mixed-NOS labs (Part M)

Contributor material, moved to `docs/dev/containerlab/labs.md`.

### 10.8 The RouterOS node of the standalone live tier

Contributor material, moved to `docs/dev/containerlab/labs.md`.

### 10.9 The RouterOS node of the Workflow and Durable Task lab tiers

Contributor material, moved to `docs/dev/containerlab/labs.md`.

### 10.10 The Gated tier: cEOS and Cisco IOL

Contributor material, moved to `docs/dev/containerlab/labs.md`.

## 11. Testing

Contributor material, moved to `docs/dev/containerlab/testing.md`.

### 11.1 Environment variables

Contributor material, moved to `docs/dev/containerlab/testing.md`.

### 11.2 Skip-vs-fail discipline

Contributor material, moved to `docs/dev/containerlab/testing.md`.

### 11.3 Running each tier

Contributor material, moved to `docs/dev/containerlab/testing.md`.
