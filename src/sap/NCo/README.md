# GoldBull.Sap.NCo

A layer over the SAP .NET Connector (NCo 3.1) for calling RFC function modules: destinations registered for dependency
injection, retries on communication errors, and table reads mapped straight to your own types.

**The SAP .NET Connector is not included.** Download NCo 3.1 for .NET from SAP (an SAP S-user account is required, under
SAP's license terms).

## Install

```bash
dotnet add package GoldBull.Sap.NCo
```

Then reference the connector files you got from SAP in your own project:

```xml
<ItemGroup>
  <Reference Include="path\to\sapnco\sapnco.dll" />
  <Reference Include="path\to\sapnco\sapnco_utils.dll" />
</ItemGroup>
```

Its native files (such as `ijwhost.dll` and `cpc4n.dll`) must also be in your output folder.

## Usage

```csharp
using GoldBull.Sap.NCo;
using Microsoft.Extensions.DependencyInjection;
using SAP.Middleware.Connector;

services.AddSapRfcDestinations(new Dictionary<string, IReadOnlyDictionary<string, string>>
{
    ["ERP"] = new Dictionary<string, string>
    {
        ["ASHOST"] = "sap.example.com",
        ["SYSNR"] = "00",
        ["CLIENT"] = "100",
        ["USER"] = user,
        ["PASSWD"] = password,
    },
});
RfcDestination destination = provider.GetRequiredKeyedService<RfcDestination>("ERP");

IRfcFunction function = destination.Repository.CreateFunction("STFC_CONNECTION");
function.SetValue("REQUTEXT", "hello");
function.InvokeWithRetry(destination);
IEnumerable<Material> materials = destination.GetTable<Material>("MARA", ["MATNR", "MTART"], maxRows: 100);

public class Material
{
    [RefName("MATNR")] public string? Number { get; set; }
    [RefName("MTART")] public string? Type { get; set; }
}
```

## Requirements

- A 64-bit Windows application (`net10.0-windows`, `win-x64`). The package cannot be trimmed or compiled ahead of time.
- Access to an SAP system and the authorizations for the function modules you call. `GetTable` uses `RFC_READ_TABLE`.
