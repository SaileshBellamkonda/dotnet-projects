# GoldBull.Berth.Modules.Firestore

A throwaway Firestore emulator in a container for tests. The package is built on `GoldBull.Berth` and is based on a
modified copy of the Firestore module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
FirestoreContainer firestore = new FirestoreBuilder("gcr.io/google.com/cloudsdktool/google-cloud-cli:582.0.0-emulators@sha256:d343049a5b3fc0c880a51412ba0c53a3f6a3fc727978cef52931ea5f6fda5b9f").Build();

await firestore.StartAsync(cancellationToken);

string endpoint = firestore.GetEmulatorEndpoint();
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

## License of the emulator

The package contains no Google software. The image is the Google Cloud CLI image of Google, which holds the emulator.
Its file `/google-cloud-sdk/LICENSE` puts the Google Cloud CLI under the Apache License, Version 2.0, unless another
license file says otherwise, and says that using the CLI with a Google Cloud product is also governed by the terms of
that product. The emulator is a JAR of its own, which runs locally and needs no Google Cloud account. Its file
`FIRESTORE_EMULATOR_LICENSES` says that the code of the JAR under `com/google/**` is owned by Google, with the
exceptions that it lists under the Apache License, and gives no license of its own for the rest. The image holds further
software under its own licenses.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
