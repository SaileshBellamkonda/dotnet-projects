# GoldBull.Berth.Modules.Vault

A throwaway HashiCorp Vault development server in a container for tests. The package is built on `GoldBull.Berth` and is
based on a modified copy of the Vault module of
[Testcontainers for .NET](https://github.com/testcontainers/testcontainers-dotnet).

```csharp
VaultContainer vault = new VaultBuilder("hashicorp/vault:2.2.0@sha256:e0acd3c681bdf57f002d7214e5d050b876e1704678005c6b0406dd96a65be919").Build();

await vault.StartAsync(cancellationToken);

string address = vault.GetBaseAddress();
```

The package needs a
[container runtime that Berth supports](https://saileshbellamkonda.github.io/dotnet-projects/berth/runtimes.html). The
container asks for the capability `IPC_LOCK`, with which its processes can lock memory of the machine that runs the
engine. The server runs in development mode with a known root token: use it for tests only.

## License of the server

The package contains no Vault software. Vault 1.15.0 and later, `hashicorp/vault:2.2.0` among them, is not open source:
it is licensed under the Business Source License 1.1, the file `/usr/share/doc/vault/LICENSE.txt` of the image, with
IBM as the licensor. Read it before you use this module. Non-production use is granted:

> The Licensor hereby grants you the right to copy, modify, create derivative works, redistribute, and make
> non-production use of the Licensed Work.

Production use is limited by the additional use grant:

> You may make production use of the Licensed Work, provided Your use does not include offering the Licensed Work to
> third parties on a hosted or embedded basis in order to compete with IBM Corp's paid version(s) of the Licensed Work.

The license defines the competitive offering. A use outside these terms needs a commercial license. Four years after a
version is published it comes under the Mozilla Public License 2.0.

Runtimes that this module is tested on: [the Berth modules guide](https://saileshbellamkonda.github.io/dotnet-projects/berth/modules.html).
