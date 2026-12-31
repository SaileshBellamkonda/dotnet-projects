# Berth: throwaway containers for tests

`GoldBull.Berth` creates throwaway containers, networks, volumes and images for tests through a fluent builder API. It
is a modified copy of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet) 4.17.0 that
drives an engine by its command line instead of the Docker Engine API. So it runs Linux containers with `docker`,
`nerdctl`, WSL containers (`wslc`) or Docker inside a WSL distribution, and Windows containers with a Windows Docker
engine.

| Page | What it covers |
|---|---|
| [Runtimes](runtimes.md) | How a runtime is chosen, what each one needs, settings and cleanup |
| [Limits across engines](across-engines.md) | What a runtime cannot do, pause, networks, Windows containers, builds |
| [Compose](compose.md) | Compose files: supported keys and differences |
| [Modules](modules.md) | Which modules are tested on which runtime, and image licences |

## Install

Add the module you need, or `GoldBull.Berth` for generic containers:

```bash
dotnet add package GoldBull.Berth.Modules.PostgreSql
dotnet add package GoldBull.Berth
```

The packages target `net10.0` and make no trimming or native AOT claim. They add global `using` directives for their
namespaces; set the MSBuild property `DisableAutoUsings` to `true` to turn that off.

You also need a container engine: see [Runtimes](runtimes.md#what-each-runtime-needs).

## Start a container

```csharp
await using PostgreSqlContainer postgres = new PostgreSqlBuilder("postgres:15.17@sha256:f30e3de0ac9cc938dac627ef2231099867c694b5f949fadb924c8c977428c399").Build();
await postgres.StartAsync(cancellationToken);

string connectionString = postgres.GetConnectionString();
```

Without a module, name the image, the ports and what to wait for:

```csharp
await using IContainer web = new ContainerBuilder("nginx:1.29@sha256:1881968aff6f7cdcc4b888c00a11f4ce241ad7ec957e0cb4a9e19e93a3ff87ea")
	.WithPortBinding(80, true)
	.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request.ForPort(80)))
	.Build();

await web.StartAsync(cancellationToken);

Uri address = new UriBuilder("http", web.Hostname, web.GetMappedPublicPort(80)).Uri;
```

A wait strategy that never succeeds runs for one hour by default. Set a shorter `wait.strategy.timeout` in CI, see
[Settings](runtimes.md#settings).

## Secrets in the log

Berth logs each command that runs in a container. The modules hide the passwords of their own commands, and Vault the
values of `key=value` in its init commands; they are logged as `***`. Add a pattern for a secret of your own:

```csharp
IContainer container = new ContainerBuilder("alpine:3.22")
    .WithLogMask(LogMask.ValueOf("--token"))
    .Build();
```

A pattern is matched against the arguments joined by spaces, and patterns add up. Only this log line is masked, not the
output of the command or what the engine records.

## xunit

`GoldBull.Berth.XunitV3` (xunit v3) and `GoldBull.Berth.Xunit` (xunit v2) hold base classes and fixtures:
`ContainerTest` starts a container for each test, `ContainerFixture` shares one between the tests of a class, and
`DbContainerTest` and `DbContainerFixture` also open database connections.

```csharp
public sealed class RedisTest(ITestOutputHelper output) : ContainerTest<RedisBuilder, RedisContainer>(output)
{
	protected override RedisBuilder Configure() => new("redis:7.0.15@sha256:352c1fdadc91926edda08f45aeb3f27f37194c2f14101229c0523a11195c96e3");

	[Fact]
	public void Has_a_connection_string() => Assert.NotEmpty(Container.GetConnectionString());
}
```

The repository tests the v3 package. The v2 package has no tests of its own.

`GoldBull.Berth.XunitV3` is built against `xunit.v3` 4.0. From xunit 4, a test case orderer orders only the cases of
one test method. Tests that depend on the order of the methods of a class need `[TestMethodOrderer]`.

## Moving from Testcontainers for .NET

- Packages and namespaces change: `Testcontainers` becomes `GoldBull.Berth`, `Testcontainers.<Name>` becomes
  `GoldBull.Berth.Modules.<Name>`, and `Testcontainers.Xunit` and `Testcontainers.XunitV3` become
  `GoldBull.Berth.Xunit` and `GoldBull.Berth.XunitV3`.
- `WithDockerEndpoint` is gone. `WithRuntime` names a [runtime](runtimes.md#how-the-runtime-is-chosen), and
  `DOCKER_HOST` and Docker contexts still select the engine of the `docker` runtime.
- The model and exception types, such as `DockerApiException`, are in `GoldBull.Berth.Models`. There is no dependency
  on `Docker.DotNet`.
- No Ryuk container runs. [A watchdog process](runtimes.md#cleanup) removes what a test run leaves.
- A setting that a runtime cannot apply throws a `NotSupportedException` that names it.
- Constants are `UPPER_SNAKE_CASE`: `RedisPort` of a builder is `RedisBuilder.REDIS_PORT`.
- Pausing a container on `wslc` needs [`WithPauseSupport()`](across-engines.md#pause).
- [`ComposeBuilder` changed](compose.md#differences-from-testcontainers-for-net).

Names that carried the Testcontainers brand changed:

| Testcontainers | Berth |
|---|---|
| `TESTCONTAINERS_<NAME>` | `GB_BERTH_<NAME>` |
| `TESTCONTAINERS_RYUK_DISABLED`, `ryuk.disabled` | `GB_BERTH_CLEANUP_DISABLED`, `cleanup.disabled` |
| `~/.testcontainers.properties` | `~/.gb-berth.properties` |
| `TestcontainersSettings`, `.ResourceReaperEnabled` | `BerthSettings`, `.CleanupEnabled` |
| `TestcontainersStates`, `TestcontainersHealthStatus` | `ContainerStates`, `ContainerHealthStatus` |
| `ResourceReaper` | `ResourceCleanup` |
| `host.testcontainers.internal` | `host.gb-berth.internal` |
| Labels `org.testcontainers.*` | Labels `gb.berth.*` |

The old names are not read, and `tc.host` is gone.
