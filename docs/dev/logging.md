# Logging — contributor notes

## 2. Quick start

1. Opt the project in with `UseLogging` (the `UseOptions` pattern; a family can set it once in its
   `Directory.Build.props`):

   ```xml
   <PropertyGroup>
   	<UseLogging>true</UseLogging>
   </PropertyGroup>
   ```

   This references `Logging.Abstractions`, whose `build/Project.props` brings `Microsoft.Extensions.Logging`, the `ILogger` alias
   and `GoldBull.Logging` into the project, and hands every `.resx` file of the project to the generator. The files stay embedded
   resources as well; the generator only reads them at build time ([§5](../guide/logging.md#5-translations-and-neutral-messages)).

2. Declare a `partial` method; the generator writes its body:

   ```csharp
   internal static partial class EngineLog
   {
   	[LocalizedLoggerMessage(1001, LogLevel.Warning, "Pump '{Name}' failed after {Elapsed:N1} ms.", EventName = "PumpFetchFailed")]
   	public static partial void PumpFetchFailed(ILogger? logger, string name, double elapsed, Exception exception);
   }
   ```

3. Add a translation (optional) in a `.resx` file whose name ends in the culture (`Messages.de.resx`, any name, anywhere in the
   project):

   ```xml
   <data name="EngineLog.PumpFetchFailed" xml:space="preserve">
   	<value>Pumpe „{Name}" ist nach {Elapsed:N1} ms fehlgeschlagen.</value>
   </data>
   ```

4. Call it: `EngineLog.PumpFetchFailed(logger, "inbox", 12.5, exception);`

## 16. Where log methods live

A logging function (a `[LoggerMessage]` / `[LocalizedLoggerMessage]` method, a scope helper such as `DispatchScope`) lives in one
of two places, never in a file of its own:

- **The class that uses it**, when one class is its only caller (a `partial` class next to the code that logs).
- **`LogExtensions.cs` / `LogExtensions.*.cs`** of the library, when several types share it. The class is `LogExtensions`, in the
  library's own namespace: `GoldBull.Workflow.Store` for `Workflow.Store.PostgreSQL`, `GoldBull.LogMgmt` for `LogMgmt.PostgreSQL`,
  `GoldBull.OpsRotaPlus.Notifications` for each notification vendor, `GoldBull.Workflow.Engine` (internal) for the engine's
  scopes. The shared helpers every project may call (`LogException`, `AuditScope`) are `GoldBull.Logging.LogExtensions` in
  `Logging.Abstractions`.

A library's `LogExtensions` never reuses a namespace another library owns (the old copies all sat in `GoldBull.Telemetry`).

## Secrets in the SSH libraries

The credential-logging rule (`test/architecture/CredentialLoggingRules.Ssh.cs`) reads every file under `src/ssh/`:

- A library writes only through generated log methods, never through `ILogger` calls or scopes.
- A log method takes no parameter named after a secret (password, passphrase, prompt answer, key, channel data), no
  raw data and no exception. A failure is logged as the name of its type.
- A parameter that names a person carries a data classification, and the method takes the `IRedactorProvider` that
  redacts it.
- The message of an exception goes into no log call, span tag, span status or span event.

The event ids of these libraries are blocks of a hundred; [event id ranges](../guide/logging.md#13-event-id-ranges)
records them.
