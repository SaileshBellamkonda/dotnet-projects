# GoldBull.Berth.Modules.K3s

A throwaway K3s Kubernetes cluster in a container for tests. The package is built on `GoldBull.Berth` and is based on a
modified copy of the K3s module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
K3sContainer k3s = new K3sBuilder("rancher/k3s:v1.26.2-k3s1@sha256:a0a409f92f0d0a51b5688f055327035ad3bb8fba5ef73f698c5fb09481039804").Build();

await k3s.StartAsync(cancellationToken);

string kubeconfig = await k3s.GetKubeconfigAsync();
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

## Privileged mode

**The container runs privileged, in the cgroup namespace of the host, with `/sys/fs/cgroup` of the host mounted for
writing.** Whatever runs in it, including every workload you deploy to the cluster, can get the control of the machine
that runs the engine. Deploy only what you trust. A runtime that does not allow these settings cannot run the module.

## License of the server

The package contains no K3s software. K3s is licensed under the Apache License, Version 2.0, in its repository
https://github.com/k3s-io/k3s. The image you name also holds other software, and the cluster pulls further images when
it starts, each under licenses of their own.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
