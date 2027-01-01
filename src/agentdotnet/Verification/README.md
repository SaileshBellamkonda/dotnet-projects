# GoldBull.AgentDotNet.Verification

Systematic concurrency testing with Coyote. Reference it from test projects only.

```csharp
ConcurrencyTestResult result = await ConcurrencyTest.RunAsync(async () =>
{
	Counter counter = new();
	await Task.WhenAll(counter.IncrementAsync(), counter.IncrementAsync());
	Assert.Equal(2, counter.Value);
});

Assert.Equal(ConcurrencyVerdict.Passed, result.Verdict);
```

- The assembly that holds the scenario and the assemblies it tests must be rewritten by Coyote after each build
  (`coyote rewrite`, tool package `Microsoft.Coyote.CLI`). Concurrency inside an assembly that is not rewritten is not
  explored.
- `Passed` means that the schedules that were run showed no bug. It is not a proof. `Incomplete` is not a pass.
- A failure gives a trace file; `ConcurrencyTestOptions.ReplayTracePath` or `AGENTDOTNET_REPLAY_TRACE` replays it.
- `AGENTDOTNET_REPORT_DIR` names a folder that receives one JSON report for each run.
- Coyote telemetry is turned off for these runs. Running the `coyote` tool yourself needs
  `COYOTE_CLI_TELEMETRY_OPTOUT=1`.
