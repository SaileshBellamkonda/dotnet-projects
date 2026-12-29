# GoldBull.Berth.Modules.LowkeyVault

A throwaway [Lowkey Vault](https://github.com/nagyesta/lowkey-vault) server for tests, which stands in for Azure Key
Vault. The package is built on `GoldBull.Berth` and is based on a modified copy of the Lowkey Vault module of
[Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
LowkeyVaultContainer lowkeyVault = new LowkeyVaultBuilder("nagyesta/lowkey-vault:7.3.74-ubi10-minimal@sha256:a1c0c0ddaecd7adeef30ee242fc3066ef3768b4f702a2a6b0409712294547b71").Build();

await lowkeyVault.StartAsync(cancellationToken);

string baseAddress = lowkeyVault.GetBaseAddress();
X509Certificate2Collection certificates = await lowkeyVault.GetCertificateAsync();
```

The server uses TLS with a certificate of its own, which `GetCertificateAsync` returns. `GetAuthTokenUrl` is a stand-in
for the token endpoint of a managed identity. The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html).

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
