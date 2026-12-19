# GoldBull.NetTiller.Resilience

Protects devices and accounts when connections fail. It adds a connect retry policy with growing, randomized delays,
and three guards on new connections: a rate limit (token bucket), a circuit breaker for devices that keep failing, and
a lockout guard that stops attempts a device keeps refusing.

## Install

```shell
dotnet add package GoldBull.NetTiller.Resilience
```

## Usage

```csharp
builder.Services
    .AddNetTiller("NetTiller")
    .UseConnectRetryPolicy(static retry => retry.MaxAttempts = 3)       // the default of 1 does not retry
    .ConfigureGovernance(static governance => governance
        .AddTokenBucket()
        .UpdateTokenBucket(static options => options.Burst = 10)
        .AddCircuitBreaker()
        .AddLockoutGuard());
```

| Guard | Options type | Main settings |
|---|---|---|
| `AddTokenBucket` | `TokenBucketOptions` | `Burst`, `RefillInterval` |
| `AddCircuitBreaker` | `CircuitBreakerOptions` | `FailureThreshold`, `Cooldown` |
| `AddLockoutGuard` | `LockoutGuardOptions` | `MaxRefusals`, `Cooldown` |

Each guard has `Remove...` and `Update...` verbs. The state of the guards is held in the memory of the process.

| Guard | Counts by, for the command line | Counts by, for an endpoint protocol |
|---|---|---|
| Token bucket | credential domain, site and device | the same and the protocol |
| Circuit breaker | device | device and protocol |
| Lockout guard | device and credential | device and credential, shared with the command line |

A device takes one entry of the circuit breaker (`MaxTrackedDevices`) and of the token bucket (`MaxKeys`) for each
protocol. `TokenBucketProtocolOptions.PerProtocol` gives a protocol its own `Burst` and `RefillInterval` (experimental).

## You also need

- `GoldBull.NetTiller.Core` (installed as a dependency).
- A protocol package and a driver package to connect to devices.

## Documentation

[Governance packages guide](https://saileshbellamkonda.github.io/dotnet-projects/nettiller/04h-governance-packages.html)
