# GoldBull.Berth.Modules.PubSub

A throwaway Pub/Sub emulator in a container for tests. The package is built on `GoldBull.Berth` and is based on a
modified copy of the PubSub module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
PubSubContainer pubSub = new PubSubBuilder("gcr.io/google.com/cloudsdktool/google-cloud-cli:582.0.0-emulators@sha256:d343049a5b3fc0c880a51412ba0c53a3f6a3fc727978cef52931ea5f6fda5b9f").Build();

await pubSub.StartAsync(cancellationToken);

string endpoint = pubSub.GetEmulatorEndpoint();
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

## License of the emulator

The package contains no Google software. The image is the Google Cloud CLI image of Google, which holds the emulator.
Its file `/google-cloud-sdk/LICENSE` puts the Google Cloud CLI under the Apache License, Version 2.0, unless another
license file says otherwise, and says that using the CLI with a Google Cloud product is also governed by the terms of
that product. The emulator is a JAR of its own, which runs locally and needs no Google Cloud account; its start script
is under the Apache License, Version 2.0, and the JAR holds the license files of the libraries it includes, none for
Google's own code. The image holds further software under its own licenses.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
