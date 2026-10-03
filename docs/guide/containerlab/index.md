# ContainerLab: Container-Based Network Test Labs

> **Scope**: This guide documents `ContainerLab`, a library that drives [containerlab](https://containerlab.dev/) —
> a CLI tool for building container-based network topologies — from .NET, and `NetTiller.ContainerLab`, the small
> bridge that lets a deployed lab node become a [NetTiller](../nettiller/index.md) connection target, together with the test
> libraries (`ContainerLab.Testing`, `NetTiller.TestKit`) and the NetTiller test tiers built on them. Coding standards are
> not restated here; see [`code-standards.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/code-standards.md).
> Layering rules are in [`architecture.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/architecture.md).

`ContainerLab` lets any project's tests in this solution spin up a real, multi-node container network topology, use
it, and tear it down, in the spirit of [Testcontainers](https://dotnet.testcontainers.org/) — but for a whole
network lab rather than a single container. NetTiller is the first consumer: its standalone live tier, its workflows and
steps (`NetTiller.Workflow`, `NetTiller.Workflow.Steps`) and its Durable Task orchestrations
([`dtfx/index.md`](../dtfx/index.md)) are tested against real labs instead of only a scripted or single-container SSH
target.

## 1. What it is and why it exists

containerlab has no .NET client and no Docker-API-level SDK — it is a CLI-only Go binary. Rather than reimplement a
client against its internal data model, `ContainerLab` wraps the real, pinned `containerlab` CLI: it runs
`containerlab` itself inside a Testcontainers-managed **helper container** (the officially published
`ghcr.io/srl-labs/clab:0.79.0` image), which talks to the same Docker daemon as the test process over a bind-mounted
`/var/run/docker.sock`. This needs no host install of containerlab, no `sudo`, and no SUID bit — the only backend that
is exercisable on this repository's reference dev box ([section 15](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/testing.md#15-rancher-desktop-and-wsl2)), which has no KVM
and no passwordless `sudo`. The consequence for which images can run is spelled out in
[section 13.2](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/labs.md#132-what-a-lab-built-from-free-images-can-and-cannot-give): vendor images that boot as ordinary
containers (Nokia SR Linux, VyOS, FRRouting) work; images that wrap a virtual machine need KVM and do not.

The library is a standalone `src/foundation/` project: no reference to any product, and it ships as a real, packable
NuGet package (`GoldBull.ContainerLab`), not test-only fixtures under `test/`. Any project's unit or integration tests in
this solution can reference it directly; outside the solution, add the package
(`dotnet add package GoldBull.ContainerLab`, plus `GoldBull.NetTiller.ContainerLab` for the NetTiller bridge; see
[Getting started](../getting-started.md)).

## 2. Projects, packages, and layering

| Project | Path | Namespace | Tier | Purpose | Depends on |
|---|---|---|---|---|---|
| `ContainerLab` | `src/foundation/ContainerLab/` | `GoldBull.ContainerLab` | Foundation | Topology model, fluent builder, hand-rolled YAML emitter, template-injection guard, helper-container runner, inspect/exec parsing, the published-port read-back, wait strategies, netem, the orphan sweeper, the `[CLAB:Code]` failure taxonomy. | `Testcontainers` (`PackageReference`, a **runtime** dependency, not test-only) |
| `NetTiller.ContainerLab` | `src/nettiller/ContainerLab/` | `GoldBull.NetTiller.ContainerLab` | Library (nettiller product) | One extension method bridging a deployed node into a `NetTillerOptions` connection target. | `ContainerLab` (foundation, always allowed), `NetTiller.Core` (same product) |

Neither project sets `IsPackable` itself, so both default to packable in a Release build, like any other
non-test-non-App project in this solution.

**Naming is product-first.** Like every other nettiller-product project name, the bridge's name starts with
`NetTiller.` (`NetTiller.Workflow`, `NetTiller.Templates.TextExtract`, ...); the suffix names the foundation library it adapts
NetTiller to. Its folder, `src/nettiller/ContainerLab/`, is named after that library, so the two names differ:

- **Tier and product membership are derived from path**, never from name (see [`architecture.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/architecture.md#tiers)).
  `NetTiller.ContainerLab` sits under `src/nettiller/`, so it classifies as a nettiller-product Library project for
  every dependency-rule purpose, exactly like `NetTiller.Workflow.Steps`.
- **Namespace is derived from the project's own name**, following the ordinary `GoldBull.<ProjectName>` rule with no
  override (no `MSBuildProjectNameForNamespace` is set in a `Directory.Build.props` anywhere under
  `src/nettiller/ContainerLab/`): the project file is named `NetTiller.ContainerLab.csproj`, so its root namespace is
  `GoldBull.NetTiller.ContainerLab` — confirmed directly in the shipped source.
- The dependency it carries (`ContainerLab`, a foundation library) is not something any other `NetTiller.*` project
  needs, which is the whole reason this is a separate package rather than folded into `ContainerLab` itself or into
  `NetTiller.Core`.

Test projects:

| Test project | Path | Covers |
|---|---|---|
| `ContainerLab.Tests` | `test/foundation/ContainerLab/` | Unit tests for the topology builder/writer/validator, `ContainerLabArgumentBuilder`, `ContainerLabHostOptions`' defaults, the helper's `/etc/hosts`-failure text matcher and workdir-path helpers, exec/inspect JSON parsing, the published-port read-back parser (`ExtractHostPort`), wait strategies, netem options, the orphan sweeper's pure selection logic (`SelectOrphans`, `IsLiveHelperState`), the fixture's skip-vs-fail rules, and the Docker engine probe — all without Docker — plus a `[Trait("Category","Docker")]` tier, serialized in the `"ContainerLab Docker"` xUnit collection (`ContainerLabDockerCollectionDefinition`, `DisableParallelization = true`), that deploys a real lab, runs `exec` against real nodes, and confirms `SweepOrphansAsync` removes a lab whose helper was reaped while leaving a live lab untouched. No environment variable gates that tier ([section 11](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/testing.md#11-testing)). |
| `NetTiller.ContainerLab.Tests` | `test/nettiller/ContainerLab/` | The bridge's own unit tests (`NetTillerContainerLabExtensionsTests`: the extension method and its pure `ResolveNetTillerOptions` mapping), without a real deployed lab. |
| `NetTiller.Integration.Workflow.Tests` | `test/nettiller/Integration/Workflow/` | Its `ContainerLab/` folder (namespace `GoldBull.Integration.NetTiller.ContainerLab`): the real NetTiller workflows against real containerlab-deployed nodes, plus the self-tests of the folder's fixtures ([section 10](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/integration-tier.md#10-the-nettiller-integration-tier)). Its kernel-backed Port/Down tier also deploys a lab ([section 10.3](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/integration-tier.md#103-the-lab-classes)). |
| `NetTiller.Integration.DTFx.Tests` | `test/nettiller/Integration/DTFx/` | Its `ContainerLab/` folder (namespace `GoldBull.Integration.NetTiller.ContainerLab`): the same lab families as the workflow project, run as Durable Task orchestrations ([`dtfx/index.md`](../dtfx/index.md)), with a set of fixtures of its own. Its kernel-backed Port/Down tier also deploys a lab. |
| `NetTiller.Integration.Standalone.Tests` | `test/nettiller/Integration/Standalone/` | Its `Live/` folder (namespace `GoldBull.Integration.NetTiller.Standalone`): the router classes `FrrLiveTests`, `MikroTikLiveTests`, `SrlLiveTests` and `VyosLiveTests` (`Category=ContainerLab`) deploy one real router node each and drive it through the public NetTiller API alone, with no workflow engine ([`nettiller/integration-tiers.md` section 13.6](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/integration-tiers.md#136-the-standalone-integration-project-testnettillerintegrationstandalone)). |

Two test libraries are shared by these projects. They are plain libraries, not test projects (a name without the `.Tests`
suffix gets no test host), and a consumer that uses their internal types names itself in an `InternalsVisibleTo` item of
the library's project file:

| Test library | Path | Namespace | Holds | Referenced by |
|---|---|---|---|---|
| `ContainerLab.Testing` | `test/foundation/ContainerLab/Testing/` | `GoldBull.ContainerLab.Testing` | `DockerEngineProbe` (is a Docker engine reachable) and `ContainerLabDeployLock` (the machine-wide deploy lock). Declares `Testcontainers` and no project reference. | `ContainerLab.Tests` and `NetTiller.TestKit`; the NetTiller test projects reach it through `NetTiller.TestKit` |
| `NetTiller.TestKit` | `test/nettiller/TestKit/` | `GoldBull.NetTiller.TestKit` | The transcript simulators and captured device output (`TestDoubles/`); the in-process SSH server and the OpenSSH target and lab fixtures (`Fixtures/`); the helpers of the live tier (`Live/`); driver registries and normalizers for tests (`Drivers/`); the contract scenario sets of the SSH channel provider, the session write gate and the connection guard (`Contracts/`) and the xunit entry points of the contract suites (`Adapters/`). The fake clock (`ManualTimeProvider`), the fake device and the other contract scenario sets are public types of the test-support package `NetTiller.Testing`, which the kit references. Detail: [`nettiller/testing.md` section 13.2](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/nettiller/testing.md#132-test-doubles-nettillertestkit-and-testnettillercoretestdoubles). | Most NetTiller test projects, the tests of the sample packages and the three `NetTiller.Integration.*.Tests` projects among them |

`NetTiller.TestKit` references `NetTiller.Core`, the test-support package `NetTiller.Testing`, the umbrella driver package
`NetTiller.Drivers`, the two transport packages and `ContainerLab.Testing`, and never the workflow engine, the Durable Task
product or ASP.NET Core (`NetTillerStandaloneRuleTests`, see [`architecture.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/architecture.md#enforcement)).

Dependency edges this feature introduces:

```
ContainerLab                    → foundation only (zero hand-written ProjectReferences; just the Testcontainers package)
NetTiller.ContainerLab           → ContainerLab (foundation, always allowed) + NetTiller.Core (same product, ordinary intra-product edge)
NetTiller.Integration.Workflow   → both of the above, plus NetTiller.TestKit and its pre-existing NetTiller.Workflow*/Workflow.Store.PostgreSQL(.Tests) references
ContainerLab.Testing            → no project (just the Testcontainers package)
NetTiller.TestKit                → NetTiller.Core, NetTiller.Testing, NetTiller.Drivers, NetTiller.Protocol.Ssh, NetTiller.Protocol.Telnet, ContainerLab.Testing
```

No cross-product edge is introduced beyond the ordinary "any project → foundation" rule: `NetTiller.ContainerLab`'s
reference to `NetTiller.Core` is an intra-product edge (both are nettiller-product Library projects), not one of the
sanctioned cross-product exceptions in [`architecture.md`](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/architecture.md#the-sanctioned-cross-product-exceptions).

The Docker engine probe (`DockerEngineProbe`) and the machine-wide deploy lock (`ContainerLabDeployLock`) are shared
through the project reference to `ContainerLab.Testing`, never by linking source files into each project: a project file
under `test/` that compiles a linked source file fails `BuildSystemInvariantTests`. The library lives under `foundation`
so that the foundation test project never needs a file of a product's test tree. The tests of the probe itself stay in
`ContainerLab.Tests` (`test/foundation/ContainerLab/Fixtures/Shared`).

**`Directory.Packages.props`**: the `Testcontainers` `PackageVersion` entry (`4.15.0`, MIT) moved from "Test
Dependencies" to "Runtime Dependencies" — the first time this repository ships it as a real, non-test dependency.
`Testcontainers.PostgreSql` (the Workflow/OpsRotaPlus Postgres store tiers' own dependency, still test-only) stays
pinned to the same `4.15.0` version line.

No third-party YAML library and no JSON-schema-validation package were added: the topology document is emitted by a
small hand-rolled writer ([section 3](#3-building-a-topology)), and the topology is validated by the real, pinned
`containerlab validate` command ([section 4](#4-deploy-validate-inspect-and-destroy)), not a vendored schema copy.

## 3. Building a topology

A fluent builder assembles an immutable `ContainerLabTopology`:

```csharp
ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("lab1")
    .AddNode("n1", kind: "linux", image: "alpine:3.20")
    .AddNode("n2", kind: "linux", image: "alpine:3.20")
    .AddLink("n1:eth1", "n2:eth1")
    .Build();
```

`ContainerLabTopologyBuilder.Create(name)` starts the builder; `WithPrefix(prefix)` and `WithMgmt(mgmt)` set optional
top-level fields; `AddNode(name, kind?, image?, ports?, env?, labels?, cmd?, capAdd?)` adds a node (every collection
argument is copied at the time of the call); `AddLink(endpointA, endpointB)` adds a `"node:iface"`-to-`"node:iface"`
link; `Build()` returns the immutable, independent `ContainerLabTopology`.

The internal `ContainerLabTopologyDocumentWriter.Write(topology)` renders that model into the YAML document
containerlab reads. For the topology above, the rendered document is (confirmed field-for-field against the real
writer):

```yaml
name: "lab1"
topology:
  nodes:
    "n1":
      kind: "linux"
      image: "alpine:3.20"
    "n2":
      kind: "linux"
      image: "alpine:3.20"
  links:
    - endpoints: ["n1:eth1", "n2:eth1"]
```

Adding a prefix, a management network, and a node with ports/env/labels/cmd/capabilities:

```csharp
ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("lab1")
    .WithPrefix("myprefix")
    .WithMgmt(new ContainerLabMgmtNetwork { Network = "lab-mgmt", Ipv4Subnet = "auto" })
    .AddNode("n1",
        kind: "linux", image: "alpine:3.20",
        ports: ["2222"],
        env: new Dictionary<string, string> { ["KEY"] = "value" },
        labels: new Dictionary<string, string> { ["team"] = "netops" },
        cmd: "/bin/sh -c 'sleep infinity'",
        capAdd: ["NET_ADMIN"])
    .AddNode("n2", kind: "linux", image: "alpine:3.20")
    .AddLink("n1:eth1", "n2:eth1")
    .Build();
```

renders to (the field order the writer actually emits — `kind`, `image`, `ports`, `env`, `labels`, `cmd`,
`cap-add`):

```yaml
name: "lab1"
prefix: "myprefix"
mgmt:
  network: "lab-mgmt"
  ipv4-subnet: "auto"
topology:
  nodes:
    "n1":
      kind: "linux"
      image: "alpine:3.20"
      ports:
        - "2222"
      env:
        "KEY": "value"
      labels:
        "team": "netops"
      cmd: "/bin/sh -c 'sleep infinity'"
      cap-add:
        - "NET_ADMIN"
    "n2":
      kind: "linux"
      image: "alpine:3.20"
  links:
    - endpoints: ["n1:eth1", "n2:eth1"]
```

`CapAdd`/`cap-add` (Linux capabilities, for example `NET_ADMIN`) exists because the NetTiller integration tier
([section 10](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/integration-tier.md#10-the-nettiller-integration-tier)) needs a node that can run `ip link set ... down/up` against its own
interfaces. Live measurement showed that containerlab starts nodes of the `linux` kind
**privileged by default**: `ip link set` works with no `cap-add` at all, and the tier's nodes still declare
`NET_ADMIN` only to document the intent. Leaving it out is therefore not a way to make a node's remediation fail; the
tier uses an OpenSSH node whose user has no `sudo` rights, driven by a credential domain with no enable secret, for
that ([section 10.3](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/integration-tier.md#103-the-lab-classes)).

**The emitter is a fixed, hand-rolled subset of containerlab's schema, not a general YAML library** — deliberately,
to avoid a new third-party dependency's own AOT-compatibility risk. The library's own code is built with the trim and
AOT analyzers on; the package does not claim AOT compatibility, because Testcontainers, which drives the helper
container, is not safe for it. It models exactly:

- top level: `name`, `prefix`
- `mgmt`: `network`, `ipv4-subnet`, `ipv6-subnet` (the literal string `"auto"` is a valid subnet value per
  containerlab's own topology schema)
- a node: `kind`, `image`, `ports`, `env`, `labels`, `cmd`, `cap-add`
- a link: `endpoints` (exactly two, or `ContainerLabTopologyDocumentWriter.Write` throws `ArgumentException`)

**Not modeled**: `binds`, startup-config, `groups`, `kinds`, or `defaults`. That has not kept vendor NOS kinds out:
the lab classes of the NetTiller tier deploy `nokia_srlinux` and `vyosnetworks_vyos` nodes with the kind's default
configuration and no node-level `binds`, because containerlab itself generates their per-node files (SR Linux's
`topology.yml`, VyOS's config directory) under the lab's workdir and bind-mounts them into the node. The shared
workdir ([section 4](#4-deploy-validate-inspect-and-destroy)) and the host-directory preparation behind it
([section 15](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/testing.md#15-rancher-desktop-and-wsl2)) exist for exactly that. What the builder cannot express is anything that
needs a caller-supplied file: a startup-config, a license, a custom bind. Kind-specific constraints seen so far: SR
Linux and VyOS nodes are deployed with no `cmd` (it would replace the NOS's own launch command), and VyOS needs an
IPv6-enabled management network (`new ContainerLabMgmtNetwork { Ipv6Subnet = "auto" }`). Every kind the tier deploys
is listed in [section 13.2](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/labs.md#132-what-a-lab-built-from-free-images-can-and-cannot-give).

**Every user-supplied string value** (node name, image, env values, labels, `cmd`, link endpoints, port strings,
capabilities) passes through the internal `ContainerLabTopologyValidator.ValidateAndEscape` before it is written,
because containerlab renders a topology file through Go's `text/template` engine first and then its own bash-like
`${var}` expansion, before ever parsing it as YAML:

- a literal `{{` or `}}` is **rejected outright** — a non-retriable `ContainerLabException` coded `InvalidTopology`,
  thrown before anything touches Docker — because the Go template engine has no documented way to emit its own
  delimiters literally;
- a literal `$` is **escaped to `$$`**, containerlab's own documented escape for its variable-expansion syntax, so a
  value that legitimately contains a dollar sign (a password, a shell command referencing `$HOME`) still reaches the
  deployed node unchanged instead of being expanded or rejected.

## 4. Deploy, validate, inspect, and destroy

`ContainerLabEnvironment` is the static entry point:

| Member | Signature |
|---|---|
| `DeployAsync` | `static Task<DeployedContainerLab> DeployAsync(ContainerLabTopology topology, ContainerLabHostOptions? options = null, CancellationToken cancellationToken = default)` |
| `ValidateAsync` | `static Task ValidateAsync(ContainerLabTopology topology, ContainerLabHostOptions? options = null, CancellationToken cancellationToken = default)` |

`ContainerLabHostOptions` configures the helper container both methods start:

| Property | Default | Meaning |
|---|---|---|
| `ImageTag` | `ghcr.io/srl-labs/clab:0.79.0` (`DEFAULT_IMAGE_TAG`) | The helper image tag. Only the default has been confirmed end-to-end; overriding it is the caller's own risk. |
| `SharedWorkdirBasePath` | `/tmp/goldbull-containerlab/` (`DEFAULT_SHARED_WORKDIR_BASE_PATH`) | The base host path under which every lab's per-deploy shared workdir is created. It must be an absolute path below `/` without `.`, `..` or empty segments, or the deploy throws `ArgumentException`. The helper bind-mounts this directory (the workdir's parent), and it is created on the Docker host before the helper starts (step 3 below). |
| `HelperContainerMaxStartAttempts` | `15` | How many times `ContainerLabHelperContainer.StartAsync` retries container creation plus its readiness check before throwing `HelperContainerUnavailable`. |
| `HelperContainerStartRetryDelay` | `300` milliseconds | The delay between those attempts. |
| `ExtraBindMounts` | empty | Additional `"host:container"` bind strings, appended to the same `HostConfig.Binds` list the mandatory mounts use. |
| `ExtraLabels` | empty | Additional labels applied to the helper container, beyond the ownership label (`goldbull.containerlab=<resolved-lab-name>`). |

The retry budget is insurance, not the fix. On Rancher Desktop/WSL2 a helper whose bind sources do not exist on the
host comes up with a corrupted `docker.sock` or workdir bind in most attempts ([section 15](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/testing.md#15-rancher-desktop-and-wsl2)),
and with every source created first the flake was gone in the measurement. The budget is 15 attempts 300 ms apart (at a
50 percent per-attempt failure rate, 15 attempts fail about once in 32,000 starts).

`DeployAsync(topology, options?, cancellationToken)`:

1. Generates a short (8-character) unique lab ID and a **resolved lab name** (`"{topology.Name}-{labId}"`), and a
   per-lab-unique shared workdir host path (`"{options.SharedWorkdirBasePath}/{resolvedLabName}"`).
2. **Resolves the topology for this deploy** (the internal `ResolveTopologyForDeploy`, pure and unit-tested without
   Docker):
   - renames it to the resolved lab name, so concurrent test classes using the same caller-supplied name never
     collide on `clab-<lab>-<node>` container names;
   - defaults the management network to a per-lab-unique name (`clab-mgmt-<labId>`) with `ipv4-subnet: "auto"`
     **only if the caller did not already set one**;
   - merges two labels into every node — `goldbull.containerlab=<resolved-lab-name>` (the value is the resolved lab
     name itself, not a fixed `"true"` — the helper container's own ownership label carries the same value, so both
     the helper and every node it manages are identifiable as belonging to this specific lab) and
     `goldbull.containerlab.run-id=<labId>`;
   - records every port entry in a port map. **Only two forms are accepted**: a bare port number (for example
     `"2222"`), which is passed to containerlab **unchanged** so that the Docker daemon assigns a random free host port
     (the map holds a placeholder for it until step 8), or an explicit `"host:container"` pair, also left unchanged,
     with its host port read directly from the string. **Any other containerlab-valid port form** — a protocol suffix
     (`"2222/tcp"`), a bind address (`"127.0.0.1:2222:22"`), a host port range — throws a non-retriable
     `[CLAB:InvalidTopology]` before Docker is touched. Why bare is the form to use, and what an explicit pair costs
     on Rancher Desktop/WSL2, is in [section 5](#5-reaching-deployed-nodes).
3. Renders the resolved topology to YAML and starts the helper container, in two stages
   ([section 15](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/testing.md#15-rancher-desktop-and-wsl2) explains why):
   - the internal `EnsureHostDirectoriesAsync` first runs a throwaway **bootstrap container** (the helper image,
     carrying the lab's ownership label) that bind-mounts only the always-existing top-level ancestors (`/tmp`, `/run`,
     `/var`) and creates, on the Docker host, the shared workdir's *parent* (mandatory: a non-zero `mkdir` is
     `[CLAB:HelperContainerUnavailable]`) plus `/run/netns` and `/var/lib/docker/containers` (best-effort);
   - the helper then starts — privileged, host network and PID namespaces, `sleep infinity` as its entrypoint — with
     every mount in **one** `HostConfig.Binds` list: `docker.sock`, `/var/run/netns`, `/var/lib/docker/containers`,
     the workdir's parent (at the same path), the best-effort `/etc/hosts`, then `ExtraBindMounts`. It must pass a
     readiness check (`test -S /var/run/docker.sock`) or the whole start is retried. Once usable it runs
     `mkdir -p <workdir>` inside, so the per-lab workdir is a real host directory that node containers can mount from.
4. Copies the rendered document into the shared workdir inside the helper.
5. Execs `containerlab validate -t <path>`. A non-zero exit throws `[CLAB:InvalidTopology]`.
6. Execs `containerlab deploy -t <path>` (always with no extra flags — see the note on unused argument-builder
   options below). A non-zero exit throws `[CLAB:CommandFailed]`.
7. Execs `containerlab inspect -t <path> --format json` up to three times, one second apart, until every expected
   node's **full container name** (`<prefix-or-"clab">-<resolvedLabName>-<node>`) appears in the result —
   `inspect`'s `name` field is the full container name, not the bare topology node name. If no attempt confirms
   every node, it throws `[CLAB:Unknown]`.
8. Reads the assigned host ports back (the internal `ResolveAssignedHostPortsAsync`). For every bare port entry it
   inspects the node container, by its full name, through the **Docker API** (not through the helper) and takes the
   first bound host port of `<containerPort>/tcp` from `NetworkSettings.Ports`, up to 10 attempts 300 ms apart. A port
   still unbound after that throws `[CLAB:Unknown]`; a Docker client that cannot be created throws
   `[CLAB:DockerDaemonUnavailable]`. The client is `new DockerClientBuilder().Build()` — `DOCKER_HOST`, then the active
   Docker context, then the platform default, the same resolution `ContainerLabOrphanSweeper` and the tests' engine
   probe use — which is a different resolution from the Testcontainers endpoint the helper itself runs on.
9. Returns a `DeployedContainerLab` wrapping the helper container, the resolved lab name, the topology's own
   resolved `Prefix` (used later to resolve the correct netem container reference — [section 7](#7-netem-and-exec)),
   the topology path, the shared workdir path, and the resolved port map.

`ContainerLabInspectResult { Nodes }` wraps the parsed, flattened result; each `ContainerLabNodeStatus` models:

| Field | JSON name | Confirmed? |
|---|---|---|
| `LabName` | `lab_name` | Required. |
| `Name` | `name` | Required. The **full** `<prefix>-<lab>-<node>` container name — **not** the bare topology node name. |
| `LabPath`, `AbsLabPath`, `ContainerId`, `Image`, `Kind`, `State`, `Status`, `Ipv4Address`, `Ipv6Address`, `Owner` | `labPath`, `absLabPath`, `container_id`, `image`, `kind`, `state`, `status`, `ipv4_address`, `ipv6_address`, `owner` | All nullable. No `ports` field exists at all — see [section 5](#5-reaching-deployed-nodes) for how a published port is resolved instead. |

**On any exception from steps 4–8, including a cancellation**, `DeployAsync` best-effort destroys the lab and
disposes the helper container before rethrowing (the `catch` has no exception-type filter, so an
`OperationCanceledException` mid-deploy still runs cleanup). Both cleanup calls pass `CancellationToken.None`, not
the caller's own (possibly already-canceled) token, matching the pattern `DeployedContainerLab.DisposeAsync` already
uses.

`DeployedContainerLab`'s public surface:

| Member | Signature |
|---|---|
| `ResolvedLabName` | `string ResolvedLabName { get; }` — the caller's lab name with the per-deploy suffix appended. |
| `InspectAsync` | `Task<ContainerLabInspectResult> InspectAsync(CancellationToken cancellationToken = default)` — re-runs `inspect` and returns the currently reported nodes. |
| `GetNodeEndpoint` | `ContainerLabNodeEndpoint GetNodeEndpoint(string nodeName, int containerPort)` — see [section 5](#5-reaching-deployed-nodes). |
| `SetNetemAsync` / `ResetNetemAsync` | see [section 7](#7-netem-and-exec). |
| `ExecAsync` | `Task<ContainerLabExecResult> ExecAsync(string nodeName, string command, CancellationToken cancellationToken = default)` — see [section 7](#7-netem-and-exec). |
| `DisposeAsync` | `ValueTask DisposeAsync()` — idempotent; see below. |

`ValidateAsync(topology, options?, cancellationToken)` runs only steps 1–5 (never `deploy`), then in a `finally`
block best-effort removes the shared workdir and disposes the helper container regardless of outcome — this is the
lightweight check `ContainerLabFixture` (and the lab folder's `ContainerLabNetTillerFixture`) use to probe whether the
helper container is usable on a machine whose Docker engine answers ([section 11.2](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/testing.md#112-skip-vs-fail-discipline)).

**`destroy` is best-effort, with a bounded retry.** The internal `DestroyBestEffortAsync` execs
`containerlab destroy -t <path> --cleanup` up to two attempts, two seconds apart. A non-zero exit code is treated
exactly like a thrown exception, going through the same retry/give-up/delay sequence — a non-zero exit is never
mistaken for success. `ContainerLabOrphanSweeper` ([section 8](#8-crash-safe-cleanup)) is the real backstop for a
`destroy` that exhausts its own retry budget.

`DeployedContainerLab.DisposeAsync()` is idempotent: it runs the same best-effort destroy, best-effort removes the
shared workdir, then disposes the helper container. It never throws.

**No optional flags.** The internal `ContainerLabArgumentBuilder` takes no optional flag for `deploy`, `destroy` or
`inspect`: there is no deploy timeout other than the caller's own
`CancellationToken`, `destroy` is never graceful, and `inspect` never requests `--details` — so no published-port
data is read back through containerlab at all; step 8 reads it from the Docker API instead.

## 5. Reaching deployed nodes

`DeployedContainerLab.GetNodeEndpoint(nodeName, containerPort)` returns a `ContainerLabNodeEndpoint { Host, Port }` —
a **published port**, never a management-network IP address. Two separate resolutions produce the two halves:

- `Host` comes from the helper container's own Testcontainers `IContainer.Hostname` property (which honors
  `TESTCONTAINERS_HOST_OVERRIDE`), never a hardcoded `"127.0.0.1"` literal;
- `Port` comes from the port map `DeployAsync` built ([section 4](#4-deploy-validate-inspect-and-destroy), step 8): for
  a bare port entry, the host port the Docker daemon **assigned**, read back from the node container's published-port
  bindings through the Docker API.

Asking for a node/port that was never actually published throws `ArgumentException`.

**Why bare ports and a read-back.** Reserving a free host port in the library (bind to port 0 on loopback, read the
number, release it) and rewriting the entry to an explicit `"<hostPort>:<containerPort>"` mapping does not work on the
Rancher Desktop/WSL2 dev box: the published port shows correctly mapped in `docker ps` and `docker exec` confirms it is
listening inside the node, yet a TCP connect from the test process is refused. The cause is the environment, not the
library: **Rancher Desktop forwards only Docker-assigned (random) host ports into the WSL distribution; an explicitly
chosen host port is silently not forwarded.** So a bare entry is left bare, the daemon assigns the port, and the library
reads it back; a published SSH port is then reachable from the test process and returns its banner, verified live on the
same box where the explicit mapping was refused.

**The limitation that remains.** An explicit `"host:container"` entry is still accepted and is passed through
unchanged, but on Rancher Desktop/WSL2 it inherits the forwarding limitation: the node is not reachable from the test
process through it. Use a bare port number wherever the lab must be reachable from the test process. The setup also
still needs `TESTCONTAINERS_HOST_OVERRIDE=127.0.0.1` so that `Host` is an address the test process can reach
([section 15](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/testing.md#15-rancher-desktop-and-wsl2)).

A published port can be reachable and still hang: a node image that deletes its own default route (the FRRouting
image does) cannot answer a source outside the management subnet, which on Rancher Desktop is how the host reaches it
([section 10.4](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/integration-tier.md#104-images-credentials-and-node-facts)).

## 6. Wait strategies

containerlab's own `running` container state is not the same signal as "the node finished booting." `Wait/` ships
`IContainerLabWaitStrategy.IsReadyAsync(endpoint, cancellationToken)` — a single probe attempt, not a loop — with
three implementations, composed by the caller after `DeployAsync` returns:

| Type | Behavior |
|---|---|
| `TcpPortOpenWaitStrategy` | Succeeds as soon as a raw TCP connect is accepted. **A weaker signal than it looks**: Docker's own port-forwarding proxy (`docker-proxy`) can accept a connection before anything is actually listening on the container side, or even when nothing ever listens at all. Observed in the lab tier: with a node's `sshd` stopped, its published port kept accepting TCP connections and closed them before any banner ([section 10.4](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/integration-tier.md#104-images-credentials-and-node-facts)). Use it only for genuinely protocol-agnostic targets. |
| `SshBannerWaitStrategy` | **The recommended default** for any SSH-reachable node (most containerlab nodes worth testing against): reads until a line starting with the literal bytes `SSH-` arrives (RFC 4253's identification line), bounded by a `MAX_BANNER_LINE_BYTES` (255-byte) buffer (RFC 4253's own maximum line length) and a 5-second default `ReadTimeout`. A refused/reset connection or an elapsed timeout reports not-ready rather than throwing. |
| `DelegateWaitStrategy` | Wraps an arbitrary `Func<ContainerLabNodeEndpoint, CancellationToken, Task<bool>>` for a readiness condition this library does not anticipate (an HTTP health check, a multi-node condition). |

`ContainerLabWaitStrategyExtensions.WaitUntilReadyAsync(strategy, endpoint, timeout, pollInterval, cancellationToken)`
is the polling composition point: it probes immediately, then on `pollInterval`, until the strategy reports ready or
`timeout` elapses (returning `false`, not throwing) — an explicitly canceled `cancellationToken` still propagates as
`OperationCanceledException`.

## 7. Netem and exec

`DeployedContainerLab` exposes thin wrappers over `containerlab tools netem set|reset` and `containerlab exec`.

**Netem.** `SetNetemAsync(nodeName, interfaceName, ContainerLabNetemOptions)` / `ResetNetemAsync(nodeName,
interfaceName)`. `ContainerLabNetemOptions` (`Delay`, `Jitter`, `Rate` as containerlab-formatted strings like
`"100ms"`/`"1000kbit"`, passed through verbatim with no validation; `Loss`, `Corruption` as `double?` percentages) —
every property is independently optional, so impairing only latency does not implicitly zero out loss.

`-n`'s node reference requires the **full** `<prefix>-<lab>-<node>` container name — the bare topology node name
returns `No such container`, exit code 1. The internal `ContainerLabArgumentBuilder.ResolveNetemNodeRef` resolves
`$"{prefix ?? "clab"}-{labName}-{nodeName}"`, with `prefix` threaded through from the deployed topology's own
resolved `Prefix` (`DeployedContainerLab` tracks it alongside the resolved lab name), so a topology built with
`.WithPrefix(...)` still resolves the correct container reference.

**Netem is a kernel capability of the Docker host, not of the library.** containerlab applies the impairment itself
(from inside the helper container), so the node images need no `tc`: the OpenSSH and Alpine node images ship none.
What it does need is the host kernel's `sch_netem` module. On the reference dev box (Rancher Desktop/WSL2) that module
once failed to load, yet containerlab still logged a `WARN failed to load sch_netem kernel module` and exited `0` — so a
successful `SetNetemAsync` call does not by itself prove the impairment took effect. A later measurement on the same
box found the module loaded and a `ping` across the link slowed by the configured delay; the earlier failure was not
reproduced. Whether it works therefore depends on the kernel of whichever machine runs the tests, so the netem live
tests probe it at run time (`NetemProbe`: `containerlab tools netem set` succeeds; `tc qdisc show` lists `netem` where
the node has `tc`; a `ping` across the link measurably slows down) and **skip**, never fail, with the first observation
that did not hold. Verify the effect the same way, by measuring, rather than trusting the exit code.

**Exec.** `ExecAsync(nodeName, command, cancellationToken)` builds
`containerlab exec -t <topologyPath> --label clab-node-name=<node> --cmd "<command>" --format json`. The `-t`
topology scope is required, not optional: relying on `--label` alone would match a same-named node in *every* other
lab running on the host, not just this one.

Two facts, confirmed against the real pinned image:

- **containerlab splits `--cmd` into argv itself — there is no shell.** `"echo hello"` becomes `["echo", "hello"]`
  and runs directly; pipes, `&&`, redirects, and quoted multi-word arguments do not behave as a caller used to shell
  semantics might expect. Wrap the command in `sh -c "..."` explicitly when shell behavior is needed. A quoted script
  survives the split whole (verified live): `ExecAsync("n1", "sh -c \"echo a b; echo c\"")`
  runs both commands, and `$HOME` expands inside it. Keep such scripts free of nested double quotes, backslashes and
  `$(...)` (single quotes are fine) — the rule this repository's lab helpers follow.
- **The outer `containerlab exec` process's own exit code is independent of the target command's exit code.** The
  captured success shape, still present verbatim in this project's own parser test fixtures, is a single-key
  dictionary keyed by the node's full container name, valued by a single-element list:

  ```json
  {
    "clab-clab-capture-0b125204-n1": [
      { "cmd": ["ls", "/nonexistent"], "return-code": 1, "stdout": "", "stderr": "ls: /nonexistent: No such file or directory\n" }
    ]
  }
  ```

  Here the outer process exited `0` even though the target command's own `return-code` was `1`. `ExecAsync` only
  throws (`[CLAB:CommandFailed]`) when the *outer* process itself fails (node not found, topology error); the target
  command's own non-zero exit code is returned on `ContainerLabExecResult.ExitCode` without throwing, so a caller
  running a deliberately-failing diagnostic command must check `ExitCode` itself. Anything that does not match this
  one confirmed shape (zero or multiple keys, zero or multiple list entries, a missing required field) throws
  `[CLAB:Unknown]` rather than being guessed at.

A third fact was found later, by a live test: **a command whose whole output is a number is written as a JSON number,
not a string.** `cat /proc/sys/net/ipv4/ip_forward` gives `"stdout": 0`, with no trailing newline. `stdout` and `stderr`
are therefore read through the internal `ContainerLabExecTextConverter`: a string is kept as is, `null` becomes the
empty string, and any other token is kept as its raw JSON text. Only the number case was observed
([section 10.7](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/labs.md#the-exec-parser-and-number-only-output)).

**Exec cost.** Every `ExecAsync` is one `containerlab exec` process inside the helper, so a call costs a process start,
and much more under heavy CPU load. A test that makes hundreds of calls budgets for that.

## 8. Crash-safe cleanup

**What is built**: the internal `ResolveTopologyForDeploy` tags every node with two labels —
`goldbull.containerlab=<resolved-lab-name>` and `goldbull.containerlab.run-id=<labId>` — and the helper container
itself also carries `goldbull.containerlab=<resolved-lab-name>` (but not the run-id label). Testcontainers' own
resource reaper (Ryuk) removes the **helper container** when the test session ends or crashes, because
Testcontainers created and tagged that one container itself.

**`ContainerLabOrphanSweeper.SweepOrphansAsync`** is the maintenance/crash-recovery utility for everything Ryuk does
not reach, and it removes **true orphans only**: labs whose helper container is gone. A crashed process loses its
helper first (Ryuk removes it) while the node containers and the management network survive, so the helper is the
liveness signal. The sweeper talks to the Docker daemon directly via `Docker.DotNet` (not through a helper container)
and works like this:

1. It lists every container, in any state, carrying the `goldbull.containerlab` label (any value — a key-exists
   filter). A container with that label and *without* the run-id label is its lab's helper (the run-id label is only
   ever set on node containers); the label's value is the lab name.
2. A lab whose helper is in a **live state** (`IsLiveHelperState`: `running`, `restarting`, `paused`, or `created` — a
   helper in the middle of being started, which a sweep must never remove from under a deploy) is in use and is left
   out completely: helper, nodes and network. An `exited` or `dead` helper counts as gone, and so does a lab with no
   helper at all.
3. For each remaining (orphaned) lab name it unions in every container carrying containerlab's own auto-injected
   `containerlab=<lab-name>` label — an exact key=value match, scoped to a lab name already confirmed owned, never a
   bare, host-wide match on the `containerlab` key alone, which could catch an unrelated, hand-run containerlab lab on a
   shared Docker host.
4. It force-removes every container in that set and the default management network (`clab-mgmt-<labId>`) of each
   orphaned lab ID, best-effort (swallowing per-item failures, the same philosophy `DestroyBestEffortAsync` uses), and
   returns `ContainerLabOrphanSweepResult { RemovedContainerIds, RemovedNetworkIds }`.

**It is safe to call while other labs are in use** anywhere on the same Docker daemon — another test assembly, another
terminal, the NetTiller integration tier — because a live lab is never touched. (Earlier versions removed every
`goldbull.containerlab`-owned resource host-wide, live or not; that rule, and the advice never to run two tiers at the
same time that came with it, no longer applies.) The one lag: a lab whose owning process was killed keeps its running
helper until Ryuk removes it, shortly after the process is gone, and is swept by the first sweep after that.

**What it does not sweep**: the shared-workdir directories under `SharedWorkdirBasePath` (a deliberate, documented
scope cut) or a lab's own caller-supplied `Mgmt` network, only the default `clab-mgmt-<labId>` name
`ResolveTopologyForDeploy` generates.

`test/foundation/ContainerLab/Docker/ContainerLabOrphanSweeperDockerTests.cs` confirms it against a real daemon: with a
live lab and a lab whose helper was reaped, a sweep removes only the orphaned lab. Its class sits in the
`"ContainerLab Docker"` xUnit collection with every other Docker-tier class of `ContainerLab.Tests` so that labs deploy
one after another and so that no engine probe runs while `ContainerLabOrphanSweeperDockerDaemonUnavailableTests`
briefly changes the process-wide `DOCKER_HOST`; serial execution is no longer what protects a lab from the sweeper.

**Still not built, stated plainly, not implied**: a reaper piggy-back — injecting Testcontainers' own
session-reaper label into `topology.defaults.labels`, so Ryuk would also reap the *node* containers containerlab
creates directly — was never implemented. `ContainerLabOrphanSweeper` remains a separately-invoked utility (a test
assembly's own teardown, or a maintenance script), never called automatically by `DeployAsync`,
`DeployedContainerLab.DisposeAsync`, or any other library code.

See [section 14](troubleshooting.md#14-troubleshooting) for a manual cleanup recipe, and prefer `SweepOrphansAsync` itself over the
manual recipe, which — unlike the sweeper — also removes labs that are in use.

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
lab. See [section 2](#2-projects-packages-and-layering) for why this is a separate package rather than folded into
`ContainerLab` itself.

**Host keys.** The host-key policy is an option of the SSH transport package, not of the core: `SshOptions` in
`NetTiller.Protocol.Ssh` holds `HostKeyVerification` (`Strict` by default, which refuses an endpoint that has no pin
before a socket is opened, or `AcceptAny`), `HostKeyFingerprints` (SHA-256 pins keyed `host:port`, `host@port` or the bare
host) and `JumpHost` ([`nettiller/03-options.md`](../nettiller/03-options.md#sshoptions), [host-key pins](../nettiller/03-options.md#host-key-pins)). The bridge
references `NetTiller.Core` only, so it sets none of them; a caller registers the SSH package (`UseSshProtocol`) with the policy
it wants. A lab node generates its host key when it starts, and every node of a lab is reached through the helper's one
host name, so the lab fixtures either read the key inside the node and pin it under `host:port`, or accept any key:

| Fixtures | Policy |
|---|---|
| `ClabLabs.DeviceOptions` and the lab classes of `NetTiller.Integration.Workflow.Tests` and `NetTiller.Integration.DTFx.Tests` | `Strict` with a pin under `host:port` when the caller passes the node's fingerprint (read inside the node, `ClabLabs.ReadFingerprintAsync`), `AcceptAny` when it does not. The fleet-pins and jump-host classes pin every hop; in the mixed lab the Linux hosts are pinned and the routers accept any key unless a test asks for pins (`MixedLab.Domains(lab, pinRouters: true)`, [section 10.7](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/labs.md#credential-domains-and-the-multi-domain-host)). |
| The `Live/` router classes of `NetTiller.Integration.Standalone.Tests` | `AcceptAny` for the router node; the Linux sshd class of the same folder uses the OpenSSH target below. |
| The OpenSSH Docker tiers (`SshTarget` of `NetTiller.TestKit`) | Always `Strict`; the pin is the fingerprint read inside the container, or `NETTILLER_IT_HOST_KEY` for a bring-your-own host. |

The lab helpers still hand out a `NetTillerOptions`, so the SSH settings of a domain are kept beside it: `LabSshSettings.For(options)`
returns the `SshOptions` that belong to that options object, and `NetTillerWorkerHost` copies them into the SSH options of
the credential domain (`CopySshOptions`: the policy, the pins, the jump host and the other scalars), so a pin set on the
helper's options reaches the steps ([section 10.2](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/integration-tier.md#102-the-workflow-host)).

## 10. The NetTiller integration tier

Contributor material, moved to [docs/dev/containerlab/integration-tier.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/integration-tier.md#10-the-nettiller-integration-tier).

### 10.1 Shared labs, one collection, one deploy lock

Contributor material, moved to [docs/dev/containerlab/integration-tier.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/integration-tier.md#101-shared-labs-one-collection-one-deploy-lock).

### 10.2 The workflow host

Contributor material, moved to [docs/dev/containerlab/integration-tier.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/integration-tier.md#102-the-workflow-host).

### 10.3 The lab classes

Contributor material, moved to [docs/dev/containerlab/integration-tier.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/integration-tier.md#103-the-lab-classes).

### 10.4 Images, credentials, and node facts

Contributor material, moved to [docs/dev/containerlab/integration-tier.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/integration-tier.md#104-images-credentials-and-node-facts).

### 10.5 Measured costs

Contributor material, moved to [docs/dev/containerlab/integration-tier.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/integration-tier.md#105-measured-costs).

### 10.6 Writing a new live test

Contributor material, moved to [docs/dev/containerlab/integration-tier.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/integration-tier.md#106-writing-a-new-live-test).

### 10.7 Mixed-NOS labs (Part M)

Contributor material, moved to [docs/dev/containerlab/labs.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/labs.md#107-mixed-nos-labs-part-m).

### 10.8 The RouterOS node of the standalone live tier

Contributor material, moved to [docs/dev/containerlab/labs.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/labs.md#108-the-routeros-node-of-the-standalone-live-tier).

### 10.9 The RouterOS node of the Workflow and Durable Task lab tiers

Contributor material, moved to [docs/dev/containerlab/labs.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/labs.md#109-the-routeros-node-of-the-workflow-and-durable-task-lab-tiers).

### 10.10 The Gated tier: cEOS and Cisco IOL

Contributor material, moved to [docs/dev/containerlab/labs.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/labs.md#1010-the-gated-tier-ceos-and-cisco-iol).

## 11. Testing

Contributor material, moved to [docs/dev/containerlab/testing.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/testing.md#11-testing).

### 11.1 Environment variables

Contributor material, moved to [docs/dev/containerlab/testing.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/testing.md#111-environment-variables).

### 11.2 Skip-vs-fail discipline

Contributor material, moved to [docs/dev/containerlab/testing.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/testing.md#112-skip-vs-fail-discipline).

### 11.3 Running each tier

Contributor material, moved to [docs/dev/containerlab/testing.md](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/dev/containerlab/testing.md#113-running-each-tier).
