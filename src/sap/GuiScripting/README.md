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

## Popups and errors

- Every failure is a `SapGuiException` or a type derived from it.
- `session.GetPopup()` gives the open popup. `Cancel()` presses F12, or the dialog's Cancel or No button where F12 is
  not allowed.
- When SAP refuses a transaction or command with a message popup, `StartTransaction` and `SendCommand` raise
  `SapGuiPopupException` and leave the popup open.
- Set `ConnectTimeout` to wait for an SAP Logon that is still starting:
  `services.AddSapGuiScripting(options => options.ConnectTimeout = TimeSpan.FromSeconds(30));`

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
