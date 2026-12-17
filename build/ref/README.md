# `build/ref/`

Third-party binaries that ship under a license MSBuild cannot restore via NuGet. Each subdirectory is
gitignored, so install it locally before building the project(s) that need it.

## `sapnco31/` — SAP Connector for Microsoft .NET 3.1 (NCo 3.1)

Required by `Sap.NCo` (`src/foundation/Sap/NCo/Sap.NCo.csproj` sets `UseSAPDotNetConnector=true`).

SAP NCo is distributed only to holders of an SAP S-user account under SAP's own license terms
(`licenses.txt` in the archive); it is not redistributable and must never be committed to this
repository.

**Install**:

1. Download NCo 3.1 for .NET (core) from the [SAP Support Portal](https://support.sap.com/nco)
   (requires an S-user account).
2. Unzip its contents into `build/ref/sapnco31/` so that `sapnco.dll`, `sapnco_utils.dll`,
   `ijwhost.dll`, `cpc4n.dll`, and the accompanying `.pdb`/`.txt`/`.chm` files sit directly in that
   directory.
3. Build normally. `Sap.NCo` picks the files up via the `Reference`/`None` items
   conditioned on `UseSAPDotNetConnector` in `build/BeforeMicrosoftNETSdkTargets.props`.

Without this directory populated, every other project still builds; only
`Sap.NCo` (and anything referencing it) fails.

This project is excluded from CI (neither `dotnet-projects.linux.slnf` nor `dotnet-projects.windows-ci.slnf` holds it;
`dotnet-projects.windows.slnf` does, for a machine with these files). See
[`docs/dev/ci.md`](../../docs/dev/ci.md#ci-build-scope) for the local-verification
requirement.
