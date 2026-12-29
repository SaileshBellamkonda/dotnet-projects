# GoldBull.Berth.Modules.Keycloak

A throwaway Keycloak container for tests. The package is built on `GoldBull.Berth` and is based on a modified copy of the
Keycloak module of [Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
KeycloakContainer keycloak = new KeycloakBuilder("quay.io/keycloak/keycloak:26.0.8@sha256:09a381c715ab0b111835b70f2905955274843a219c6f27efb348e4d9f4086858").Build();

await keycloak.StartAsync(cancellationToken);

string baseAddress = keycloak.GetBaseAddress();
```

The administrator is `admin` with the password `admin` unless you call `WithUsername` and `WithPassword`. `WithRealm`
imports a realm file. Keycloak runs in its development mode (`start-dev`), so use the container for tests only. The
package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Before version 26, Keycloak demands HTTPS from a link-local address, and an engine such as `wslc` can forward a
published port from one. Where the server refuses the host for that reason, the module sets each realm with
`sslRequired=external` to `none` while the container starts.

**Licence:** the image is not covered by the licence of this package. Keycloak is published under the Apache License 2.0;
the image is built on a Red Hat Universal Base Image and holds further software under its own licences.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
