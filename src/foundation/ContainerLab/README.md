# GoldBull.ContainerLab

Deploys multi-node network topologies from .NET tests: build a topology in code, deploy it, run commands on the nodes,
impair links, and tear it all down. It drives [containerlab](https://containerlab.dev/) inside a helper container, so
nothing but Docker (on Windows, WSL2) has to be installed.

## Install

```bash
dotnet add package GoldBull.ContainerLab
```

## Usage

```csharp
using GoldBull.ContainerLab;
using GoldBull.ContainerLab.Exec;
using GoldBull.ContainerLab.Topology;

ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("lab1")
    .AddNode("n1", kind: "linux", image: "alpine:3.20")
    .AddNode("n2", kind: "linux", image: "alpine:3.20")
    .AddLink("n1:eth1", "n2:eth1")
    .Build();

await using DeployedContainerLab lab = await ContainerLabEnvironment.DeployAsync(topology);

ContainerLabExecResult result = await lab.ExecAsync("n1", "ip link show eth1");
if (result.ExitCode != 0)
{
    throw new InvalidOperationException(result.Stderr);
}
```

- `ExecAsync` runs the command without a shell; use `sh -c "..."` for pipes or redirects.
- Publish a port with a bare number (`ports: ["22"]`) and read it with `lab.GetNodeEndpoint("n1", 22)`.
- `SshBannerWaitStrategy`, `TcpPortOpenWaitStrategy` and `DelegateWaitStrategy` wait for a node to be ready.
- `SetNetemAsync` and `ResetNetemAsync` add and remove delay, loss, jitter, corruption and rate limits.
- `ContainerLabOrphanSweeper.SweepOrphansAsync` removes labs left behind by a crashed run. Nothing calls it for you: no
  resource reaper runs.

## What you also need

- On Linux, the `docker` command and an engine that allows a privileged container and access to its socket; on Windows,
  WSL2, in which the library makes its own Docker distribution. `GB_BERTH_RUNTIME` names another such runtime.
- Access to pull the helper image (`ghcr.io/srl-labs/clab`) and your node images. Images that wrap a virtual machine
  also need KVM.
- To connect NetTiller to a deployed node, add `GoldBull.NetTiller.ContainerLab`.

## Documentation

[ContainerLab guide](https://saileshbellamkonda.github.io/dotnet-projects/containerlab/index.html),
including [troubleshooting](https://saileshbellamkonda.github.io/dotnet-projects/containerlab/troubleshooting.html).
