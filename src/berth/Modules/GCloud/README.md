# GoldBull.Berth.Modules.GCloud

One package for the Google Cloud emulator containers of Berth. It holds no code of its own and depends on:

- `GoldBull.Berth.Modules.BigQuery`
- `GoldBull.Berth.Modules.Bigtable`
- `GoldBull.Berth.Modules.Firestore`
- `GoldBull.Berth.Modules.PubSub`

It is based on the GCloud module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

Each module has its own namespace, builder and license notes: read the notes of an emulator in the read-me of its
package before you use it.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
