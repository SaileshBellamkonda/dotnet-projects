# GoldBull.NetTiller.Governance.DenyLists

Refuses dangerous commands, such as a reboot or an erase, before they reach a device. It has a list for each platform
it knows, and you can replace a list or add one for your own platform.

## Install

```shell
dotnet add package GoldBull.NetTiller.Governance.DenyLists
```

## Usage

The lists are data of a platform, so the verbs are inside `ConfigureDrivers`:

```csharp
builder.Services
    .AddNetTiller("NetTiller")
    .ConfigureDrivers(static drivers => drivers
        .AddCiscoIosDriver()
        .AddDangerousCommandLists()
        .UpdateDangerousCommandLists("cisco_ios", new DangerousCommandList { Commands = ["reload", "write erase"] }));
```

- `UpdateDangerousCommandLists` replaces the list of a platform.
- `AddDangerousCommandLists()` covers the platforms that have a driver, so add the drivers first.
- `AddDangerousCommandLists(deviceType, list)` adds a list for a platform that has none. `generic` and `frr` ship none.
- `RemoveDangerousCommandLists(deviceType)` removes the list of a platform.

A line is refused when it starts with a listed command, ignoring case. Abbreviations and commands chained after a
separator are not recognized: a list prevents slips, it does not stop a determined user. Many of the shipped lists are
marked `Unverified`; read a list before you rely on it.

A typed operation of an endpoint protocol has a name instead of a command line. It is refused when the name matches a
pattern of `DangerousOperations` in the descriptor of its protocol: `*` stands for characters inside one dot-separated
segment, and a trailing `.*` for the rest of the name. The protocol package declares the patterns; this package ships
none.

## You also need

- `GoldBull.NetTiller.Core` (installed as a dependency).
- The driver packages of your platforms.

## Documentation

[Governance packages guide](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/04h-governance-packages.html)
