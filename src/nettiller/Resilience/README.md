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

## You also need

- `GoldBull.NetTiller.Core` (installed as a dependency).
- A protocol package and a driver package to connect to devices.

## Documentation

[Governance packages guide](https://github.com/SaileshBellamkonda/dotnet-projects/blob/main/docs/guide/nettiller/04d-governance-packages.md)
