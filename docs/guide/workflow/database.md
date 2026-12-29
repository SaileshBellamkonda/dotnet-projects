# Database steps

> **Scope**: the six `Database` steps of `GoldBull.Workflow.Steps.Data`, which run SQL through any ADO.NET provider.

| Step | What it does | Result |
|---|---|---|
| `Database/Query` | Returns the rows of a query | `JsonArray` |
| `Database/NonQuery` | Runs a statement | Rows changed |
| `Database/Scalar` | Returns the first value of the first row | `JsonNode` |
| `Database/Transaction` | Runs statements in one transaction | `RowsAffected`, `Skipped` |
| `Database/BulkInsert` | Inserts rows into one table | `RowsInserted` |
| `Database/Export` | Writes a query to a file on the worker | `RowCount`, `ByteCount`, `Sha256` |

**The command text is trusted input.** Only parameter values are bound as `DbParameter`s. The command text, the command
type and the parameter names go to the provider as given, so never build them from a workflow input, an HTTP response or
a message. Give the account of the connection string only the rights the workflows need.

> [!WARNING]
> **SQLite: a fraction can make a condition match every row.** `Microsoft.Data.Sqlite` sends a `decimal` as text, and
> the steps bind a fraction of the workflow input as `decimal`. In an expression SQLite treats text as greater than every
> number, so `DELETE FROM t WHERE column - 1 < @x` can empty the table. Before you use these steps with SQLite, set the
> parameter hook that binds `double`:
>
> ```csharp
> options.ConfigureDbParameter = parameter =>
> {
>     if (parameter.Value is decimal fraction)
>     {
>         parameter.Value = (double)fraction;
>     }
> };
> ```
>
> SQLite has no decimal type, so it has no exact decimal to lose here.

## 1. Register

```bash
dotnet add package GoldBull.Workflow.Steps.Data
```

Add the package of your database provider too, and register its factory. This example uses Npgsql:

```csharp
DbProviderFactories.RegisterFactory("Npgsql", NpgsqlFactory.Instance);

builder.Services.Configure<DatabaseOptions>(options =>
{
    options.ConnectionString = builder.Configuration.GetConnectionString("orders")!;
    options.ProviderName = "Npgsql";
    options.AllowedRoots.Add("/srv/exports"); // only for Database/Export
});
builder.Services.AddWorkflowWorker(worker => worker.AddDatabaseSteps());
```

`AddDatabaseSteps` takes an optional key, for a second database. With `AddDatabaseSteps("Reports")` the options have the
name `Reports`, the steps run as `Reports/Database/Query` and so on, and a workflow calls
`context.CreateClient<IDatabaseSteps>("Reports")`.

| Option | Default | Meaning |
|---|---|---|
| `ConnectionString` | required | The connection string |
| `ProviderName` | required | The name the factory is registered under |
| `ConfigureDbParameter` | none | Runs for every parameter before it is added |
| `ConfigureDbCommand` | none | Runs for every command before it executes |
| `CommandTimeout` | the provider's | Time limit of each command, rounded up to whole seconds |
| `MaxRows` | 10,000 | Rows that `Query` returns |
| `MaxBulkRows` | 100,000 | Rows of one `BulkInsert` |
| `AllowedRoots` | empty | Folders that `Export` may write to |
| `MaxExportBytes` | 1 GiB | Size of the file that `Export` writes |

The host does not start without `ConnectionString` and `ProviderName`. A limit below 1 fails when the steps are created,
and `null` removes it.

A positive `CommandTimeout` is rounded up to the next whole second, so 200 milliseconds is 1 second. Zero and
`Timeout.InfiniteTimeSpan` become 0, which most providers read as no limit. Npgsql refuses a negative time of one second
or more, and the step fails.

## 2. Query, NonQuery and Scalar

```csharp
IDatabaseSteps db = context.CreateClient<IDatabaseSteps>();
Dictionary<string, object?> parameters = new() { ["CustomerId"] = input.CustomerId };

StepResponse<JsonArray> rows = await db.ExecuteQueryV2Async(
    "SELECT id, status FROM orders WHERE customer_id = @CustomerId", parameters);
StepResponse<int> changed = await db.ExecuteNonQueryV2Async(
    "UPDATE orders SET status = 'seen' WHERE customer_id = @CustomerId", parameters);
StepResponse<JsonNode> count = await db.ExecuteScalarV2Async(
    "SELECT count(*) FROM orders WHERE customer_id = @CustomerId", parameters);
```

All three take an optional `CommandType`, `Text` by default.

- `Query` returns one object for each row, named by column. Two columns with the same name fail the step.
- `NonQuery` returns what the provider reports, which is -1 for a statement that reports no number.
- `Scalar` returns `null` for no row and for a database null.

