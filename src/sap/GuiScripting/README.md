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

## Log on, run commands, log off

Call this inside the dispatcher delegate, with the application from `connector.Connect()`.

```csharp
SapGuiLogonRequest request = new() { Client = "100", User = user, Password = password, Language = "EN" };

// Through an SAP Logon entry, or with application.LogonByConnectionString("/H/sap.example.com/S/3200", request).
using ISapGuiSession session = application.Logon("PRD", request).EnsureLoggedOn();

session.StartTransaction("SE16");
if (session.CanExecute(SapGuiCommand.NextPage))
{
    session.Execute(SapGuiCommand.NextPage);
}

session.Logoff();
```

- `OpenConnectionByConnectionString` connects to a server that has no SAP Logon entry. It adds no entry.
- `Execute` runs Save, Back, Exit, Cancel, Print, Find, Find Next and the four paging commands, where the screen
  allows them.
- `Logoff` closes the connection and `Close` closes one session. Neither asks for confirmation, so unsaved data is
  lost.

## Logon results and password change

A logon that SAP refuses is a `SapGuiLogonResult`, not an exception, so you can decide what to do:

```csharp
SapGuiLogonResult result = application.Logon("PRD", request);
switch (result.Status)
{
    case SapGuiLogonStatus.LoggedOn:
        break;
    case SapGuiLogonStatus.PasswordChangeNeeded:
        // Log on again with request.NewPassword set.
        break;
    case SapGuiLogonStatus.AlreadyLoggedOn:
        // Log on again with MultipleLogon = SapGuiMultipleLogonAction.EndOtherLogons.
        break;
    default:
        // InvalidLogon, UserLocked, InvalidClient, MissingInput, ... with SAP's text in result.Message.
        break;
}
```

- Set `NewPassword` to change the password during the logon, whether SAP asks for it or not. Check
  `result.PasswordChanged` before you store the new password. `NewPasswordRejected` means that it breaks a password
  rule, and `LoggedOnPasswordNotChanged` that SAP offered no change, for example because a password can be changed
  only once a day.
- Do not repeat a logon that returned `InvalidLogon`: SAP locks a user after a few wrong passwords.
- `MultipleLogon` decides what happens when the user is already logged on. The default stops the new logon;
  `EndOtherLogons` ends the other logons and loses their unsaved data. A system may not offer
  `ContinueWithoutEnding`.

## Several windows

- Each `Logon` call opens its own connection, so windows can be logged on to different systems, clients or users at
  the same time.
- A second logon of the same user needs a system that allows it.
- `session.CreateSession()` opens another window of the same logon.
- All windows are driven from the dispatcher's one thread, so their actions run one after the other.

## Find and read controls

```csharp
// By the label next to the field, in the logon language.
session.FindByLabel<ISapGuiTextField>("Material").Text = "100-100";

// Every control of a type below the main window, or only those with a name.
ISapGuiGridView grid = session.FindAll<ISapGuiGridView>()[0];
IReadOnlyList<ISapGuiTextField> clients = session.FindAll<ISapGuiTextField>("RSYST-MANDT");

IReadOnlyList<IReadOnlyList<string>> rows = session.FindById<ISapGuiTableControl>(tableId).ReadRows();
session.FindAll<ISapGuiTabStrip>()[0].SelectTab("Fields");
```

- Grid views have cell check boxes and buttons; trees have item actions and check boxes; `ISapGuiTextEdit` reads and
  writes long texts.
- A tab selection, like every server round-trip, makes the other components that you found stale: find them again. A
  table control is the exception and stays usable after `ReadRows` and `SelectRow`.

## Value help and context menus

```csharp
// F4: read the hit list and choose a row, which fills the field.
ISapGuiValueHelp help = session.FindById<ISapGuiTextField>(printerId).OpenValueHelp();
IReadOnlyList<IReadOnlyList<string>> hits = help.ReadRows();
help.SelectRow(0);

// A right click, on any control, a grid cell or a tree node.
session.FindById(materialId).ShowContextMenu().SelectItemByText("Multiple Selection");
session.FindAll<ISapGuiGridView>()[0].ShowCellContextMenu(0, "MATNR").SelectItem("&FILTER");
session.FindAll<ISapGuiTree>()[0].ShowNodeContextMenu(nodeKey).SelectItem(functionCode);
```

