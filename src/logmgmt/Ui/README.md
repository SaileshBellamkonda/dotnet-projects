# GoldBull.LogMgmt.Ui

The LogMgmt log search and legal hold screens for Blazor, as a UI module any shell can host: filters, a virtualized result list and a
detail view with the entries of a trace. It runs on the server and in the browser.

## Install

```bash
dotnet add package GoldBull.LogMgmt.Ui
```

## Registration

```csharp
builder.Services.AddLogMgmtUi(builder.Configuration);
```

`LogMgmtApi:BaseAddress` is the address of the log API; `LogMgmtApi:Scopes` and `LogMgmtApi:Resource` are what a token
for it has to carry. A host built with `AddUiShell` and `AddUiShellServer` has everything else the screen needs.

## Documentation

[The search screen](https://saileshbellamkonda.github.io/dotnet-projects/logmgmt/search-screen.html).
