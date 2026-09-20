# GoldBull.NetTiller.Leasing.InMemory

A lease store that keeps device session leases in the memory of the process. It behaves like a shared store, with
time-to-live and fencing tokens, so you can use it to test code that must cope with a lost lease. It limits the
sessions of one process only; it does not coordinate several instances of an application.

## Install

```shell
dotnet add package GoldBull.NetTiller.Leasing.InMemory
```

## Usage

```csharp
builder.Services
    .AddNetTiller("NetTiller")
    .UseInMemoryLeaseStore();
```

The number of concurrent sessions per device is `NetTillerOptions.MaxConcurrentSessionsPerDevice` (default 1). The
store is used by every credential domain of the container.

To coordinate several processes, implement `IDeviceLeaseStore` over a shared database or cache and register it with
`UseLeaseStore<T>()`.

## You also need

- `GoldBull.NetTiller.Core` (installed as a dependency).
- A protocol package and a driver package to open sessions.

## Documentation

[Sessions and governance guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/04c-sessions-and-governance.md)
