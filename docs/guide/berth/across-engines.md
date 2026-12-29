# Berth limits across engines

## What wslc cannot do

A container that asks for one of these runs on `wsl` instead of `wslc`:

- privileged mode (`WithPrivileged`), for example the K3s and Db2 modules;
- extra hosts (`WithExtraHost`);
- a cgroup namespace mode;
- [pause support](#pause) (`WithPauseSupport`).

> [!IMPORTANT]
> On `wsl`, the registry policy and the monitoring of WSL containers no longer apply. The package logs a warning when it
> moves a container. No setting forbids the move. Without WSL2 the start fails.

These throw a `NotSupportedException` on `wslc` instead:

- a bind mount whose source is not a Windows path, such as the Docker socket;
- a platform or a MAC address;
- a fixed IP address on a container with several networks.

Every runtime throws for a network gateway and for a health check in a form other than `CMD-SHELL` or `NONE`.

## Pause

`wslc` cannot pause a container. Whether a container will be paused has to be said before it is created:

```csharp
await using IContainer redis = new RedisBuilder("redis:7.0.15@sha256:352c1fdadc91926edda08f45aeb3f27f37194c2f14101229c0523a11195c96e3")
	.WithPauseSupport()
	.Build();

await redis.StartAsync(cancellationToken);
await redis.PauseAsync(cancellationToken);
await redis.UnpauseAsync(cancellationToken);
```

The container is then created on `wsl`; a running container is never moved. Without the call, `PauseAsync` and
`UnpauseAsync` throw on `wslc`. On the other Linux runtimes the call changes nothing.

> [!IMPORTANT]
> If you write a module that pauses its container, or whose users do, call `WithPauseSupport()` in the builder's
> `Init()`, or tell users to call it. Every container builder has the method. A module without it throws on `wslc`.

## Networks and volumes

Each engine has its own networks and volumes. A container that moves to `wsl`, or runs on `windows`, gets a network of
the same name on its engine.

Containers on one network reach each other across `wslc`, `wsl` and `windows`, as
[Containers of different engines](#containers-of-different-engines) describes.

A volume is used by one engine. Using it on a second one throws.

An image that you build on `wslc` is copied to `wsl` when a container there uses it. This copy has not been tested with
real engines.

## Containers of different engines

On a Windows host, `wslc`, `wsl` and Windows containers on the same network reach each other by name and port. The
package starts a small stand-in container that forwards the connections, so a container that the package moves from
`wslc` to `wsl` still reaches the others.

```csharp
await using INetwork network = new NetworkBuilder().Build();

await using IContainer linux = new ContainerBuilder("nginx:1.29@sha256:1881968aff6f7cdcc4b888c00a11f4ce241ad7ec957e0cb4a9e19e93a3ff87ea")
	.WithNetwork(network)
	.WithNetworkAliases("linux-web")
	.WithPortBinding(80, true)
	.Build();

await using IContainer windows = new ContainerBuilder("mcr.microsoft.com/windows/servercore:ltsc2025@sha256:ff9b3cd907a8ad1f2634cb194f9687eee3f78698a08c39abb66e9752876f3a95")
	.WithRuntime("windows")
	.WithNetwork(network)
	.WithEntrypoint("powershell.exe", "-NoProfile", "-Command", "Start-Sleep -Seconds 600")
	.WithWaitStrategy(Wait.ForWindowsContainer())
	.Build();

await linux.StartAsync(cancellationToken);
await windows.StartAsync(cancellationToken);

// From now on, curl.exe http://linux-web:80/ works inside the Windows container.
```

The limits:

- TCP only. The target container has to publish the port (`WithPortBinding`).
- The Windows engine has to be on the same machine.
- A `wslc` container reaches a Windows or `wsl` service through `host.wslc.internal`, or the name that `session.hostLoopback`
  of the `wslc` settings gives. This needs WSL 3.0.5 or later and fails if the setting turns it off.
- A `wsl` container reaches a Windows service through the address of the host's network adapter, so the host needs
  one with a gateway.
- A `wsl` container reaches a `wslc` service through an SSH tunnel that the test process opens to the stand-in, so the
  forwarding ends with the test process. It needs no firewall rule and no administrator rights.

### Firewall rule and administrator rights

When a Windows container needs a Linux service, the package adds one inbound Windows Firewall rule, limited to the
subnet and gateway of the Windows NAT network and to TCP ports 42800 to 42899. Adding it needs an elevated process.
Without elevation the start fails with an error that holds the command to add the rule. The rule is named
`GoldBull.Berth-NAT-<subnet>-<prefix length>` and stays after the tests. A network with another subnet needs its own
rule. GitHub-hosted Windows runners are elevated.

### Stand-in images

- On Linux: `alpine/socat` (`socat` is under the GPL-2.0), and for the tunnel `testcontainers/sshd`, the image that
  exposing host ports also uses.
- On Windows: `mcr.microsoft.com/windows/servercore`, `ltsc2022` or `ltsc2025` by the host. It is under the
  [Supplemental License for Windows Container Base Images](https://learn.microsoft.com/virtualization/windowscontainers/images-eula),
  which you accept by using it: the host needs a valid licence, and on a client edition of Windows the containers are
  for test and development only. The first pull takes several minutes.

## Images, registries and builds

On `docker`, `wsl` and `windows`, private images are pulled with the credentials of your Docker configuration or of
`DOCKER_AUTH_CONFIG`, and the credential store of the user is left as it is.

On `wslc` the package never logs in. Log in once per registry:

```bash
wslc login registry.example.com
```

For image builds on `wslc`:

> [!CAUTION]
> Build arguments are on the `wslc` command line, so they show in the process list. Do not pass secrets in them.

- A platform, network mode, shared memory size, extra hosts, cache source or SSH key throws. CPU and memory limits
  throw on every runtime.
- `BuildKitImageFromDockerfileBuilder` mounts the engine socket, so it runs on `docker` and `wsl`, not on `wslc` or
  `nerdctl`. `ImageFromDockerfileBuilder` runs on all of them.

Exposing host ports to containers (`TestcontainersSettings.ExposeHostPortsAsync`) needs extra hosts, so on `wslc` it
moves containers to `wsl`.

## nerdctl

- There are no network aliases. A container with an alias fails to start, so compose projects and the `EventHubs`,
  `ServiceBus`, `Playwright` and `WebDriver` modules do not run.
- A running container cannot be connected to a network.
- There is no engine socket.
- A port nothing listens on refuses the connection, because no proxy holds it.
- Network inspection reports no options, and `nerdctl` 2.4.5 crashes on inspecting an image without layers.
