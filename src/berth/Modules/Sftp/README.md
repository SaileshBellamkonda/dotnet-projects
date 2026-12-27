# GoldBull.Berth.Modules.Sftp

A throwaway SFTP server container for tests, from the image `atmoz/sftp`. The package is built on `GoldBull.Berth` and is
based on a modified copy of the Sftp module of
[Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
SftpContainer sftp = new SftpBuilder("atmoz/sftp:alpine").Build();

await sftp.StartAsync(cancellationToken);

string host = sftp.Hostname;
ushort port = sftp.GetMappedPublicPort(SftpBuilder.SftpPort);
```

The user is `sftp` with the password `sftp`, and can upload into the directory `upload`; `WithUsername`, `WithPassword`
and `WithUploadDirectory` change them. The password is part of the container's command line, so use test values only.
Bring your own SFTP client. A container engine with the `docker` command line has to be installed.

**Licence:** the image is not covered by the licence of this package. The `atmoz/sftp` project is published under the MIT
License; the image holds OpenSSH and a Linux distribution under their own licences.
