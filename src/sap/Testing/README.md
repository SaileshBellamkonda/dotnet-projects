# GoldBull.Sap.GuiScripting.Testing

Unit tests for code that uses `GoldBull.Sap.GuiScripting`, without SAP GUI and without an SAP system.

`SapGuiMock` is an in-memory SAP GUI. You declare the screens your code meets, say what its actions do (`Setup`), run it,
and check what it did (`Verify`). The connector, sessions and components are those of the real library, so logon results,
popups, table paging and exceptions behave as they do in production.

## Install

```bash
dotnet add package GoldBull.Sap.GuiScripting.Testing
```

Use the same version as `GoldBull.Sap.GuiScripting`. The package needs no particular test framework.

## Usage

```csharp
using SapGuiMock sap = new();
SapGuiMockScreen display = sap.Transaction("MM03");
SapGuiMockElement material = display.TextField("usr/ctxtRMMG1-MATNR", label: "Material");
display.Setup(SapGuiMockAction.Key(SapGuiVKey.Enter)).ReportsStatus(SapGuiMessageType.Success, "Material found");

MaterialLookup lookup = new(sap.OpenSession()); // your code, written against ISapGuiSession
lookup.Show("4711");

Assert.Equal("4711", material.Text);
sap.Verify(SapGuiMockAction.Transaction("MM03"), SapGuiMockTimes.Once);
```

For code that receives the connector and dispatcher from dependency injection:

```csharp
services.AddSapGuiScripting();
services.AddSapGuiMock(sap);
```

## Screens and controls

A screen belongs to a transaction (`sap.Transaction("VA01")`), is reached by an action (`sap.Screen("items")`), or is a
popup (`sap.Popup("Delete", "Really delete?")`). `sap.Home` is SAP Easy Access. Control IDs may be written with or without
the window (`wnd[0]/usr/txtX` or `usr/txtX`); the containers they name are created with them.

| Control | Method |
|---|---|
| Text and password fields, check boxes, radio buttons, buttons, labels | `TextField`, `PasswordField`, `CheckBox`, `RadioButton`, `Button`, `Label` |
| Combo box, tabs, menus, toolbar, text editor | `ComboBox`, `Tab`, `Menu`, `Toolbar`, `TextEditor` |
| ALV grid, table control, tree | `Grid`, `Table`, `Tree` |
| Anything else | `Add(id, SapGuiComponentType, text)` |

Read a control after the run to see what your code wrote into it. A screen is one object: sessions that show it share
its values.

## Set-ups and verification

```csharp
screen.Setup(SapGuiMockAction.Press("tbar[1]/btn[8]")).Shows(results);
sap.Setup(SapGuiMockAction.Transaction("SU01")).ReportsSystemMessage("You are not authorized to use transaction SU01");
sap.Verify(SapGuiMockAction.Input("usr/txtVBAK-VBELN", "4711"));
```

A set-up can show a screen or popup, report a status message or a system message, close a popup, run a callback or throw.
A set-up of the active screen wins over one of the mock, and of two matching set-ups the later one applies.

Without a set-up, an action only does what SAP GUI does by itself: a popup closes on a button, Enter or F12; a transaction
opens its screen or reports that it does not exist; `/n` returns to SAP Easy Access. With
`new SapGuiMock(SapGuiMockBehavior.Strict)` any other round-trip without a set-up throws.

`sap.Actions` lists everything that happened. Passwords are left out of its text.

## Logon outcomes

`ISapGuiApplication.Logon` works against the mock. Without users, any filled logon screen succeeds. With users, the state
of the user decides the result:

| Set up | `SapGuiLogonStatus` |
|---|---|
| `sap.AddUser(name, password)` | `LoggedOn` |
| wrong user or password | `InvalidLogon` |
| `IsLocked` | `UserLocked` |
| `sap.Client` differs from the request | `InvalidClient` |
| empty client, user or password | `MissingInput` |
| `MustChangePassword`, no new password in the request | `PasswordChangeNeeded` |
| `RejectsNewPasswords`, new password in the request | `NewPasswordRejected` |
| `HasChangedPasswordToday`, new password in the request | `LoggedOnPasswordNotChanged` |
| `IsLoggedOnElsewhere` | follows `SapGuiLogonRequest.MultipleLogon` |

`sap.ConnectionError` makes opening a connection fail.

## Value help, context menus and single sign-on

```csharp
// F4 on the field opens a hit list; choosing a row writes its first column into the field.
screen.TextField("usr/ctxtPRINTER").ValueHelp("NAME", "TEXT").AddRow("LP01", "Printer 1");

// Selecting an entry records SapGuiMockAction.Select(controlId, functionCode).
screen.TextField("usr/ctxtMATNR").AddContextMenuItem("OPT", "Options");

// New connections are signed on without a logon screen.
sap.SingleSignOnUser = "JSMITH";
```

`AddSapGuiMock` also serves `ISapGuiAsyncConnector`, when the application registers it with `AddSapGuiScripting`.

## Failure capture

With failure capture enabled, exceptions of the library carry a screen capture as they do in production, and the
failures of the mock itself (`Verify` and strict behaviour) list the open screens in their message:

```csharp
using SapGuiMock sap = new(configure: options => options.FailureCapture.Enabled = true);
```

## Releases and timeouts

The mock reports SAP GUI 8.00. Set `sap.Version` to test the behaviour on another release. Waits time out after one
second; change that, or any other option of the library, through the constructor. Options that your application registers
do not reach the mock.

## Limits

The mock behaves as the library expects SAP GUI to behave; it does not know your SAP system. Screen IDs, message texts
and key assignments are what the test declares, so keep a few integration tests against real SAP GUI.