In a `Query` or `Scalar` result, numbers, booleans, text and UUIDs become JSON values and binary becomes Base64. An
array becomes a JSON array whose elements are converted in the same way, and an array of several dimensions becomes
nested arrays. A key and value type, such as `hstore`, becomes a JSON object. These values become strings:

| Value | Form | Example |
|---|---|---|
| Date | `yyyy-MM-dd` | `2026-03-04` |
| Time of day | `HH:mm:ss.fffffff` | `05:06:07.5000000` |
| Duration | `[-][d.]hh:mm:ss[.fffffff]` | `-1.02:03:04` |
| Timestamp | ISO 8601, with `Z` or an offset where the value has one | `2026-03-04T03:06:07.5Z` |
| Bit string | Its digits | `1010` |
| `float` or `double` that JSON has no number for | `NaN`, `Infinity` or `-Infinity` | `NaN` |

`Export` writes the same text, except that it always writes seven digits of the second in a timestamp. Npgsql gives a
`bit(1)` as a boolean. It reads `infinity` and `-infinity` of a date or timestamp as the largest and smallest value of
.NET, in the years 9999 and 1, and writes no `Z` for them.

Any other value becomes its own text, which does not depend on the culture of the worker, with dates and times year
first. A numeric range is `[1.5,2.5)`, a date range `[2026-03-04,2026-03-06)`, and a timestamp with time zone range
`[2026-03-04 03:06:07Z,)`. A type without a text of its own gives only the name of its type. Cast such a column in the
SQL, for example to text or JSON.

Npgsql reads a null out of an array of numbers, booleans, UUIDs or timestamps only when the connection string sets
`Array Nullability Mode` to `PerInstance` or `Always`. Without it the step fails.

## 3. Transaction

`Database/Transaction` runs a list of statements in one transaction, in order: all of them commit, or none does. A
statement is a `DatabaseStatementV1(Command, Parameters, CommandType, SkipRestIfNoRows)`, and a second argument sets the
`IsolationLevel`. A statement must not run `COMMIT` or `ROLLBACK` itself.

The result holds `RowsAffected`, one number for each statement that ran, and `Skipped`.

### Make a transaction safe to retry

A step runs at least once. It can run again after the database committed: a worker stops before the result is recorded,
or the connection is lost during the commit. To keep the second run from repeating the effect:

1. Keep a table with a unique constraint on a business key, such as a payment id.
2. Make the first statement insert the key with `ON CONFLICT DO NOTHING`.
3. Set `SkipRestIfNoRows` on that statement.

```csharp
IDatabaseSteps db = context.CreateRetryableClient<IDatabaseSteps>(
    new StepRetryPolicy(TimeSpan.FromSeconds(5), maxAttempts: 5));

StepResponse<DatabaseTransactionResultV1> result = await db.ExecuteTransactionV1Async(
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

The first run inserts the key and updates the account. A second run inserts no row, leaves out the update and succeeds
with `Skipped` set to `true`, which means that the work is already done. Take the key from the workflow input, so that
every run uses the same one.

> [!CAUTION]
> A guard that changes no row does not roll back. The statements before it are committed. So put the key insert first,
> and do not set `SkipRestIfNoRows` on a later statement, such as an update with a balance condition: the key would be
> committed without the payment, and a retry would skip it.

A statement with `SkipRestIfNoRows` has to report a number of rows. A `SELECT` there fails the step and rolls back.

## 4. Bulk insert

```csharp
await db.ExecuteBulkInsertV1Async(
    "sales.order_lines",
    ["order_id", "sku", "quantity"],
    [new JsonArray(17, "A-1", 2), new JsonArray(17, "B-4", 1)]);
```

The step inserts all rows in one transaction, or none. `batchSize`, 500 by default, is the number of rows sent at a time.

- The table is `name` or `schema.name`. Each name is an ASCII letter or underscore followed by letters, digits and
  underscores, at most 63 characters. A column is named once, ignoring case.
- Each row is an array with one value for each column. With no rows the step succeeds without connecting.
- The names are quoted by the provider's `DbCommandBuilder`. A provider without one, such as `Microsoft.Data.Sqlite`,
  cannot run the step. Neither can a provider that does not take `@p0` as a parameter name, such as ODBC or Oracle.
- A table name from workflow input is safe to quote, but it decides where the rows go. Only the rights of the connection
  limit that.
- The rows go in a `DbBatch`, one `INSERT` each. With `ConfigureDbCommand` set, each row is a command of its own.

A unique constraint on the table makes a second run fail instead of inserting the rows again.

### PostgreSQL

- Quoted names are matched as written. PostgreSQL keeps a name created without quotes in lower case, so write it in
  lower case.
- The step does not use `COPY`.
- PostgreSQL does not turn a text parameter into a `uuid`, `timestamptz` or `jsonb` column, and the insert fails with
  SQLSTATE 42804. Let the server type the text values:

  ```csharp
  options.ConfigureDbParameter = parameter =>
  {
      if (parameter.Value is string)
      {
          ((NpgsqlParameter)parameter).NpgsqlDbType = NpgsqlDbType.Unknown;
      }
  };
  ```

  The hook applies to every `Database` step of the registration. Use a keyed registration to limit it.
- A failure names the rows of the batch, not the row, unless the connection string sets
  `Include Failed Batched Command=true`.

## 5. Export

```csharp
StepResponse<DatabaseExportResultV1> export = await db.ExecuteExportV1Async(
    "SELECT id, total, placed_at FROM orders",
    parameters: null,
    CommandType.Text,
    DatabaseExportFormat.Csv,
    "/srv/exports/orders.csv",
    overwrite: true);
