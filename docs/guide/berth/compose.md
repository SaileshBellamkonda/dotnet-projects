# Berth and compose files

`ComposeBuilder` reads compose files with `docker compose config` and then starts each service as a Berth container. It
does not run `docker compose up`.

```csharp
await using ComposeContainer compose = new ComposeBuilder()
	.WithComposeFile("docker-compose.yml")
	.WithExposedService("web", 80, Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request.ForPort(80)))
	.Build();

await compose.StartAsync(cancellationToken);

Uri address = new UriBuilder("http", compose.GetServiceHost("web", 80), compose.GetServicePort("web", 80)).Uri;
```

Compose projects are tested on `docker`, `wslc` and `wsl`. They do not run on `nerdctl`.

## How the files are read

- On `docker` and `windows`, the `docker` command of the host reads them, so it needs the compose plugin.
- Otherwise a `docker:cli` container reads them. It sees only the folder of the first file, so every file has to be in
  it, and only the variables that you set with `WithEnvironment`.

## Supported keys

A key that is not listed fails the start with a `NotSupportedException` that names it. Keys that begin with `x-` are
ignored.

| Level | Keys |
|---|---|
| Service, process | `image`, `platform`, `command`, `entrypoint`, `environment`, `user`, `working_dir`, `hostname`, `labels` |
| Service, resources | `ports`, `expose`, `volumes`, `tmpfs`, `networks`, `cap_add` |
| Service, lifecycle | `depends_on`, `healthcheck`, `restart` |
| Network or volume | `name`, `external`, `driver`, `driver_opts`, `labels`, an empty `ipam` |

So there is no `build`, `container_name`, `deploy`, `secrets`, `configs` or `network_mode`. Every service needs an
`image`. A network driver is `bridge`, `host` or `nat`; a volume takes the `local` driver without options.

## Behaviour

- `restart` is not applied, and a warning says so.
- A `healthcheck.test` in the `CMD` form runs through the shell, so the image needs one.
- A service that ends with a non-zero exit code during the start fails the start.
- Disposing removes the containers, networks and volumes. With `WithCleanUp(false)` they are only stopped, and the same
  instance cannot be started again.
- If one Linux service needs `wsl`, the whole Linux side of the project runs on `wsl`.
- A service with `platform: windows/...` runs on the `windows` runtime. Its connections to Linux services follow the
  [limits for containers of different engines](across-engines.md#containers-of-different-engines). An external network cannot
  connect the two.

## Waiting for services

`WithExposedService` waits until something listens on the port inside the container. That wait runs a command there,
so the image needs a shell. A wait strategy that you pass is waited for in addition.

Without a shell in the image, use `WaitingFor` with a strategy that runs nothing in the container, such as
`UntilMessageIsLogged`. A port that only the file publishes is read with
`compose.GetServiceContainer("web").GetMappedPublicPort(80)`; `GetServicePort` needs `WithExposedService`.

## Differences from Testcontainers for .NET

- `new ComposeBuilder()` takes no image, because no compose container runs the project.
- `ComposeContainer` is not an `IContainer`: it has no `ExecAsync`, logs or ports of its own.
- `WithCopyFilesInContainer`, `WithComposeUpOption`, `WithComposeDownOption`, `WithPull` and the other container
  settings of the builder are gone. Missing images are pulled.
- `WithEnvironment` sets the variables that the files substitute.
