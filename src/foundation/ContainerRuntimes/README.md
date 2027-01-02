# GoldBull.ContainerRuntimes

Drives container runtimes through their command lines, behind one interface: `docker`, `nerdctl` (containerd), and on
Windows `wslc` (WSL containers), `wsl` (Docker in a WSL2 distribution that the library makes) and `windows` (Windows
containers). It needs no Docker client library; the command of the runtime has to be on the host.

## Install

```bash
dotnet add package GoldBull.ContainerRuntimes
```

## Choose a runtime

```csharp
using GoldBull.ContainerRuntimes;

IContainerRuntime runtime = await ContainerRuntime.SelectAsync(
	RuntimeCapabilities.Privileged,
	cancellationToken: cancellationToken);
```

A given name, else that of `GB_BERTH_RUNTIME`, wins; it fails if it lacks a required capability. Otherwise the runtimes
of the host are tried in turn, on Windows `wslc` then `wsl`, elsewhere `docker` then `nerdctl`: those that lack a
required capability are skipped, and the first whose engine answers is returned.

`ContainerRuntime.Create("nerdctl")` makes the runtime of a name without asking whether it works.

## Use it

`IContainerRuntime` has the operations every runtime offers: `Containers`, `Images`, `Networks`, `Volumes` and `System`.
Ask `GetRejectedSettings` before creating a container to learn what the runtime cannot apply. When a `HostConfig` asks to
restrict a container, such as with `CapDrop` or `Memory`, and the engine cannot do it, `CreateAsync` throws
`RuntimeSettingNotSupportedException`; a container that was created already is removed, if the engine does so within
30 seconds.

```csharp
string id = await runtime.Containers.CreateAsync(new CreateContainerParameters { Image = "alpine:3.22" }, cancellationToken);
```

An image has to be on the engine before a container is created from it: `runtime.Images.PullAsync`.

## One runtime in particular

| Class | What it adds |
|---|---|
| `DockerRuntime` | A constructor that takes the variables choosing the engine, such as `DOCKER_HOST` or `DOCKER_CONTEXT` |
| `NerdctlRuntime` | Nothing beyond the interface |
| `WslcRuntime` | `SaveImageAsync` |
| `WslRuntime` | `DistributionName`, `StartAsync`, `LoadImageAsync` |
| `WindowsRuntime` | `HostImageTag`, the tag of the Windows base images that fits the host |

The variables `GB_BERTH_DOCKER_*`, such as `GB_BERTH_DOCKER_HOST`, stand for the `DOCKER_*` variables of the commands.
