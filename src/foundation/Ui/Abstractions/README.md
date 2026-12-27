# GoldBull.Ui.Abstractions

The contracts between a Blazor UI module and the shell that hosts it: what a module contributes (pages, navigation,
commands, header items), how a signed-in user's API calls get their credential, how permissions and preferences are
asked for. It uses base class library types only, so a module can depend on it whichever shell renders it, on the
server or in the browser.

## Install

```bash
dotnet add package GoldBull.Ui.Abstractions
```

## Usage

A module describes itself:

```csharp
using GoldBull.Ui;

UiModule module = new("contoso", typeof(Program).Assembly)
{
    NavGroups = [new("contoso", "Contoso")],
    NavItems = [new("Reports", "reports") { GroupId = "contoso", RequiredPermission = "reports.read" }],
};
```

The host registers it with `AddUiModule(module)` from `GoldBull.Ui`.

## What is there

- `UiModule`, `UiNavGroup`, `UiNavItem`, `UiCommand`, `UiHeaderItem`: what a module adds to a shell.
- `UiDownstreamApi`, `IApiCredentialProvider`: an API the application calls and the credential for it.
- `IUiPermissionProvider`: which entries a user may see. It hides links only; pages and APIs must check permissions
  themselves.
- `IUiPreferenceStore`, `UiPreferenceKey<T>`, `IUiRequestPreferences`: per-user preferences.
- `IUiPreferencePersistence`: what a store may also tell, namely whether a value was kept.
- `IUiSignInActions`, `IUiNavLinkResolver`, `IUiDocumentIcon`, `LocalReturnUrl`.

## What you also need

`GoldBull.Ui` for the components and registrations, and a shell: `GoldBull.Ui.Shell` or your own.

## Documentation

[UI shell guide](https://saileshbellamkonda.github.io/dotnet-projects/ui/shell.html)
