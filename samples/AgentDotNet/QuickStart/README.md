# AgentDotNet quick start sample

A small booking program that the AgentDotNet checks can work on:

- `PriceSplit.Split` declares that it has no effects, and a CsCheck property tests it,
- `SeatMap.TryReserveAsync` is used by bookings that run at the same time, and a Coyote test explores their schedules,
- `Program.cs` starts the bookings in a `TaskScope`.

```bash
dotnet run --project samples/AgentDotNet/QuickStart
dotnet test --project test/samples/AgentDotNet/QuickStart/AgentDotNet.QuickStart.Tests.csproj
```

## Switch in a fault

Set `AgentDotNetFault` in [`../Faults.props`](../Faults.props), or pass it to one command as
`-p:AgentDotNetFault=Race`.

| Value          | What fails                                               |
|----------------|----------------------------------------------------------|
| (empty)        | Nothing.                                                 |
| `CompileError` | The build, with a compiler error.                        |
| `Effect`       | The build reports `GBAG001`: the clock is not declared.  |
| `Race`         | The Coyote test reports a bug: more seats taken than free. |
| `Property`     | The CsCheck property fails and prints its seed.          |

Build again without the property afterwards, so that no faulty output stays behind.
