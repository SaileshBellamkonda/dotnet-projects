# GoldBull.Workflow.Steps.Data

Ready-made workflow steps that run SQL against any ADO.NET provider: a query returning JSON rows, a non-query returning
the affected row count, and a scalar. Parameter values are bound as `DbParameter`s.

## Install

```bash
dotnet add package GoldBull.Workflow.Steps.Data
```

## Usage

Register your database provider and the steps. This example uses Npgsql, which you add yourself:

```csharp
using System.Data.Common;
using System.Text.Json.Nodes;
using GoldBull.Workflow;
using GoldBull.Workflow.Steps.Data;
using Npgsql;

DbProviderFactories.RegisterFactory("Npgsql", NpgsqlFactory.Instance);

builder.Services.Configure<DatabaseOptions>(options =>
{
    options.ConnectionString = builder.Configuration.GetConnectionString("orders")!;
    options.ProviderName = "Npgsql";
    options.MaxRows = 1000;
});
builder.Services.AddWorkflowWorker(worker => worker.AddDatabaseSteps());

// Inside a workflow:
IDatabaseSteps db = context.CreateClient<IDatabaseSteps>();
StepResponse<JsonArray> rows = await db.ExecuteQueryV2Async(
    "SELECT id, status FROM orders WHERE customer_id = @CustomerId",
    new Dictionary<string, object?> { ["CustomerId"] = input.CustomerId });
```

- **The SQL text is trusted input.** Only parameter values are protected. Never build the command from workflow input.
- Query results are stored in the workflow history, so a query returns at most 10000 rows unless `MaxRows` says
  otherwise; `null` removes the limit.
- With `AddDatabaseSteps("Reports")`, configure the options under that name and call
  `context.CreateClient<IDatabaseSteps>("Reports")`.

## Works with

- `GoldBull.Workflow` (installed with this package) and a workflow store.
- The ADO.NET provider package of your database.

## Documentation

[Step libraries: Data](https://saileshbellamkonda.github.io/dotnet-projects/workflow/step-libraries.html#2-data)
