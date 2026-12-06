# GoldBull.Sap.GuiScripting

Automates SAP GUI for Windows from .NET through its scripting interface, behind ordinary .NET interfaces. It attaches
to the running SAP Logon, checks the SAP GUI release, waits for server round-trips, and gives typed access to
transactions, fields, grids, tables, popups and the status bar.

SAP software is not included. You need SAP GUI for Windows, obtained from SAP, installed on the machine.

## Install

```bash
dotnet add package GoldBull.Sap.GuiScripting
```

## Usage

```csharp
using GoldBull.Sap.GuiScripting;
using GoldBull.Sap.GuiScripting.Components;
using Microsoft.Extensions.DependencyInjection;

services.AddSapGuiScripting();

// ISapGuiStaDispatcher and ISapGuiConnector come from dependency injection.
await dispatcher.InvokeAsync(() =>
{
    using ISapGuiApplication application = connector.Connect();
    using ISapGuiSession? session = application.ActiveSession;
    if (session is null)
    {
        return;
    }

    session.StartTransaction("VA03");
    session.FindById<ISapGuiTextField>("wnd[0]/usr/ctxtVBAK-VBELN").Text = orderNumber;
    session.PressEnter();
    session.ThrowIfStatusError();
});
```

SAP GUI objects belong to the thread that obtained them. The dispatcher runs your code on its own STA thread; do not
return SAP GUI objects out of the delegate.

## Requirements

- A project that targets `net10.0-windows`. The package cannot be trimmed or compiled ahead of time.
- SAP Logon running in the same interactive Windows session as your process. It does not work from a Windows service.
- Scripting enabled on the SAP server (`sapgui/user_scripting`) and in SAP GUI.
- SAP GUI release 8.0 to 8.10 by default. Set `SapGuiScriptingOptions.SupportedVersions` to accept another range, at
  your own risk.

`GoldBull.WinNative` is installed with this package.