```

The formats are `Csv` and `JsonLines`, both UTF-8 without a byte order mark.

### The file

- The path is absolute, below one of `AllowedRoots`, in a folder that exists. With no root every export is refused.
  Links are followed and checked again. As for the [file steps](files.md#2-roots), the check is not a sandbox against
  another process that can write below a root.
- The rows go into a temporary file beside the target, which takes its place when the whole result is written. A failed,
  canceled or too large export leaves no file and changes no existing one.
- An existing file needs `overwrite`. On Unix the new file gets no permission that the replaced one did not have. Its
  owner, group and access lists are those of a new file.
- The file stays on the worker that wrote it.

### The content

- The result is read row by row, so `MaxRows` does not apply. Only the first result set is written.
- One value may have 1,048,576 characters as written and one row 4,194,304. Arrays and other types that are not text or
  binary are read whole by the provider before they are measured, and so is every value of `Microsoft.Data.Sqlite`.
- Numbers, dates and times are written the same way under every culture, binary as Base64, arrays as JSON. A value that
  .NET cannot hold fails the step, as does an array with a null read by Npgsql without `ArrayNullabilityMode`. Cast it to
  text in the query.
- CSV has a header row. Text and column names that a spreadsheet could run as a formula get an apostrophe in front. A
  null and an empty text are both an empty field.
- JSON lines needs different column names. A null is `null`, and JSON text of the database stays a string.

The command has run when the file is complete, so a statement that changes data keeps its effect also when the step
fails. A second run without `overwrite` fails on the file of the first.

## 6. Parameters and numbers

A parameter or row value that comes from the input of a step is bound like this:

| Input | Bound as |
|---|---|
| A whole number that fits a 64-bit integer, such as `42` | `long` |
| A fraction, a number with an exponent or a larger whole number, such as `12.50` | `decimal` |
| A number past the range of `decimal`, or one it would cut, such as `1e300` or `1e-30` | `double` |

A list takes one type for all its numbers. A .NET value that a caller in the same process puts into the dictionary keeps
its type.

A date or a UUID in a workflow input reaches the database as text. Where the database does not convert it, cast it in
the SQL (`@Id::uuid` on PostgreSQL) or set its type in `ConfigureDbParameter`.

On PostgreSQL a `decimal` is `numeric`. It keeps every digit in a `numeric` column and compares with `double precision`
and `real` columns. A query that returns a parameter returns `numeric`, and arithmetic with it is `numeric`. A list is
`numeric[]`, which needs a cast where the other side is a `double precision[]`, as in `values @> @xs::float8[]`.

On SQLite see the warning at the top of this page.

## 7. Limits

| Limit | Value | When it is passed |
|---|---|---|
| `MaxRows` | 10,000 | `Query` fails. It returns no part of the result, and the command has run |
| `MaxBulkRows` | 100,000 | `BulkInsert` fails before it connects |
| `MaxExportBytes` | 1 GiB | `Export` fails and leaves no file |
| Exported value and row | 1,048,576 and 4,194,304 characters | `Export` fails |

`Transaction` has no limit on the number of statements.

## 8. Failures and history

A refused request or a failed operation fails the step with a `StepFailureException`. A canceled step ends with
`OperationCanceledException`. The steps do not retry on their own, and a workflow retry also repeats refusals. Use the
`ShouldRetry` predicate of the [retry policy](authoring-guide-retries-entities-and-registration.md) when that matters.

| Failure | What the message holds |
|---|---|
| The connection cannot be opened | Error type and SQL state |
| `Query`, `NonQuery`, `Scalar`, `Transaction` | The message of the database, which can quote values |
| `BulkInsert` | The row or rows, error type and SQL state |
| `Export` | Error type and SQL state, or the row and column of a value |

The message goes into the workflow history and the log. Where it holds only the type and SQL state, the text of the
provider is left out because it can quote the connection string or row values.

The history also keeps the input of each step (command text, parameter values, bulk rows) and its result (query rows,
scalar values). None of these may hold a secret. An export keeps the path, the counts and the digest, not the rows.
