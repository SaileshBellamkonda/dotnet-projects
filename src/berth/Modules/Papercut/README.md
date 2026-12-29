# GoldBull.Berth.Modules.Papercut

A throwaway Papercut SMTP container for tests, a mail server that keeps every message instead of delivering it. The
package is built on `GoldBull.Berth` and is based on a modified copy of the Papercut module of
[Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
PapercutContainer papercut = new PapercutBuilder("changemakerstudiosus/papercut-smtp:7.0.2@sha256:edaad598b6d2f84e73e9f7f7f3e05f04da54677643664854c7a141fabd5835f7").Build();

await papercut.StartAsync(cancellationToken);

ushort smtpPort = papercut.SmtpPort;
string baseAddress = papercut.GetBaseAddress();
```

Send mail to `papercut.Hostname` and `SmtpPort`, and read it through the HTTP API at the base address. Neither has
authentication, so use the container for tests only. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

**Licence:** the image is not covered by the licence of this package. Papercut SMTP is published under the Apache License
2.0; the image holds further software under its own licences.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
