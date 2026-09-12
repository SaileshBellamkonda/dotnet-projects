# GoldBull.NetTiller.ContainerLab

Turns a node of a running containerlab lab into a NetTiller connection target. After you deploy a lab, you get the
reachable host and published port of a node without wiring them by hand, which is useful when you try device
automation against virtual devices.

## Install

```shell
dotnet add package GoldBull.NetTiller.ContainerLab
```

## Usage

```csharp
ContainerLabTopology topology = ContainerLabTopologyBuilder.Create("lab1")
    .AddNode("n1", kind: "linux", image: "your-sshd-image:tag", ports: ["22"])
    .Build();

await using DeployedContainerLab lab = await ContainerLabEnvironment.DeployAsync(topology, cancellationToken: cancellationToken);

NetTillerOptions options = lab.ToNetTillerOptions("n1", 22);    // Host and Port are set; the rest is at its default
DeviceTarget target = new(options.Host!, options.Port, DeviceType: "linux");
```

The extension method sets no credentials and no SSH settings. Configure those where you register NetTiller. Host key
checking is strict by default, so pin the key of the node, or accept any key for a throwaway lab.

## You also need

- `GoldBull.ContainerLab` (installed as a dependency): builds and deploys the lab. It needs Docker.
- `GoldBull.NetTiller.Protocol.Ssh` (or another protocol package) to connect.
- A driver package for the platform of the node, for example `GoldBull.NetTiller.Drivers.Linux`.

## Documentation

[ContainerLab guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/containerlab/index.md)
