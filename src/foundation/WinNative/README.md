# GoldBull.WinNative

Ready-made P/Invoke declarations for a few Windows APIs that .NET does not expose, so that you do not have to write and
check the signatures yourself. They use source-generated `LibraryImport`.

## Install

```bash
dotnet add package GoldBull.WinNative
```

## Usage

```csharp
using System.Diagnostics;
using GoldBull.WinNative;

// Ask Windows to trim the working set of the current process.
bool trimmed = NativeMethods.EmptyWorkingSet(Process.GetCurrentProcess().Handle);
```

## What is declared

All functions are on the static class `NativeMethods`.

| DLL | Functions |
|---|---|
| `advapi32` | `OpenProcessToken`, `LookupPrivilegeValueW`, `LookupPrivilegeNameW`, `AdjustTokenPrivileges` |
| `ntdll` | `NtSetSystemInformation` |
| `ole32` | `GetRunningObjectTable`, `CreateBindCtx` |
| `psapi` | `EmptyWorkingSet` |

The supporting types are `NtStatus`, `PrivilegeAttributes`, `TokenAccessRights`, `SystemInformationClass` and
`SystemMemoryListCommand` (namespace `GoldBull.WinNative.Enums`) and `Luid` and `LuidAndAttributes` (namespace
`GoldBull.WinNative.Structs`).

## What you also need

Windows, and a project that targets `net10.0-windows`. Several of these calls need administrator rights or a specific
privilege.
