# GoldBull.Workflow.Steps.Data

Workflow steps that run SQL through any ADO.NET provider: queries, changes, transactions, bulk inserts and exports to a
file. Parameter values are bound as `DbParameter`s.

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
    options.AllowedRoots.Add("/srv/exports"); // for Database/Export
});
builder.Services.AddWorkflowWorker(worker => worker.AddDatabaseSteps());

// Inside a workflow:
IDatabaseSteps db = context.CreateClient<IDatabaseSteps>();
StepResponse<JsonArray> rows = await db.ExecuteQueryV2Async(
    "SELECT id, status FROM orders WHERE customer_id = @CustomerId",
    new Dictionary<string, object?> { ["CustomerId"] = input.CustomerId });
```

With `AddDatabaseSteps("Reports")`, configure the options under that name and call
`context.CreateClient<IDatabaseSteps>("Reports")`.

## Steps

| Step | What it does |
|------|--------------|
| `Database/Query` | Returns the rows of a query as JSON. |
| `Database/NonQuery` | Runs a statement and returns the number of rows it changed. |
| `Database/Scalar` | Returns the first value of the first row. |
| `Database/Transaction` | Runs statements in one transaction: all of them commit, or none does. |
| `Database/BulkInsert` | Inserts rows into one table in one transaction. |
| `Database/Export` | Writes the result of a query to a CSV or JSON lines file on the worker. |

In a `Query` or `Scalar` result an array becomes a JSON array and a key and value type, such as `hstore`, a JSON object.
Dates, times, durations and bit strings are written as `Export` writes them, the same under every culture, for example
`2026-03-04` and `05:06:07.5000000`.

**The SQL text is trusted input.** Only parameter values are protected, so never build a command from workflow input.

Parameter values, rows and query results are kept in the workflow history, so they must hold no secret.

## Numbers

A parameter or a row value that comes from the input of a step is bound like this:

| Input | Bound as |
|-------|----------|
| A whole number that fits a 64-bit integer, such as `42` | `long` |
| A fraction, a number with an exponent or a larger whole number, such as `12.50` or `1e5` | `decimal` |
| A number past the range of `decimal`, or so small that `decimal` would cut it, such as `1e300` or `1e-30` | `double` |

A list takes one type for all its numbers. A .NET value that a caller in the same process puts into the dictionary keeps
its type.

On PostgreSQL a `decimal` is `numeric`: it keeps every digit in a `numeric` column and compares with `double precision`
and `real` columns. A query that returns a parameter returns it as `numeric`, and arithmetic with it is `numeric`. A
list is `numeric[]`, which needs a cast where the other side is a `double precision[]`, as in `values @> @xs::float8[]`.

SQLite has no decimal type, and `Microsoft.Data.Sqlite` binds a `decimal` as text. A column converts it by its type, but
in an expression it compares greater than every number. Turn it back into a number in the parameter hook:

```csharp
options.ConfigureDbParameter = parameter =>
{
    if (parameter.Value is decimal fraction)
    {
        parameter.Value = (double)fraction;
    }
};
```

## Transaction

```csharp
await db.ExecuteTransactionV1Async(
[
    new DatabaseStatementV1(
        "INSERT INTO payments (id) VALUES (@Id) ON CONFLICT DO NOTHING",
        new Dictionary<string, object?> { ["Id"] = input.PaymentId },
        SkipRestIfNoRows: true),
    new DatabaseStatementV1(
        "UPDATE accounts SET balance = balance - @Amount WHERE id = @Account",
        new Dictionary<string, object?> { ["Amount"] = input.Amount, ["Account"] = input.Account }),
]);
```

## Bulk insert

```csharp
await db.ExecuteBulkInsertV1Async(
    "sales.order_lines",
    ["order_id", "sku", "quantity"],
    [new JsonArray(17, "A-1", 2), new JsonArray(17, "B-4", 1)]);
```

Names are quoted, so write them as the database stores them. The provider needs a `DbCommandBuilder`, which
`Microsoft.Data.Sqlite` does not have. A date or a UUID given as text needs its type set with `ConfigureDbParameter` on
PostgreSQL.

## Export

```csharp
StepResponse<DatabaseExportResultV1> export = await db.ExecuteExportV1Async(
    "SELECT id, total, placed_at FROM orders",
    parameters: null,
    CommandType.Text,
    DatabaseExportFormat.Csv,
    "/srv/exports/orders.csv",
    overwrite: true);
// export.Data: RowCount, ByteCount, Sha256
```

- The file has to be below one of `AllowedRoots`, in a folder that exists. With no root, every export is refused.
- The result is read row by row. The file appears only when it is complete, so a failed export leaves no file and
  changes no existing one. A replaced file gets no permission it did not have.
- One value may have 1,048,576 characters as written and one row 4,194,304. Arrays and other types that are not text or
  binary are read whole by the provider before they are measured, and so is every value of `Microsoft.Data.Sqlite`.
- CSV has a header row and puts an apostrophe before text that a spreadsheet could run as a formula. A null and an empty
  text are both an empty field; JSON lines keeps them apart.
- Numbers, dates and times are written the same way under every culture. A value that .NET cannot hold, or an array with
  a null read by Npgsql without `ArrayNullabilityMode`, fails the step: cast it to text in the query.
- The file stays on the worker that wrote it.

## Limits

| Option | Default | Applies to |
|--------|---------|------------|
| `MaxRows` | 10,000 | The rows that `Query` returns; more fail the step |
| `MaxBulkRows` | 100,000 | The rows of one `BulkInsert` |
| `MaxExportBytes` | 1 GiB | The file that `Export` writes; a larger one fails the step and leaves no file |
| `CommandTimeout` | The provider's | Each command, rounded up to whole seconds |

`null` removes `MaxRows`, `MaxBulkRows` or `MaxExportBytes`.

## Running again

A step runs at least once: it can run again after the database committed. Guard a transaction with a business key, as
above, and give the table of a bulk insert a unique key. An export without `overwrite` fails on the file of an earlier
run.

A failed query, change, scalar or transaction keeps the message of the database. A failed bulk insert or export, and a
connection that cannot be opened, report the error type and SQL state only, since the message can quote row values or
the connection string.

## Works with

- `GoldBull.Workflow` (installed with this package) and a workflow store.
- The ADO.NET provider package of your database.

## Documentation

[Database steps](https://saileshbellamkonda.github.io/dotnet-projects/workflow/database.html) and
[Step libraries: Data](https://saileshbellamkonda.github.io/dotnet-projects/workflow/step-libraries.html#2-data)
