# ContainerLab — testing

## 11. Testing

The test projects and what each covers are listed in [section 2](../../guide/containerlab/index.md#2-projects-packages-and-layering); the rules below
apply to all of their Docker-backed tests, including the kernel-backed Port/Down tier of
`NetTiller.Integration.Workflow.Tests` ([section 10.3](integration-tier.md#103-the-lab-classes)).

### 11.1 Environment variables

**No environment variable switches a ContainerLab tier on or off.** Every Docker-backed test decides for itself
([section 11.2](#112-skip-vs-fail-discipline)): it runs when a Docker engine answers and skips when none does. (The
earlier per-tier opt-in variables are gone; no code reads them any more.) The variables that still matter:

| Variable | Read by | Meaning |
|---|---|---|
| `TESTCONTAINERS_HOST_OVERRIDE` | Testcontainers (the helper container and its resource reaper, Ryuk, and the PostgreSQL container of `NetTiller.Integration.Workflow.Tests`), so every lab | Set to `127.0.0.1` on Rancher Desktop/WSL2, where it is **required**: without it Ryuk's initialization times out, which is a container start failure and therefore a test *failure*, not a skip ([section 15](#15-rancher-desktop-and-wsl2)). It also decides the `Host` that `GetNodeEndpoint` returns. No test code sets it; the failure and skip reasons name it. |
| `DOCKER_HOST` | The Docker client of the engine probe, the orphan sweeper and the port read-back | The standard variable. The probe caches its answer per value of it. |
| `NETTILLER_IT_MIKROTIK_IMAGE` | `MikroTikRouterLab` of the standalone `Live/` folder, and `MikroTikLab` (through `ClabLabs.ResolveMikroTikImageAsync`) of the `ContainerLab/` folders of the Workflow and DTFx projects | Overrides the default `evilfreelancer/docker-routeros@sha256:f8a8...` (pinned by digest, RouterOS 7.23.8). An unset or empty value selects the default. A pull the registry denies or does not know skips the tests of `MikroTikLiveTests` and `MikroTikContainerLabTests`; any other pull failure fails them, and a malformed value fails them too. The version assertion of the classes then only asks for a `7.` version, because the exact version is that of the default image. |
| `NETTILLER_IT_VYOS_IMAGE` | The VyOS lab (`VyosLab`) and the mixed lab (`MixedLab`) of the `ContainerLab/` folders of `NetTiller.Integration.Workflow.Tests` and `NetTiller.Integration.DTFx.Tests`, and `VyosRouterLab` of the standalone `Live/` folder | Overrides the default `ghcr.io/gold-bull/vyos-stream:latest`. A pull the registry denies or does not know skips the tests of `VyosLab`; the mixed lab instead deploys without its `vyos` node and skips only the three cases that need it ([section 10.7](labs.md#what-the-mixed-lab-is)). A malformed value fails both. |
| `NETTILLER_IT_RECORD` | The record test of the standalone live classes for Linux, FRR, SR Linux, VyOS and MikroTik RouterOS | Unset by default. Names the folder that receives the scrubbed session transcript and the results of the run; the committed fixtures and their replay are described in [`nettiller/integration-tiers.md` section 13.6](../nettiller/integration-tiers.md#136-the-standalone-integration-project-testnettillerintegrationstandalone). |
| `NETTILLER_IT_CEOS_IMAGE` | `CeosRouterLab` of the standalone `Live/` folder (the Gated tier, [section 10.10](labs.md#1010-the-gated-tier-ceos-and-cisco-iol)) | Overrides the default local tag `nt-it-ceos:local`. Never pulled: a tag that is absent from the local image store skips the tests of `AristaEosLiveTests` with the import instructions; a present image whose lab fails fails them. Not set by CI, which never selects the tier. |
| `NETTILLER_IT_IOL_IMAGE` | `IolRouterLab` of the standalone `Live/` folder (the Gated tier) | Overrides the default local tag `nt-it-iol:local`. The same rule as for cEOS, with the vrnetlab build instructions in the skip reason. |

NetTiller's own Docker tiers have further `NETTILLER_IT_*` settings (a bring-your-own SSH host such as `NETTILLER_IT_HOST`,
image overrides); they are documented in
[`nettiller/integration-tiers.md` section 13.6](../nettiller/integration-tiers.md#136-the-standalone-integration-project-testnettillerintegrationstandalone).

### 11.2 Skip-vs-fail discipline

Every Docker-backed fixture asks the same question first. `DockerEngineProbe` (the test library `ContainerLab.Testing`,
`test/foundation/ContainerLab/Testing`, which the Docker-backed test projects reference directly or through
`NetTiller.TestKit`) pings the Docker engine with a 5-second limit through `new DockerClientBuilder().Build()` (the same
client `ContainerLabOrphanSweeper` and the port read-back use, so they all look at the same endpoint) and caches the
answer per process, keyed by `DOCKER_HOST`. It never throws; every failure is a status, and when no engine answers the
status carries a reason that names the endpoint and the `TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1` hint. The skip-or-fail
rule it feeds is that of [Docker-backed test tiers](../development-process.md#docker-backed-test-tiers); the cases of this
library:

| Situation | Result |
|---|---|
| An engine answers, but the helper container or a lab cannot be started, deployed or prepared (a Ryuk initialization timeout, `HelperContainerUnavailable`, a failed `validate`, a deploy error), or the PostgreSQL container of the workflow tests cannot be started | **Fail**, with the cause and the same hint |
| A lab deployed, but a published port never accepts a TCP connection (or never sends its SSH banner) | **Fail** |
| A prerequisite that the topology build skips on purpose: the VyOS image, and the RouterOS image of the standalone live tier and of the Workflow and DTFx lab tiers, when the registry denies the pull or does not know the image | **Skip**, with the registry's reason (the mixed lab still deploys, without its VyOS node, and skips only the cases that need it) |
| The image of a Gated class (cEOS, IOL) is absent from the local image store (never pulled) | **Skip**, with the tag, the instructions to import or build it and the variable that names another tag ([section 10.10](labs.md#1010-the-gated-tier-ceos-and-cisco-iol)); a present image whose lab fails to deploy or whose router does not answer **fails** |
| A capability of the host kernel the test needs: netem | **Skip**, with the first probe observation that did not hold |

How the fixtures apply it:

- **`ContainerLabFixture`** (`ContainerLab.Tests`) probes the engine and then runs `ContainerLabEnvironment.ValidateAsync`
  on a trivial one-node topology: a helper container and `containerlab validate`, never a full `deploy`; a failure
  there is a *failure* of every test that asks. Tests deploy through `ContainerLabFixture.DeployAsync`, which is
  `ContainerLabEnvironment.DeployAsync` under the machine-wide deploy lock ([section 10.1](integration-tier.md#101-shared-labs-one-collection-one-deploy-lock)).
- **`ClabLabFixture`** (`NetTiller.Integration.Workflow.Tests`, `ContainerLab/` folder) probes the engine, then deploys
  and prepares the class's shared lab on first use ([section 10.1](integration-tier.md#101-shared-labs-one-collection-one-deploy-lock));
  failure is cached for the class.
- **`KernelLabFixture`** (`NetTiller.Integration.Workflow.Tests`) does the same for the assembly-wide kernel lab.
  `NetTiller.Integration.DTFx.Tests` has a twin of this fixture and of `ClabLabFixture`.
- **`RouterLab`** (`NetTiller.Integration.Standalone.Tests`, `Live/`) checks the environment first
  (`RouterLabPrecheck`): no Docker engine skips every test of the class with the reason; an engine on a WSL kernel without
  `TESTCONTAINERS_HOST_OVERRIDE` fails them at once with the hint instead of after the reaper's 60-second timeout. Once an
  engine answers, a lab that cannot be deployed or prepared, or a node whose SSH port never answers, fails every test of
  the class (the failure is cached). Its deploy runs under the machine-wide deploy lock. The RouterOS lab prepares its
  fresh router after the SSH banner is seen and before the first NetTiller session; a router that never answers the
  preparation, or refuses the new password, fails the class like a node whose port never answers
  ([section 10.8](labs.md#108-the-routeros-node-of-the-standalone-live-tier)); `MikroTikLab` of the Workflow and DTFx projects does
  the same in its `PrepareAsync` ([section 10.9](labs.md#109-the-routeros-node-of-the-workflow-and-durable-task-lab-tiers)).
- **`GatedRouterLab`** (`NetTiller.Integration.Standalone.Tests`, `Live/`) is a `RouterLab` whose image is looked for in the local image store and never pulled: absent skips, present-but-broken fails, and the router must answer a login and `show version` before the first test ([section 10.10](labs.md#1010-the-gated-tier-ceos-and-cisco-iol)).
- **`NetTillerPostgreSqlFixture`** (`NetTiller.Integration.Workflow.Tests`) is the one PostgreSQL container of the whole
  assembly, an xUnit assembly fixture that never throws: skip when no engine answers, fail when one answers but the
  container cannot be started. Every workflow test of the project needs it, the lab classes included. A class fixture
  derived from `PostgreSqlHostFixture` (`WorkflowFixture`, `PortDownFixture`, `KernelPortDownFixture`) cannot skip from
  its own `InitializeAsync` (xUnit reports that as a failure), so its `Host` getter raises the skip or the failure
  inside the test.
- **`ContainerLabNetTillerFixture`** (`ContainerLab/Fixtures`) applies the same probe-then-`validate` rule as
  `ContainerLabFixture`; it is kept with its own self-tests, and no live class uses it today.

### 11.3 Running each tier

`ContainerLab.Tests`' Docker tests carry `[Trait("Category","Docker")]`: **the same trait name** NetTiller's own
Docker-tier classes (the kernel-backed Port/Down tier included) use elsewhere in this solution, so
`dotnet test --filter-trait "Category=Docker"` run from the repository root matches several unrelated tiers at once;
scope to one project's `.csproj` to run just one. The NetTiller ContainerLab integration tier's live classes instead
carry their own `[Trait("Category","ContainerLab")]`, deliberately separate, because its helper container needs
`--privileged` plus host network and host PID (strictly more permissive than the plain Docker tier) and one
`[Trait("Lab", ...)]` naming their lab family ([section 10.3](integration-tier.md#103-the-lab-classes)). The self-tests of that folder carry
no trait.

```bash
export TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1    # required on Rancher Desktop/WSL2 (section 15); leave unset where the reaper is reachable

# ContainerLab.Tests, Docker tier included (it skips by itself when no engine answers)
dotnet test --project test/foundation/ContainerLab/ContainerLab.Tests.csproj

# only its Docker tier, or everything except it (no Docker touched)
dotnet test --project test/foundation/ContainerLab/ContainerLab.Tests.csproj --filter-trait "Category=Docker"
dotnet test --project test/foundation/ContainerLab/ContainerLab.Tests.csproj --filter-not-trait "Category=Docker"

# the NetTiller ContainerLab live classes, one lab family of them, or everything else of that project
dotnet test --project test/nettiller/Integration/Workflow/NetTiller.Integration.Workflow.Tests.csproj --filter-trait "Category=ContainerLab"
dotnet test --project test/nettiller/Integration/Workflow/NetTiller.Integration.Workflow.Tests.csproj --filter-trait "Lab=Mixed"
dotnet test --project test/nettiller/Integration/Workflow/NetTiller.Integration.Workflow.Tests.csproj --filter-not-trait "Category=ContainerLab"

# the same tier of the Durable Task project, and the router classes of the standalone project
dotnet test --project test/nettiller/Integration/DTFx/NetTiller.Integration.DTFx.Tests.csproj --filter-trait "Category=ContainerLab"
dotnet test --project test/nettiller/Integration/Workflow/NetTiller.Integration.Workflow.Tests.csproj --filter-trait "Lab=MikroTik"
dotnet test --project test/nettiller/Integration/DTFx/NetTiller.Integration.DTFx.Tests.csproj --filter-trait "Lab=MikroTik"
dotnet test --project test/nettiller/Integration/Standalone/NetTiller.Integration.Standalone.Tests.csproj --filter-trait "Category=ContainerLab"
dotnet test --project test/nettiller/Integration/Standalone/NetTiller.Integration.Standalone.Tests.csproj --filter-trait "Lab=MikroTik"
```

Excluding the ContainerLab classes does not make `NetTiller.Integration.Workflow.Tests` Docker-free: every workflow test
of the project needs its PostgreSQL container, and skips without an engine like the lab classes do.

There is no rule left against running the tiers at the same time against one Docker daemon: the orphan sweeper only
removes labs whose helper is gone ([section 8](../../guide/containerlab/crash-safe-cleanup-bridge-and-integration-tier.md#8-crash-safe-cleanup)), and a machine-wide deploy lock keeps separate
test processes from deploying at the same moment ([section 10.1](integration-tier.md#101-shared-labs-one-collection-one-deploy-lock)).
Tiers that run together still compete for CPU, which stretches every time ([section 10.5](integration-tier.md#105-measured-costs)).

CI builds the solution once in Release, hands the build output to the test jobs, runs each test project with
`--no-build` (the ContainerLab tier split by its `Lab` trait, [section 10.7](labs.md#measured-costs-and-ci)), and packs last;
see [CI pipeline](../ci.md#ci-pipeline) and
[Docker-backed test tiers](../development-process.md#docker-backed-test-tiers) for the jobs.

## 15. Rancher Desktop and WSL2

This repository's reference dev box runs Docker through Rancher Desktop on WSL2 (kernel `6.6.87.2-microsoft-standard-WSL2`,
no KVM, no passwordless `sudo`). Three of its behaviours shaped this library; all were established by live measurement
on this box, and none is specific to containerlab. The
third was seen again later: without the override, the PostgreSQL container of the workflow tests fails to start
with `ResourceReaperException: Initialization has been cancelled`.

### 15.1 Only Docker-assigned host ports are forwarded

Rancher Desktop makes a container's published port reachable from the WSL distribution only when the Docker daemon
assigned the host port. An explicit `host:container` mapping shows up correctly in `docker ps` (and the service listens
inside the container), but a connect from the WSL side is refused. `ContainerLab` therefore leaves bare ports bare and
reads the assigned port back from the Docker API (`ResolveAssignedHostPortsAsync`); an explicit entry is passed through
and inherits the limitation. Details are in
[section 5](../../guide/containerlab/index.md#5-reaching-deployed-nodes).

### 15.2 Bind sources must exist on the host

This is the root cause of the "helper-container mount race". On Rancher Desktop/WSL2 a
bind mount whose **host source does not exist** (`/var/run/netns`, `/var/lib/docker/containers`, an uncreated workdir)
is turned into a private per-container `tmpfs` instead of a shared directory (two containers bound to the same absent
path never see each other's files), and it also makes the container's *other* binds, `docker.sock` and the workdir,
fail intermittently. In the measurement, a helper with those sources absent had working `docker.sock` and workdir
binds only in a minority of starts; a helper that bound only `docker.sock` and the workdir, or all four binds with the
sources created first, had them in every start measured.

A delay between creating and starting the container did not help. The fix is `ContainerLabHelperContainer.EnsureHostDirectoriesAsync`
([section 4](../../guide/containerlab/index.md#4-deploy-validate-inspect-and-destroy), step 3): a throwaway container binds the always-existing
top-level directories (`/tmp`, `/run`, `/var`), one reliable bind each, and creates the missing directories through
them, so the helper's real binds all have existing sources. The helper binds the workdir's *parent* and creates the
per-lab directory from inside. The workdir matters beyond the helper: the node containers of vendor kinds bind files
the helper wrote (SR Linux's `topology.yml`, VyOS's config directory), so those sources must be real host paths too.
Harmless where the daemon creates missing sources on the host itself. All mounts still go through one
`HostConfig.Binds` list; a mix of the typed mount API and raw binds had also corrupted the socket bind in the library's
original spike. The retry budget stays as insurance ([section 4](../../guide/containerlab/index.md#4-deploy-validate-inspect-and-destroy)).

### 15.3 `TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1` is required

Why the host is wrong, the failure it causes and the setting are in [Testcontainers and
Docker](../development-process.md#testcontainers-and-docker). In this library the Ryuk timeout is a container start
failure, which the tests report as a **failure** ([section 11.2](#112-skip-vs-fail-discipline)). With the override, the
helper's `Hostname`, and so the `Host` of every `GetNodeEndpoint`, is `127.0.0.1` ([section
11.1](#111-environment-variables)). Disabling Ryuk instead (`TESTCONTAINERS_RYUK_DISABLED=true`) also removes what
[section 8](../../guide/containerlab/crash-safe-cleanup-bridge-and-integration-tier.md#8-crash-safe-cleanup) relies on: with no reaper, the helper of a crashed process (`sleep infinity`) keeps
running, so the sweeper keeps treating its lab as live.

### 15.4 Also seen on this setup

- The single-file `/etc/hosts` bind of the helper fails with `not a directory`; the helper retries without it
  ([section 13.1](../../guide/containerlab/troubleshooting.md#131-library-and-tier-limitations)).
- A node image that deletes its default route (FRRouting) leaves a published port hanging for a source outside the
  management subnet, because Rancher Desktop's host switch dials the VM's address ([section 10.4](integration-tier.md#104-images-credentials-and-node-facts)).
- Docker's userland proxy keeps accepting TCP on a published port after the service behind it is gone ([section 10.4](integration-tier.md#104-images-credentials-and-node-facts)).
- Rancher Desktop's network proxy answers ICMP echo requests that leave a container through its management default route
  (reply TTL 63), even for an address that exists only inside the lab, so a `ping` can succeed with no route to the
  target. Observed on this setup only ([section 10.7](labs.md#the-traffic-check-and-the-rancher-ping-proxy)).
- `sch_netem` failed to load in an earlier measurement and loaded in a later one ([section 7](../../guide/containerlab/index.md#7-netem-and-exec)).