- `OpenValueHelp` confirms SAP's search restriction dialog. Pass `skipRestrictions: false` to fill its fields first,
  then press Enter and read the hits.
- Function codes are the same in every logon language; texts are not.
- Shift+F10 is `SapGuiVKey.ShiftF10`.

## Async code

`ISapGuiAsyncConnector` runs everything on the STA thread for you, so no dispatcher is needed:

```csharp
ISapGuiAsyncConnector connector = provider.GetRequiredService<ISapGuiAsyncConnector>();

SapGuiAsyncLogonResult result = await connector.LogonAsync("PRD", request, cancellationToken);
await using ISapGuiAsyncSession session = result.EnsureLoggedOn();

await session.StartTransactionAsync("MM03", cancellationToken);
string title = await session.RunAsync(sap => sap.ActiveWindow.Text, cancellationToken);
await session.LogoffAsync(cancellationToken);
```

- Components belong to the STA thread: use them inside `RunAsync`, and return data from it, never a component.
- `AttachAsync` takes a session that is already open.
- Disposing a session releases it without logging it off.

## Single sign-on

Where SAP Logon signs users on by itself (SNC or a logon ticket), use `LogonWithSingleSignOn(logonEntry)` or
`LogonWithSingleSignOnByConnectionString`. No credentials are sent. When SAP asks for them after all, the result is
`SingleSignOnNotPerformed` and the connection is closed.

## Popups and errors

- Every failure is a `SapGuiException` or a type derived from it.
- `session.GetPopup()` gives the open popup. `Cancel()` presses F12, or the dialog's Cancel or No button where F12 is
  not allowed.
- When SAP refuses a transaction or command with a message popup, `StartTransaction` and `SendCommand` raise
  `SapGuiPopupException` and leave the popup open.
- Set `ConnectTimeout` to wait for an SAP Logon that is still starting:
  `services.AddSapGuiScripting(options => options.ConnectTimeout = TimeSpan.FromSeconds(30));`

## Failure capture

Off by default. When it is on, a `SapGuiException` and a refused logon carry what the screen showed:

```csharp
services.AddSapGuiScripting(options =>
{
	options.FailureCapture.Enabled = true;
	options.FailureCapture.Directory = @"C:\logs\sap"; // optional: also writes a .png and a .json file
});

try
{
	session.FindById(materialId).Text = "100-100";
}
catch (SapGuiException ex) when (ex.ScreenCapture is { } capture)
{
	logger.LogError(ex, "SAP GUI failed: {Screen}", capture.ToString());
}
```

- A capture has the image of the active window, its controls, the status bar, the popup text and the session
  information. `session.CaptureScreen()` takes one at any time.
- `IncludeScreenshot`, `IncludeScreenDetails` and `IncludeFieldValues` narrow it.
- **Treat captures as confidential.** They show business data and the user name. Password fields are never read, but the
  image shows whatever the screen shows.

## Tracing

Connecting, logon, transactions, commands and new sessions are reported as spans in the caller's trace. They name the
system, client, transaction and logon status, never a user, a password or a field value.

```csharp
services.AddOpenTelemetry().WithTracing(tracing => tracing.AddSource(SapGuiDiagnostics.ActivitySourceName));
```

## Minimized windows

SAP GUI has no headless mode. To keep its windows out of the way, set `IconifyNewWindows`, or call `Iconify()` on a
window:

```csharp
services.AddSapGuiScripting(options => options.IconifyNewWindows = true);
```

SAP Logon and an interactive Windows session are still required. `HardCopy` restores a minimized window for the
capture.

## Unit testing

Code that uses this library can be tested without SAP GUI. `GoldBull.Sap.GuiScripting.Testing` provides an in-memory
SAP GUI: declare screens and logon outcomes, run your code against the real connector and sessions, and verify what it did.

## Requirements

- A project that targets `net10.0-windows`. The package cannot be trimmed or compiled ahead of time.
- SAP Logon running in the same interactive Windows session as your process. It does not work from a Windows service.
- Scripting enabled on the SAP server (`sapgui/user_scripting`) and in SAP GUI.
- SAP GUI release 7.40 to 8.10. `SapGuiScriptingOptions.SupportedVersions` can narrow this range but not widen it.
  `GetObjectTree` needs a newer release than 7.40.

`GoldBull.WinNative` is installed with this package.
