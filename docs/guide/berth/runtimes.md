# Berth runtimes

A runtime is one way of running containers. The package `GoldBull.ContainerRuntimes` drives them; Berth depends on it,
and code that only needs an engine can use it alone.

| Runtime | Host | Containers | Command |
|---|---|---|---|
| `docker` | Linux | Linux | `docker` |
| `nerdctl` | Linux | Linux | `nerdctl` |
| `wslc` | Windows | Linux | `wslc.exe` |
| `wsl` | Windows | Linux | `docker` in a WSL2 distribution that the package makes |
| `windows` | Windows | Windows | `docker.exe` with a Windows engine |

## How the runtime is chosen

The first of these that applies decides:

1. `WithRuntime("<name>")` on the builder of a container, network, volume, image or compose project.
2. The environment variable `GB_BERTH_RUNTIME`.
3. Probing, which tries the runtimes of the host in order:

| Host | First | Else |
|---|---|---|
| Linux, also inside WSL2 | `docker` | `nerdctl` |
| Windows | `wslc` | `wsl` |

Names are not case-sensitive, and an unknown name throws. Probing runs once per process, gives each runtime 60 seconds
and logs what it chose and why. When no runtime works, an `InvalidOperationException` names what was probed, and later
calls in the same process fail the same way.

`wslc`, `wsl` and `windows` run on a Windows host only: naming one elsewhere fails with a
`PlatformNotSupportedException`, inside the failure that `Build()` reports.

Probing never chooses `windows`. Ask for it where you need a Windows container:

```csharp
IContainer container = new ContainerBuilder("mcr.microsoft.com/windows/servercore:ltsc2025@sha256:ff9b3cd907a8ad1f2634cb194f9687eee3f78698a08c39abb66e9752876f3a95")
	.WithRuntime("windows")
	.WithEntrypoint("powershell.exe", "-NoProfile", "-Command", "Start-Sleep -Seconds 120")
	.WithWaitStrategy(Wait.ForWindowsContainer())
	.Build();
```

On Windows, probing does not look for the Linux engine of Docker Desktop. You can name `docker` there, but that is not
tested.

