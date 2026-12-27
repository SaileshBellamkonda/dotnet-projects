# GoldBull.Berth.Modules.Keycloak

A throwaway Keycloak container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of the
Keycloak module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
KeycloakContainer keycloak = new KeycloakBuilder("quay.io/keycloak/keycloak:26.0.8").Build();

await keycloak.StartAsync(cancellationToken);

string baseAddress = keycloak.GetBaseAddress();
```

The administrator is `admin` with the password `admin` unless you call `WithUsername` and `WithPassword`. `WithRealm`
imports a realm file. Keycloak runs in its development mode (`start-dev`), so use the container for tests only. A
container engine with the `docker` command line has to be installed.

**Licence:** the image is not covered by the licence of this package. Keycloak is published under the Apache License 2.0;
the image is built on a Red Hat Universal Base Image and holds further software under its own licences.
