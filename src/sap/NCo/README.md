# GoldBull.Sap.NCo

A layer over the SAP .NET Connector (NCo 3.1) for calling RFC function modules and BAPIs: destinations registered for
dependency injection, typed calls, table reads mapped to your own types, BAPI transactions, a health check, and traces and
metrics.

**The SAP .NET Connector is not included.** Download NCo 3.1 for .NET from SAP (an SAP S-user account is required, under
SAP's license terms).

## Install

The package is not published to a package feed, because building it needs the connector files from SAP. Get the source,
copy NCo 3.1 into `build/ref/sapnco31/`, and reference `src/sap/NCo/Sap.NCo.csproj` from your project.

Then reference the connector files in your own project as well:

```xml
<ItemGroup>
  <Reference Include="path\to\sapnco\sapnco.dll" />
  <Reference Include="path\to\sapnco\sapnco_utils.dll" />
</ItemGroup>
```

Its native files (such as `ijwhost.dll` and `cpc4n.dll`) must also be in your output folder.

## Register

```csharp
services.AddSapRfcDestinations(configuration.GetSection("Sap:Destinations"));

RfcDestination destination = provider.GetRequiredKeyedService<RfcDestination>("ERP");
CompanyCodes codes = destination.Invoke<CompanyCodes>("BAPI_COMPANYCODE_GETLIST");
```

## Requirements

- A 64-bit Windows application (`net10.0-windows`, `win-x64`). The package cannot be trimmed or compiled ahead of time.
- Access to an SAP system and the authorizations for the function modules you call. `GetTable` uses `RFC_READ_TABLE`.

## Documentation

- [Calling SAP with GoldBull.Sap.NCo](https://saileshbellamkonda.github.io/dotnet-projects/sap/index.html)
