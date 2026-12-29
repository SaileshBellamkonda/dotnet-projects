# GoldBull.Utils

Small things many applications need: pulling valid email addresses out of free text, showing times in a chosen time
zone, with a short zone name, through an injectable converter, handling files whose path or size comes from input,
signing webhooks, marking items created for an idempotency key, checking a destination against an allow list, reading and
writing CSV within limits and running a program within limits.

## Install

```bash
dotnet add package GoldBull.Utils
```

## Usage

```csharp
using GoldBull.Utils;
using Microsoft.Extensions.DependencyInjection;

IEnumerable<string> addresses = MailUtils.ExtractValidEmailAddresses("Ask Ann <ann@example.com> or bob@example.com.");

services.AddDateTimeConverters();

// later, from the service provider
IDateTimeConverter converter = provider.GetRequiredKeyedService<IDateTimeConverter>("India Standard Time");
string text = converter.Format(DateTimeOffset.UtcNow);   // ends in "IST"
```

`AddDateTimeConverters` registers one keyed `IDateTimeConverter` for each time zone of the machine, and an unkeyed one
for UTC. `Convert` changes a `DateTime` or `DateTimeOffset` to the zone; `Format` converts and adds the zone name. Both
overloads of `Format` take an optional format string, which is applied with the invariant culture.

`MailUtils.GetEmailAddressRegularExpression()` returns the expression that the extraction uses.

## Files

`GoldBull.Utils.Files` holds three types for code that takes a path or content from a caller:

- `ConfinedPathResolver` turns a path into its canonical form and refuses it unless it lies below a configured root, also
  after every link on the way is followed. Read-only roots admit a read and refuse a write. With no root, every path is
  refused. To delete a link and not its target, pass the write intent and `followLastSegment: false`. A refusal is a
  `ConfinedPathException` with a reason. `IsRoot` says whether a resolved path is a root itself, beside which nothing
  may be created.
- `CappedStream` lets at most a given number of bytes be read from or written to another stream, and throws an
  `IOException` past that.
- `AtomicFileWriter` writes to a temporary file and moves it into place, so a failed write leaves the old file as it was.
  On Unix only the owner can read or write the temporary file. The finished file gets the permissions of a new file,
  unless you pass a function that chooses them.

```csharp
using GoldBull.Utils.Files;

ConfinedPathResolver resolver = new(allowedRoots: ["/var/app/out"], readOnlyRoots: ["/var/app/out/templates"]);
string path = resolver.Resolve(requestedPath, ConfinedPathIntent.Write);

await AtomicFileWriter.WriteAsync(
    path,
    overwrite: false,
    async (file, token) =>
    {
        await using CappedStream capped = new(file, limit: 1_048_576, leaveOpen: true);
        await source.CopyToAsync(capped, token);
    },
    cancellationToken);
```

A path check is not a sandbox: a link that another process creates between the check and the use gets past it.

## Webhook signatures

`GoldBull.Utils.Webhooks.StandardWebhookSignature` signs and verifies messages with the symmetric `v1` signature of the
Standard Webhooks specification. `Verify` takes the `webhook-id`, `webhook-timestamp` and `webhook-signature` headers and
the raw body. It does not look at the age of the message, so compare the timestamp with your clock as well.

## Idempotency markers

`GoldBull.Utils.Markers.IdempotencyMarker.For` turns an idempotency key into a short marker that fits in an HTML comment,
a tag or a label. Store it with an item you create, and look for it before you create the item again. The same key always
gives the same marker. The marker is not a secret, so check who created an item before you trust its marker.

## Taking secrets out of text

`GoldBull.Utils.SecretScrubber` replaces known secrets with `[redacted]` in text that a program or a service wrote. Each
secret is looked for as given, trimmed, with LF and with CRLF line ends, as a JSON text writes it, and line by line for
lines from a minimum length, eight characters unless you say otherwise. An encoded or cut copy is not found.

```csharp
string clean = new SecretScrubber([apiToken]).Apply(output);
```

## Destination allow lists

`GoldBull.Utils.Destinations.DestinationAllowList` says whether a queue, topic, bucket or other named destination is
allowed. An entry allows exactly that name, or every name that starts with the text before it when it ends in `*`, so the
entry `*` allows everything. There is no other wildcard. Names are compared character by character, so case matters, and
an empty list allows nothing.

```csharp
using GoldBull.Utils.Destinations;

DestinationAllowList allowed = new(["invoices", "orders-*"]);

bool send = allowed.IsAllowed("orders-eu");   // true
```

## CSV

`GoldBull.Utils.Csv` holds `CsvReader` and `CsvWriter`, which work row by row on a `TextReader` and a `TextWriter` as
RFC 4180 describes the format. Both take limits on the length of a field, the fields and length of a row, the number of
rows and the length of the whole content, counted in characters, and throw a `CsvException` with a reason before passing
one.

- The reader also accepts a lone LF or CR as a line break, refuses a quotation mark inside an unquoted field, and can trim
  spaces and tabs around a field. With `HasHeader` (the default), `ReadHeaderAsync` gives the column names and
  `ReadRowAsync` only the rows after them.
- The writer ends every row with CRLF and writes nothing of a row it refuses. With `EscapeFormulas` (the default), a field
  that starts with `=`, `+`, `-`, `@`, one of their full-width forms, a tab or a line break gets an apostrophe in front,
  so a spreadsheet does not run it, and a field that holds a comma, a semicolon or a tab is quoted whatever the
  delimiter. Name the columns that hold numbers you formatted yourself as `verbatimColumns`, or `-5` is escaped too.

```csharp
using GoldBull.Utils.Csv;

CsvReader reader = new(source, new CsvReaderOptions { Delimiter = ';', MaxRowCount = 10_000 });
CsvWriter writer = new(target);

while (await reader.ReadRowAsync(cancellationToken) is { } row)
{
    await writer.WriteRowAsync([.. row], cancellationToken);
}
```

## Running programs

`GoldBull.Utils.Processes.ProcessRunner` starts one program without a shell and waits for it:

- The program is named by a full path, and batch files (`.bat`, `.cmd`) are refused. Arguments are passed one by one, so
  nothing in them is read as a command.
- The program gets the environment of the request and no other variable.
- Each output is kept up to `MaxOutputLength` characters. The standard output can go to a stream instead, up to
  `MaxStandardOutputBytes`. `Truncated` in the result says that something is missing.
- A timeout sets `TimedOut` in the result, a cancellation throws. Both end the program and its children. When the system
  refuses to kill the program, as one that changed to another user, the run throws `ProcessNotEndedException` instead and
  the program may still run.
- With `StopGracePeriod`, the program is first asked to stop (`SIGINT` on Unix, Ctrl+Break on Windows) and killed only
  when the period ends. `Stop` in the result says which of the two it was. Children that a stopped program leaves behind
  are killed on Linux only.
- A process that stays behind and keeps an output pipe open only marks the result as `Truncated`. On Windows it also
  keeps the pipe and one thread-pool thread of your process in use until it closes the pipe.

```csharp
using GoldBull.Utils.Processes;

ProcessRunResult result = await ProcessRunner.RunAsync(
    new ProcessRunRequest
    {
        FileName = "/usr/bin/git",
        Arguments = ["log", "-1", "--format=%H"],
        WorkingDirectory = repository,
        Timeout = TimeSpan.FromSeconds(30),
    },
    cancellationToken);
```

The exit code is not judged, and there is no list of permitted programs: both are up to the caller.

## What you also need

Nothing beyond this package.
