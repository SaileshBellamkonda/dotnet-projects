# GoldBull.NetTiller.Profiles

Typed, read-only data about a platform that automation built on NetTiller needs. Today there is one profile, the
port-state profile: the commands and patterns that show whether an interface is up and that shut it down or bring it
back.

## Install

```shell
dotnet add package GoldBull.NetTiller.Profiles
```

## Usage

The vendor driver packages attach the profiles. Read one from the driver registry of your container:

```csharp
DeviceDriverRegistry registry = serviceProvider.GetRequiredService<DeviceDriverRegistry>();
ResolvedPortStateProfile? port = registry.GetPortStateProfile("cisco_ios");

if (port is not null)
{
    // "{interface}" (PortStateProfile.INTERFACE_PLACEHOLDER) marks where the interface name goes.
    string statusCommand = port.Profile.StatusCommand;
    bool needsCommit = port.CommitAfter;
}
```

`GetPortStateProfile` returns `null` for a platform without a profile. To give a platform of your own a profile, or to
change one, call `AddPortStateProfile` or `UpdatePortStateProfile` inside `ConfigureDrivers`:

```csharp
builder.Services
    .AddNetTiller("NetTiller")
    .ConfigureDrivers(drivers => drivers
        .AddCiscoIosDriver()
        .UpdatePortStateProfile("cisco_ios", myProfile));   // a PortStateProfile you built
```

## You also need

- `GoldBull.NetTiller.Core` (installed as a dependency).
- Driver packages (`GoldBull.NetTiller.Drivers.<Vendor>`) for the built-in profiles.

## Documentation

[Projects and packages guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/02-projects-and-packages.md)
