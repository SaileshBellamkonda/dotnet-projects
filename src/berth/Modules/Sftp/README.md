# GoldBull.Berth.Modules.Sftp

A throwaway SFTP server container for tests, from the image `atmoz/sftp`. The package is built on `GoldBull.Berth` and is
based on a modified copy of the Sftp module of
[Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
// The alpine tag as published on 2026-12-23.
SftpContainer sftp = new SftpBuilder("atmoz/sftp:alpine@sha256:cf3fbb95fb4577657af5962164a3dc020df68d56ad416014f5b9fafdec62dbb3").Build();

await sftp.StartAsync(cancellationToken);

string host = sftp.Hostname;
ushort port = sftp.GetMappedPublicPort(SftpBuilder.SFTP_PORT);
```

The user is `sftp` with the password `sftp`, and can upload into the directory `upload`; `WithUsername`, `WithPassword`
and `WithUploadDirectory` change them. The password is part of the container's command line, so use test values only.
Bring your own SFTP client. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

**Licence:** the image is not covered by the licence of this package. The `atmoz/sftp` project is published under the MIT
License; the image holds OpenSSH and a Linux distribution under their own licences.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
