# GoldBull.NetTiller.Testing

Test your device automation without devices. Record a real session and replay it, run against an in-memory device,
inject faults such as a dropped connection, and control time with a manual clock. It needs no test framework.

## Install

```shell
dotnet add package GoldBull.NetTiller.Testing
```

## Usage

Replay a recorded session. `transcriptPath` is a recording made with `AddRecording`:

```csharp
SessionRecording recording = await TranscriptReader.ReadFilesAsync([transcriptPath], cancellationToken);

ServiceCollection services = new();
services.AddSingleton<TimeProvider>(new ManualTimeProvider());   // replay needs the manual clock
services.AddNetTiller()
    .ConfigureDrivers(static drivers => drivers.AddCiscoIosDriver())
    .UseReplayProtocol();

await using ServiceProvider provider = services.BuildServiceProvider();
provider.GetRequiredService<ReplayRecordings>().Set("core-sw1", recording, ReplayMode.Tolerant);
```

To record, add the decorator and set `NetTillerOptions.SessionLogDirectory`:

```csharp
builder.Services
    .AddNetTiller(options => options.SessionLogDirectory = recordingDirectory)   // an absolute path
    .ConfigureDecorators(static decorators => decorators.AddRecording());
```

Also included:

- `UseFakeDeviceProtocol()` and `InMemoryDevice`: a device that stages, commits and rolls back configuration. It speaks
  its own small command language, so you supply a driver for it.
- `AddFaultInjection(FaultPlan)`, for example `FaultPlan.Empty.DropAfter("commit")`.
- Contract scenario sets in `GoldBull.NetTiller.Testing.Contracts` to check your own implementations of NetTiller
  interfaces.

## You also need

- `GoldBull.NetTiller.Core` (installed as a dependency) and the driver packages of the platforms you test.
- `Microsoft.Extensions.DependencyInjection`, to build the service provider as above.

## Documentation

[Testing guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/13-testing-your-app.md)
