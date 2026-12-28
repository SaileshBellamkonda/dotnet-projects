# GoldBull.Berth.Modules.Bigtable

A throwaway Bigtable emulator in a container for tests. The package is built on `GoldBull.Berth` and is based on a
modified copy of the Bigtable module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
BigtableContainer bigtable = new BigtableBuilder("gcr.io/google.com/cloudsdktool/google-cloud-cli:582.0.0-emulators").Build();

await bigtable.StartAsync(cancellationToken);

string endpoint = bigtable.GetEmulatorEndpoint();
```

A container engine with the `docker` command line has to be installed.

## License of the emulator

The package contains no Google software. The image is the Google Cloud CLI image of Google, which holds the emulator.
Its file `/google-cloud-sdk/LICENSE` puts the Google Cloud CLI under the Apache License, Version 2.0, unless another
license file says otherwise, and says that using the CLI with a Google Cloud product is also governed by the terms of
that product. The emulator runs locally and needs no Google Cloud account. The image holds further software under its
own licenses.
