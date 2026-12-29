# dotnet-projects

GoldBull is a family of .NET 10 libraries and tools: a workflow engine, a Durable Task Framework stack, network-device
automation (NetTiller), text-to-records parsing (TextExtract), containerlab test labs, a Blazor application shell,
central log storage, localized log messages, on-call rota storage and notifications, data redaction, a ServiceNow
client, throwaway test containers (Berth) and SSH client and server libraries (under development). The [product table](docs/guide/index.md#products) says what each one does and where to start.

The repository is one multi-project solution organized product-first, one folder per product (foundation, workflow, dtfx,
opsrotaplus, logmgmt, servicenow, nettiller, sap, ssh, berth, apps), with dependency rules enforced by `test/architecture` rather than a
layer stack.

## Packages

The libraries are NuGet packages named `GoldBull.<Product>[.<Component>]`. Publishing a GitHub release pushes them to
[nuget.org](https://www.nuget.org/) and to GitHub Packages:

```bash
dotnet add package GoldBull.Workflow
```

Add `--prerelease` to take the newest pre-release (alpha, beta or release candidate) instead of the newest stable version.

[Getting started](https://saileshbellamkonda.github.io/dotnet-projects/getting-started.html) lists the packages of each product and shows how to build them yourself.

## Documentation

- **Using the libraries**: the [usage guide](docs/guide/index.md), also published to [GitHub Pages](https://saileshbellamkonda.github.io/dotnet-projects/). Start with
  [Getting started](https://saileshbellamkonda.github.io/dotnet-projects/getting-started.html).
- **Working on the repository**: the [contributor documentation](docs/README.md#contributor-documentation) and
  [contribution guide](CONTRIBUTING.md).

## License

[MIT](LICENSE). Material from third parties is listed in [third-party notices](THIRD-PARTY-NOTICES.md).
