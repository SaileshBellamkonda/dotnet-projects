# GoldBull.Ui

A Blazor component kit and the plumbing a UI module needs in any shell: page headers, record tables, filters, JSON
viewing and editing, forms from a JSON schema, a Gantt timeline, confirmation dialogs, module registration, per-user API
clients and cached permissions. It sets no theme, colour or font, so it takes the look of the host. The components are
built on [Lumeo](https://github.com/Brain2k-0005/Lumeo).

## Install

```bash
dotnet add package GoldBull.Ui
```

## Usage

Register your module and your API clients:

```csharp
using GoldBull.Ui;

builder.Services.AddUiModule(new UiModule("contoso", typeof(Program).Assembly)
{
    NavItems = [new("Reports", "reports")],
});

builder.Services.AddUiApiClient<ReportsClient>(
    new UiDownstreamApi("reports") { ServerBaseAddress = new Uri("https://reports.contoso.example") },
    (client, _) => new ReportsClient(client));   // ReportsClient is your own class
```

Use the components in a page:

```razor
@page "/reports"
@using GoldBull.Ui.Components

<PageHeader Title="Reports" />
```

`CachedUiPermissionProvider` is a base class for loading a user's permissions once. `VerifyUiHost` stops a host at
start when a service the UI needs is missing.

## What you also need

- A host with authentication. The easiest is `GoldBull.Ui.Shell` with `GoldBull.Ui.Shell.Server`; a layout of your own
  must also render Lumeo's `OverlayProvider` and `ToastProvider` and link the style sheets of Lumeo and this package.
- `GoldBull.Ui.Abstractions`, `GoldBull.Http` and Lumeo are installed with this package.

## Documentation

- [UI shell guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/ui/shell.md): the
  component kit, preferences and custom hosts
- [Design tokens](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/ui/design-tokens.md)
