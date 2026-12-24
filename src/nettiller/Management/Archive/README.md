# GoldBull.NetTiller.Management.Archive

A configuration archive for NetTiller. It reads the configuration of a network device, redacts it, keeps each version in
a Git repository or a store of your own, and reports how it drifts from the previous version or from the configuration
you intend. It only reads devices.

## Install

```shell
dotnet add package GoldBull.NetTiller.Management.Archive
```

## Usage

```csharp
builder.Services
    .AddNetTiller("NetTiller")
    .UseSshProtocol("NetTiller:Ssh")
    .ConfigureDrivers(static drivers => drivers.AddCiscoIosDriver())
    .UseGitArchive("/var/lib/nettiller/archive", options => options.HashKey = hashKey);
```

`UseGitArchive` needs an absolute directory and Git 2.28 or later on the `PATH`. Then capture and report:

```csharp
_ = await archiver.CaptureAsync(client, target, cancellationToken: cancellationToken);
ConfigDriftReport report = await analyzer.ReportAsync(cancellationToken: cancellationToken);
string markdown = report.ToMarkdown();
```

`archiver` is a `ConfigArchiver` and `analyzer` a `ConfigDriftAnalyzer`, both from the service provider.

## Before the first capture

- Redaction is best effort and the history is permanent. Keep the directory and every report private.
- Set `ConfigArchiveOptions.HashKey`.
- The archive is not a restorable backup.

## You also need

- `GoldBull.NetTiller.Core` (installed as a dependency).
- A protocol package and a driver package to read a device.

## Documentation

[Configuration archive guide](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/21-archive-and-compliance.html)
