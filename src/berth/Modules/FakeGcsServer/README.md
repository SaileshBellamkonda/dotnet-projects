# GoldBull.Berth.Modules.FakeGcsServer

A throwaway Google Cloud Storage emulator in a container for tests. The package is built on `GoldBull.Berth` and is
based on a modified copy of the FakeGcsServer module of
[Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
FakeGcsServerContainer storage = new FakeGcsServerBuilder("fsouza/fake-gcs-server:1.47.8").Build();

await storage.StartAsync(cancellationToken);

string baseUri = storage.GetConnectionString();
```

A container engine with the `docker` command line has to be installed.

## License of the emulator

The package contains no software of the emulator. The image is
[fake-gcs-server](https://github.com/fsouza/fake-gcs-server), a community project under the BSD 2-Clause License; it is
not a product of Google. The image holds further software under its own licenses.
