# ContainerLab — Troubleshooting

## 12. Failure taxonomy

`ContainerLabException` carries a bounded `[CLAB:Code] message` reason, mirroring NetTiller's own `[NT:Code]`
convention ([`nettiller/11a-registration-and-step-catalogue.md` section 11.4](../nettiller/11b-conventions-failures-and-options.md#114-failure-taxonomy)) with its own, independent
`ContainerLabErrorCodes` — `ContainerLab` is a foundation project and cannot reference NetTiller's failure type
directly, so this is a self-contained mirror, not a shared base.

| Code | `IsNonRetriable` | Thrown when |
|---|---|---|
| `InvalidTopology` (`INVALID_TOPOLOGY`) | **Yes** | `ContainerLabTopologyValidator` rejects a `{{`/`}}` value; `ResolveTopologyForDeploy`/`ResolvePortEntry` reject a malformed port entry ([section 4](index.md#4-deploy-validate-inspect-and-destroy)); or the real `containerlab validate` rejects the rendered topology. |
| `HelperContainerUnavailable` (`HELPER_CONTAINER_UNAVAILABLE`) | No | `ContainerLabHelperContainer.StartAsync` exhausts its bounded retry (default 15 attempts, 300 ms apart — `ContainerLabHostOptions`) without producing a container that passes its readiness check; the helper's own `mkdir -p` of the shared workdir fails; or, before the first attempt, the bootstrap container's `mkdir -p` of the workdir's parent exits non-zero. A catch-all for failures inside the retry loop: a bind that did not take, a failed readiness check, a container that will not start. (A daemon that is down, or an image that cannot be pulled, fails earlier, in the bootstrap container's start, and surfaces as the raw exception described below.) |
| `DockerDaemonUnavailable` (`DOCKER_DAEMON_UNAVAILABLE`) | No | Thrown by `ContainerLabOrphanSweeper.SweepOrphansAsync` when the Docker client could not be created or its first container listing fails, and by `DeployAsync` (step 8, [section 4](index.md#4-deploy-validate-inspect-and-destroy)) when no Docker client can be created to read the published host ports back. Not thrown by `ValidateAsync` or by any exec/inspect/netem call site; a daemon-level failure there still surfaces as `CommandFailed` or `Unknown`. |
| `CommandFailed` (`COMMAND_FAILED`) | No (unclassified) | A `containerlab` subcommand other than `validate` exits non-zero: `deploy`; `inspect` (via the internal `ConfirmNodesReportedAsync` or `DeployedContainerLab.InspectAsync`); the *outer* `exec` process itself (not the target command inside the node — [section 7](index.md#7-netem-and-exec)); `tools netem set`/`reset`. |
| `Unknown` (`UNKNOWN`) | No (unclassified) | `inspect`'s or `exec`'s JSON output matches neither wire shape this library models; `ConfirmNodesReportedAsync` exhausts its own 3-attempt, 1-second-apart retry without every expected node appearing; or a node's bare published port is still unbound after the 10-attempt, 300-ms-apart read-back of `DeployAsync` step 8. |

`IsNonRetriable` is `true` only for `InvalidTopology`. `false` for every other code means **unclassified**, not
"safe to retry blindly" — a caller handling `CommandFailed` must still decide, per failure, whether that specific
command is safe to repeat.

The reason text is bounded to 2000 characters, and every control character is neutralized (replaced with a single
space; a CR LF pair collapses to one) before being embedded, so text drawn from containerlab's own `stderr` or a
topology field cannot inject a line break or escape sequence into a log line. A literal `[CLAB:` the external text
happens to contain is rewritten to `[CLAB.` first, so it can never be mistaken for the real code prefix.
`ContainerLabException.TryParseCode`/`TryGetCode` read the code back out of a reason string or an exception —
including one wrapped in an `AggregateException` or buried in an inner-exception chain, to a bounded depth of 16.

**Not every failure from this library is a `ContainerLabException`.** `DeployedContainerLab.ExecAsync`/`InspectAsync`/
`SetNetemAsync`/`ResetNetemAsync` and the lower-level `ContainerLabHelperContainer.CopyAsync`/`ExecAsync` call
straight through to Testcontainers/Docker.DotNet with no catch block translating their exceptions: a mid-operation
daemon disconnect, for example, propagates as a raw `Docker.DotNet`/Testcontainers exception, and `TryGetCode`
returns `false` for it, the same as for any exception this library did not itself throw. The same holds for the
**start of the bootstrap container** (the first container `DeployAsync`/`ValidateAsync` start, outside the helper's
retry loop): an unpullable `ImageTag` or an unreachable resource reaper surfaces there as the raw Testcontainers
exception (for example `ResourceReaperException: Initialization has been cancelled`), not as
`HelperContainerUnavailable`.

## 13. Known limitations

Everything here is a confirmed, real gap in the shipped source or its test tiers, verified against the actual files.

### 13.1 Library and tier limitations

- **Explicit `host:container` ports are not forwarded on Rancher Desktop/WSL2** ([section 5](index.md#5-reaching-deployed-nodes),
  [section 15](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/testing.md#15-rancher-desktop-and-wsl2)). They are accepted and passed through, but a node published that way is
  not reachable from the test process on such a setup; use a bare port number.
- **The helper-container retry budget is insurance for a cause that is fixed.** The mount race was root-caused to absent
  bind sources and the fix was measured on Rancher Desktop/WSL2 only
  ([section 15](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/testing.md#15-rancher-desktop-and-wsl2)); no other Docker setup was re-measured, and neither were parallel deploys
  on one daemon, which is one reason the deploy lock stays ([section 10.1](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/integration-tier.md#101-shared-labs-one-collection-one-deploy-lock)).
- **The `/etc/hosts` bind mount is best-effort — and its own warning never actually logs.** On the reference box the
  single-file bind for `/etc/hosts` fails; the helper retries without it, and inter-node hostname resolution via
  containerlab's own `/etc/hosts` entries then does not reach the host's file (nodes remain reachable by IP or
  published port). The fallback *is* designed to log a warning (`ContainerLabRunnerLog.EtcHostsBindMountUnavailable`)
  — but `ContainerLabEnvironment.DeployAsync`/`ValidateAsync` always call `ContainerLabHelperContainer.StartAsync`
  with `logger: null`, and no public API (`ContainerLabHostOptions` included) lets a caller supply one, so that
  warning never fires for any caller of this library today — confirmed in the source.
- **No reaper piggy-back** ([section 8](index.md#8-crash-safe-cleanup)): Ryuk reaps only the helper container.
  `ContainerLabOrphanSweeper.SweepOrphansAsync` is the real backstop instead, but it must be invoked explicitly — nothing
  in this library calls it automatically. It removes only labs whose helper is gone, so a lab whose process was killed
  is swept only after Ryuk has removed that helper.
- **The sweeper does not remove shared-workdir directories** under `SharedWorkdirBasePath`, nor a caller-supplied `Mgmt`
  network ([section 8](index.md#8-crash-safe-cleanup)).
- **Netem depends on the host kernel** ([section 7](index.md#7-netem-and-exec)): on the reference box it failed to load in an
  earlier measurement and loaded in a later one; the live tests probe and skip when it cannot be had.
- **The topology model covers only a fixed field subset** (no `binds`, startup-config, `groups`, `kinds`, or
  `defaults`); the lab classes deploy `linux`, `nokia_srlinux` and `vyosnetworks_vyos`, and the Gated tier
  `arista_ceos` and `cisco_iol` ([section 13.2](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/labs.md#132-what-a-lab-built-from-free-images-can-and-cannot-give),
  [section 10.10](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/labs.md#1010-the-gated-tier-ceos-and-cisco-iol)), always with the kind's default configuration.
- **Port-entry parsing accepts only a bare integer or an explicit `host:container` pair**; every other
  containerlab-valid port form throws `[CLAB:InvalidTopology]` before Docker is touched. The assigned host port is read back for
  TCP only.
- **The NetTiller tier has no recorded run and no measured cost on the current code** ([section 10](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/integration-tier.md#10-the-nettiller-integration-tier),
  [section 10.5](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/integration-tier.md#105-measured-costs)). Its labs are large (SR Linux, VyOS, the mixed lab), CI splits it by lab family,
  and every timeout is a starting value until a run on a hosted runner is observed. The VyOS image
  (`ghcr.io/gold-bull/vyos-stream:latest`) belongs to another account; where it cannot be pulled, the VyOS tests skip.

### 13.2 What a lab built from free images can and cannot give

Contributor material, moved to [docs/dev/containerlab/labs.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/labs.md#132-what-a-lab-built-from-free-images-can-and-cannot-give).

## 14. Troubleshooting

| Symptom | Likely cause | What to do |
|---|---|---|
| All Docker-backed tests show as **skipped** | No Docker engine answers at the resolved endpoint (the skip reason says which). | Start Docker or point `DOCKER_HOST` at the engine; the rule is in [Docker-backed test tiers](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/development-process.md#docker-backed-test-tiers). |
| A Docker-backed test **fails** (does not skip) with `HelperContainerUnavailable`, a Ryuk error, or a raw Docker/Testcontainers exception | By design: an engine answers, but the helper, the lab or the PostgreSQL container could not be started ([section 11.2](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/testing.md#112-skip-vs-fail-discipline); [Docker-backed test tiers](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/development-process.md#docker-backed-test-tiers)). | Read the cause in the message; check the next rows. |
| Rancher Desktop/WSL2: Testcontainers fails after about a minute with `ResourceReaperException: Initialization has been cancelled` | The resource reaper (Ryuk) is reachable at the wrong host. | Set `TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1` in the environment that runs the tests ([section 15](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/testing.md#15-rancher-desktop-and-wsl2); [`development-process.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/development-process.md#testcontainers-and-docker)). |
| A published port refuses, or hangs, although `docker ps`/`docker port` and `docker exec` agree it should work | (1) On Rancher Desktop/WSL2 the port was an explicit `host:container` entry, which is not forwarded. (2) `TESTCONTAINERS_HOST_OVERRIDE` is not set. (3) The node image removed its default route (FRRouting), so a source outside the management subnet hangs. (4) The service is gone: Docker's proxy still accepts TCP and closes before any banner. | (1) Use a bare port number ([section 5](index.md#5-reaching-deployed-nodes)). (2) Set it. (3) Restore the route with `ExecAsync` before waiting (`ClabLabs.PrepareFrrAsync`). (4) Check the service inside the node, not with a TCP connect ([section 10.4](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/integration-tier.md#104-images-credentials-and-node-facts)). |
| `[CLAB:Unknown]`: `Node 'x' has no published host port for container port N after deploy` | The Docker daemon did not report a bound host port for that container port within 10 attempts 300 ms apart (the port is not published, or the node container is not running). | Check the topology's `ports` entry and the node's state with `docker inspect`. |
| `[CLAB:DockerDaemonUnavailable]` from `DeployAsync` | No Docker client could be created for the published-port read-back (`DockerClientBuilder`: `DOCKER_HOST`, then the active context). | Fix `DOCKER_HOST` or the Docker context. |
| `[CLAB:InvalidTopology]` thrown before Docker is ever touched | A string field contains a literal `{{`/`}}`, or a port entry is neither a bare number nor `host:container`. | Fix the offending field; see [section 3](index.md#3-building-a-topology)/[section 4](index.md#4-deploy-validate-inspect-and-destroy). |
| `[CLAB:HelperContainerUnavailable]` after every retry | A bind of the helper did not take, or the helper will not start. On Rancher Desktop/WSL2 the known cause was bind sources absent from the host, now created first ([section 15](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/testing.md#15-rancher-desktop-and-wsl2)). | Retried automatically (`ContainerLabHostOptions.HelperContainerMaxStartAttempts`, default 15); check that the workdir base can be created on the Docker host and that the bind sources exist there. |
| Inter-node hostname resolution does not work, but nodes are reachable by IP/published port | The best-effort `/etc/hosts` bind mount failed and was skipped — silently, with no warning logged today ([section 13.1](#131-library-and-tier-limitations)). | Expected on this class of Docker setup; use IP or the published port instead of a hostname. |
| `SetNetemAsync`/`ResetNetemAsync` throws `[CLAB:CommandFailed]` with `No such container` | The deployed topology's own resolved `Prefix` is threaded through automatically; if this still happens, verify the lab was actually deployed through `ContainerLabEnvironment.DeployAsync` and not constructed some other way. | See [section 7](index.md#7-netem-and-exec) for how the node reference is resolved. |
| `SetNetemAsync` returns successfully but the impairment seems to have no effect, or the netem tests are skipped | `sch_netem` may be missing from the host kernel while containerlab still reports success. | Measure it (`ping` across the link before and after); the tests do that and skip with the observation that failed ([section 7](index.md#7-netem-and-exec)). |
| The VyOS tests are skipped with "not present locally and cannot be pulled" | The registry denied or does not know the image (`NETTILLER_IT_VYOS_IMAGE` or the default). | Pull or build the image locally, or set `NETTILLER_IT_VYOS_IMAGE`. A malformed reference or an image that will not boot fails instead. In the mixed lab only the three cases that need VyOS are skipped ([section 10.7](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/labs.md#what-the-mixed-lab-is)). |
| A `ping` across the lab succeeds although no route was configured (Rancher Desktop/WSL2) | The machine's network proxy answers an echo request that leaves a container through the management default route, with a TTL of 63 ([section 15.4](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/testing.md#154-also-seen-on-this-setup)). | Judge a reply by its TTL: one that crossed N routers carries the sender's initial TTL less N (BusyBox starts at 64, so 62 across two routers), as the traffic tests do ([section 10.7](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/labs.md#the-traffic-check-and-the-rancher-ping-proxy)). |
| An FRR login fails with the correct-looking password | The image locks the `admin` password. | Run `ClabLabs.PrepareFrrAsync` (it sets the password with `chpasswd` and restores the default route) before the SSH wait. |
| A new test class fails `CollectionCoverageTests` | It does not carry `[Collection(ContainerLabCollectionDefinition.NAME)]`. | Add the attribute ([section 10.1](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/integration-tier.md#101-shared-labs-one-collection-one-deploy-lock)). |
| A new live class fails `LabTraitCoverageTests` (in the standalone `Live/` folder, `LiveTraitCoverageTests`) | It has no `Lab` trait, more than one, or a `Lab` trait without `Category=ContainerLab`; a standalone router class also lacks `Category=Docker`. | Give it exactly one `[Trait("Lab", "<family>")]` next to `[Trait("Category","ContainerLab")]` (and, in the standalone folder, `[Trait("Category","Docker")]`) ([section 10.3](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/integration-tier.md#103-the-lab-classes)). |
| Orphaned containers or networks remain after a crashed or interrupted test run | No reaper piggy-back exists, so Ryuk reaps only the helper container ([section 8](index.md#8-crash-safe-cleanup)/[section 13.1](#131-library-and-tier-limitations)). | Prefer `ContainerLabOrphanSweeper.SweepOrphansAsync()` ([section 8](index.md#8-crash-safe-cleanup)): it removes the leftovers of labs whose helper is gone and leaves live labs alone. The manual recipe below removes **everything** carrying the label, live labs included, so use it only when nothing else is using the daemon. **Against the Docker daemon, not your own shell** (the workdir and the containers live on the daemon host, which is a different machine/distro than your shell on Rancher Desktop/WSL2): list and remove containers first — `docker ps -aq --filter "label=goldbull.containerlab" \| xargs -r docker rm -f` (a key-exists filter — the label's value is the resolved lab name, not a fixed `true`; or filter on containerlab's own `label=containerlab=<lab-name>`) — *then* remove networks, since a network with live endpoints will not delete — `docker network ls --filter "name=clab-mgmt-" -q \| xargs -r docker network rm`; the shared workdir is not swept by `SweepOrphansAsync` either (a deliberate scope cut), so remove it with a throwaway container against the same daemon, not a local `rm`, e.g. `docker run --rm -v /tmp/goldbull-containerlab:/w alpine rm -rf /w/<lab-id>` (adjust the host path for a non-default `SharedWorkdirBasePath`). |

## 15. Rancher Desktop and WSL2

Contributor material, moved to [docs/dev/containerlab/testing.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/testing.md#15-rancher-desktop-and-wsl2).

### 15.1 Only Docker-assigned host ports are forwarded

Contributor material, moved to [docs/dev/containerlab/testing.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/testing.md#151-only-docker-assigned-host-ports-are-forwarded).

### 15.2 Bind sources must exist on the host

Contributor material, moved to [docs/dev/containerlab/testing.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/testing.md#152-bind-sources-must-exist-on-the-host).

### 15.3 `TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1` is required

Contributor material, moved to [docs/dev/containerlab/testing.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/testing.md#153-testcontainers_host_override127001-is-required).

### 15.4 Also seen on this setup

Contributor material, moved to [docs/dev/containerlab/testing.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/testing.md#154-also-seen-on-this-setup).
