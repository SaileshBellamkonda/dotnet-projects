# SAP RFC with GoldBull.Sap.NCo

`GoldBull.Sap.NCo` is a layer over the SAP .NET Connector (NCo 3.1) for calling RFC function modules and BAPIs.

## Install

The package is not published to a package feed, because building it needs the connector files from SAP (an SAP S-user
account is required, under SAP's license terms). Get the source, copy NCo 3.1 into `build/ref/sapnco31/`, and reference
`src/sap/NCo/Sap.NCo.csproj` from your project. Then reference the connector files in your own project as well:

```xml
<ItemGroup>
  <Reference Include="path\to\sapnco\sapnco.dll" />
  <Reference Include="path\to\sapnco\sapnco_utils.dll" />
</ItemGroup>
```

Its native files (such as `ijwhost.dll` and `cpc4n.dll`) must also be in your output folder.

The library needs a 64-bit Windows application (`net10.0-windows`, `win-x64`), and it cannot be trimmed or compiled ahead
of time. You need access to an SAP system and the authorizations for the function modules you call.

## Register destinations

A destination is registered once per process and resolved by its name. Pass the NCo parameters in code:

```csharp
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
```

Or read them from configuration, where each child of the section is a destination and its keys are NCo parameter names:

```csharp
services.AddSapRfcDestinations(configuration.GetSection("Sap:Destinations"));
```

```json
{ "Sap": { "Destinations": { "ERP": { "ASHOST": "sap.example.com", "SYSNR": "00", "CLIENT": "100" } } } }
```

Keep `USER` and `PASSWD` in a secret store or in environment variables, such as `Sap__Destinations__ERP__PASSWD`. The
call fails at startup on a key that NCo does not know, on a destination that does not set exactly one of `ASHOST`,
`MSHOST` and `WSHOST`, and on a server without its system number, system ID or port.

## Call function modules

`Invoke<T>` takes the parameters from an object and returns the results as one. A property is matched to a parameter or
field by its name or its `RefName`, without regard to case. A collection is a table and any other class a structure.

```csharp
CompanyCodes result = destination.Invoke<CompanyCodes>("BAPI_COMPANYCODE_GETLIST");
Echo echo = destination.Invoke<Echo>("STFC_CONNECTION", new { ReQuText = "hello" });

public class Echo
{
    public string? EchoText { get; set; }
}

public class CompanyCodes
{
    [RefName("COMPANYCODE_LIST")] public List<CompanyCode>? Items { get; set; }
}

public class CompanyCode
{
    [RefName("COMP_CODE")] public string? Code { get; set; }
    [RefName("COMP_NAME")] public string? Name { get; set; }
}
```

A request property that has a value and matches no parameter is an error. A response property that matches none keeps the
value a new instance has, so check the spelling of response names.

`Invoke<T>` calls the function once. To retry a function that is safe to run twice, work with the `IRfcFunction`:

```csharp
IRfcFunction function = destination.Repository.CreateFunction("STFC_CONNECTION");
function.SetValues(new { ReQuText = "hello" });
function.InvokeWithRetry(destination);
Echo answer = function.GetValues<Echo>();
```

Only communication and resource failures are retried. A logon failure is not, because repeating it can lock the account.

## Read tables

`GetTable<T>` reads a table through `RFC_READ_TABLE`, in batches that are retried, and maps each row. `RfcQuery.Where`
writes the values of an interpolated string as ABAP literals, so that input cannot change what the clause means:

```csharp
string[] types = ["FERT", "HALB"];
IEnumerable<Material> materials = destination.GetTable<Material>(
    "MARA",
    ["MATNR", "MTART"],
    maxRows: 100,
    query: RfcQuery.Where($"MTART IN {types} AND ERSDA >= {new DateOnly(2026, 1, 1)}"));

public class Material
{
    [RefName("MATNR")] public string? Number { get; set; }
    [RefName("MTART")] public string? Type { get; set; }
}
```

Write no quotes around a placeholder. Only the values are protected: never build the rest of a clause, or a table or
field name, from input. In a value used with `LIKE`, `%` and `_` stay wildcards.

A clause can be of any length; it is split into the 72-character rows that SAP takes. Two things cannot be split, and
raise an `ArgumentException`: a word of more than 72 characters outside quotes, and a `"` far into a quoted value of more
than 72 characters. SAP itself rejects a value that is longer than its column.

`RFC_READ_TABLE` needs its own authorizations, and SAP can restrict the tables it reads.

## Run BAPIs

A BAPI's changes are saved only by a commit in the same stateful session. A transaction keeps that session, and rolls
back when it is disposed without a commit:

```csharp
using BapiTransaction transaction = destination.BeginBapiTransaction();
IRfcFunction create = destination.Repository.CreateFunction("BAPI_SALESORDER_CREATEFROMDAT2");
create.SetValues(order);
transaction.Invoke(create); // throws BapiException on an E or A message in RETURN
transaction.Commit();
```

Use and dispose the transaction on the thread that started it, without an `await` in between. After a failed call it can
only be rolled back. Outside a transaction, `GetBapiMessages` and `ThrowIfBapiError` read the `RETURN` parameter of any
BAPI. `BapiException` is in `GoldBull.Sap.NCo.Exceptions`.

## Check health

```csharp
services.AddHealthChecks().AddSapRfcHealthCheck("sap-erp", "ERP");
```

The check pings the destination. When SAP refuses the logon, it keeps reporting the failure without trying again until
the application restarts, so that a wrong password does not lock the account.

## Trace and measure

```csharp
services.AddOpenTelemetry()
    .WithTracing(tracing => tracing.AddSource(SapNcoDiagnostics.ActivitySourceName))
    .WithMetrics(metrics => metrics.AddMeter(SapNcoDiagnostics.MeterName));
```

| Signal | Name | Tags |
|---|---|---|
| Span | `sap.rfc.call` | `sap.rfc.function`, `sap.rfc.destination`, `error.type` |
| Histogram, seconds | `sap.rfc.client.duration` | `sap.rfc.function`, `sap.rfc.destination`, `error.type` |
| Connections | `sap.rfc.client.connections` | `sap.rfc.destination`, `sap.rfc.connection.state` (`used` or `idle`) |

The calls that the library makes are reported: those of `Invoke<T>`, `InvokeWithRetry`, `GetTable` and a BAPI
transaction. A call you make with NCo's own `Invoke` is not. Messages and parameters are never recorded.