`wslc` cannot do everything: a container that needs more [moves to `wsl`](across-engines.md#what-wslc-cannot-do), also
when `wslc` was named.

## What each runtime needs

The repository's CI runs on x64 only, on Ubuntu 24.04 and Windows Server 2025. macOS, ARM64 and other Windows versions
are not tested.

### docker

The `docker` command on the `PATH` and an engine that answers it. `DOCKER_HOST`, the current Docker context and the
engine [settings](#settings) select the engine.

### nerdctl

`nerdctl` on the `PATH` and access to containerd. CI runs the tests as root with `nerdctl` 2.4.5. Image builds also
need BuildKit running. Rootless setups are not tested. See [the `nerdctl` limits](across-engines.md#nerdctl).

### wslc

`wslc.exe`, which comes with WSL, and no Docker. Containers reaching a Windows container
[need WSL 3.0.5 or later](across-engines.md#containers-of-different-engines). A private registry needs
[`wslc login`](across-engines.md#images-registries-and-builds).

### wsl

WSL2; no Docker on Windows. The first command makes a distribution, which takes minutes and has a limit of 10 minutes:

- It downloads the Alpine 3.22.8 root file system from `dl-cdn.alpinelinux.org` and checks its SHA-256.
- It installs Docker and Buildx from Alpine's package repository, in the version that the repository serves then.
- It registers the distribution `berth-alpine-3.22.8`, stored under `%LOCALAPPDATA%\GoldBull\Berth\wsl`.

The distribution is shared by all processes of the user and stays. Remove it with
`wsl --unregister berth-alpine-3.22.8`.

`GB_BERTH_WSL_ROOTFS` names a local root file system to use instead of the download. It is not checked. If it already
holds `dockerd`, such as an export of the distribution, nothing is downloaded.

Bind mounts and other host files have to be on a drive with a letter, which the distribution sees under `/mnt`; a
network share throws. A path that starts with `/` is a path of the distribution.

With `networkingMode=mirrored` in `.wslconfig`, Windows cannot reach the published ports of Docker in a distribution.
There the package adds two `iptables` rules, labelled `berth`, once Docker runs. All WSL2 distributions share that
network, so the rules apply to all of them, until WSL stops (`wsl --shutdown`). A
`GB_BERTH_WSL_ROOTFS` file needs `iptables` for this.

With the default (NAT) networking, Windows reaches a published port through a relay of WSL on `127.0.0.1`. That relay can
stall a connection that moves several hundred kilobytes in both directions at once
([microsoft/WSL#41680](https://github.com/microsoft/WSL/issues/41680)): the transfer stops and the call times out. Set
`GB_BERTH_WSL_DIRECT_ADDRESS` to `true` and `Hostname` of a container is the address of the WSL machine instead, which
goes around the relay. Mirrored networking has no other address, so the variable does nothing there. Certificates made
for `localhost` or `127.0.0.1` do not match that address, and it changes when WSL starts again.

The package leaves a `wsl.exe` process running so that Docker keeps running in the distribution. It can outlive the
test process and hold a CI step open after the tests have ended.

### windows

`docker.exe` on the `PATH` and an engine for Windows containers. The configured engine is asked first, then the named
pipes of Docker Desktop's Windows engine and of the Windows service.

## Settings

Settings come from environment variables or from the file `~/.gb-berth.properties`.

| Property | Variable | Effect |
|---|---|---|
| `wait.strategy.timeout` | `GB_BERTH_WAIT_STRATEGY_TIMEOUT` | Limit of a wait strategy, one hour by default |
| `cleanup.disabled` | `GB_BERTH_CLEANUP_DISABLED` | Turns [cleanup](#cleanup) off |
| `hub.image.name.prefix` | `GB_BERTH_HUB_IMAGE_NAME_PREFIX` | Takes Docker Hub images from a mirror |
| `docker.host`, `docker.context` | `DOCKER_HOST`, `DOCKER_CONTEXT` | Engine of the `docker` runtime |

The TLS properties and `docker.api.version` of the file also apply to the `docker` runtime only.

Every `DOCKER_*` variable can be given as `GB_BERTH_DOCKER_*`, which sets it for Berth alone and wins over the plain
variable. Docker's own rules then apply: `DOCKER_HOST` wins over `DOCKER_CONTEXT`. `GB_BERTH_DOCKER_SOCKET_OVERRIDE` is
a setting of Berth and is not translated.

## Cleanup

An engine that drops a limit and only warns gets the container removed again, and the creation fails with
`RuntimeSettingNotSupportedException`. When that removal fails too, `LeftContainerId` and the message name the container
that is still on the engine.

Containers, networks, volumes and built images carry the label of their test session. A script process (`sh` on Linux,
`powershell.exe` on Windows) waits for the test process to end, also when it is killed, and removes them. The next run
removes what an ended process of the same machine left behind, before it makes its first resource. With much left
over, that start can take up to a minute longer, and later runs remove the rest. Resources with `WithCleanUp(false)` or
`WithReuse(true)` stay. Turning cleanup off logs a warning.

Tests that run in a container are the exception. The watchdog stops when the container stops, and a run in a new
container counts as another machine, so nothing removes what such a run leaves. Keep the container running until the
watchdog is done, or remove what carries the label `gb.berth.cleanup-session` yourself.

## GitHub-hosted Windows runners

A job that starts WSL2, which `wslc` and `wsl` do, can in rare cases freeze its virtual machine
([actions/runner-images#14938](https://github.com/actions/runner-images/issues/14938)). The job then ends at its time
limit, without a log. Give such jobs `timeout-minutes` and run a frozen one again.
