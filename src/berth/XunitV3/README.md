# GoldBull.Berth.XunitV3

Base classes and fixtures that give xunit v3 tests a `GoldBull.Berth` container. The package is based on a modified copy of
[Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

- `ContainerTest<TBuilderEntity, TContainerEntity>` starts a container for each test.
- `ContainerFixture<TBuilderEntity, TContainerEntity>` shares one container between the tests of a class.
- `DbContainerTest` and `DbContainerFixture` also open connections to the database in the container.

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Installation and use: [the Berth guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/index.html).
