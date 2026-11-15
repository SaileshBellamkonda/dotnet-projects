// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using TestKitTime = GoldBull.NetTiller.Testing.ManualTimeProvider;

namespace GoldBull.NetTiller.Sample.Workflow.Steps;

/// <summary>
/// Tests of the facade of <c>NetTiller.Workflow.Steps</c> as a package outside NetTiller meets it, with a step whose body the test writes: the deadline, the failure reasons, the scrubbing, the bound on the output, the rollback token and the host's
/// policy on the override of a connection. The project has no <c>InternalsVisibleTo</c> grant, so each case here is reached through the public surface of the facade alone: that is the proof that the surface is enough to write a satellite.
/// </summary>
public sealed class FacadeSufficiencyTests
{
	private static readonly DeviceStepRunOptions _reads = new() { ChangesDevice = false };

	private static readonly DeviceStepRunOptions _writes = new() { ChangesDevice = true };

	// A host with the probe step registered through the facade, and the credential domain of the sample behind it.
	private static ServiceProvider Host(Func<DeviceStepContext, CancellationToken, Task<string>> behavior, Action<NetTillerOptions>? configure = null, TimeProvider? time = null, Action<ServiceCollection>? services = null)
	{
		ServiceCollection collection = SampleHost.Services(new LoopbackDevice(), key: null, configure, time);
		services?.Invoke(collection);
		_ = collection.AddWorkflowWorker(builder => builder.AddContributedSteps<IProbeSteps>("Probe", "Probe.Steps", null, context => new ProbeSteps(context, behavior)));
		return collection.BuildServiceProvider();
	}

	// A run completes on a continuation and not inside Advance, so a run that ended at the deadline is only seen to be complete once the scheduler has run its continuations: yield a bounded number of times, which takes no real time and stops as soon as the run completes.
	private static async Task<bool> CompletesWithinTheYieldsAsync(Task running)
	{
		for (int turn = 0; turn < 1_000 && !running.IsCompleted; turn++)
		{
			await Task.Yield();
		}

		return running.IsCompleted;
	}

	private static Task<string> Read(DeviceStepContext context, Func<CancellationToken, Task<string>> body, DeviceStepRunOptions options, CancellationToken token)
		=> context.Runner.RunAsync(ProbeSteps.NAME, context.Runner.ResolveTarget(null), body, options, token);

	#region Deadline

	/// <summary>
	/// Verifies that a body that honors its token is cut off at the deadline of the run, and that the failure is <c>Timeout</c> with the fixed text of the deadline.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task RunAsync_WhenTheBodyHonorsItsToken_EndsAsTimeoutAtTheDeadline()
	{
		// Arrange
		TestKitTime time = new();
		await using ServiceProvider provider = Host(
			(context, token) => Read(
				context,
				async inner =>
				{
					await Task.Delay(Timeout.Infinite, inner).ConfigureAwait(true);
					return "never";
				},
				new DeviceStepRunOptions { ChangesDevice = false, Timeout = TimeSpan.FromSeconds(30) },
				token),
			time: time);
		IProbeSteps probe = provider.GetRequiredService<IProbeSteps>();

		// Act
		Task<string> running = probe.RunAsync(TestContext.Current.CancellationToken);
		time.Advance(TimeSpan.FromSeconds(30));
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => running.WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:Timeout] The step exceeded its timeout of 00:00:30.", failure.Message);
	}

	/// <summary>
	/// Verifies that a body that ignores its token ends as <c>Timeout</c> too, once the deadline and the time that Core needs to close a connection have passed, and not before: a hung body cannot hold the step.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task RunAsync_WhenTheBodyIgnoresItsToken_EndsAsTimeoutAfterTheDeadlineAndTheCloseTimeout()
	{
		// Arrange
		TestKitTime time = new();
		TaskCompletionSource<string> never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		await using ServiceProvider provider = Host(
			(context, token) => Read(context, _ => never.Task, new DeviceStepRunOptions { ChangesDevice = false, Timeout = TimeSpan.FromSeconds(30) }, token),
			static options => options.SessionCloseTimeout = TimeSpan.FromSeconds(5),
			time);
		IProbeSteps probe = provider.GetRequiredService<IProbeSteps>();

		// Act
		Task<string> running = probe.RunAsync(TestContext.Current.CancellationToken);
		time.Advance(TimeSpan.FromSeconds(30));
		bool endedAtTheDeadline = await CompletesWithinTheYieldsAsync(running).ConfigureAwait(true);
		time.Advance(TimeSpan.FromSeconds(5));
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => running.WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.False(endedAtTheDeadline);
		Assert.Equal("[NT:Timeout] The step exceeded its timeout of 00:00:30.", failure.Message);
	}

	/// <summary>
	/// Verifies that a run that names no timeout is bound by the step timeout of the credential domain, which the host binds with the options API.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task RunAsync_WithNoTimeout_IsBoundByTheStepTimeoutOfTheDomain()
	{
		// Arrange
		TestKitTime time = new();
		await using ServiceProvider provider = Host(
			(context, token) => Read(
				context,
				async inner =>
				{
					await Task.Delay(Timeout.Infinite, inner).ConfigureAwait(true);
					return "never";
				},
				_reads,
				token),
			time: time,
			services: static collection => collection.AddOptions<NetTillerStepOptions>().Configure(static options => options.StepTimeout = TimeSpan.FromSeconds(12)));
		IProbeSteps probe = provider.GetRequiredService<IProbeSteps>();

		// Act
		Task<string> running = probe.RunAsync(TestContext.Current.CancellationToken);
		time.Advance(TimeSpan.FromSeconds(12));
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => running.WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:Timeout] The step exceeded its timeout of 00:00:12.", failure.Message);
	}

	#endregion

	#region Scrubbing

	/// <summary>
	/// Verifies that neither the password of the credential domain nor a secret that a contributor of the domain supplies is in the reason of the failure that the facade raises for an exception of the body, and that no inner exception is kept.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task RunAsync_WhenTheBodyThrows_RaisesAReasonWithoutTheConfiguredSecretAndTheContributedSecret()
	{
		// Arrange
		await using ServiceProvider provider = Host((context, token) => Read(
			context,
			static _ => throw new InvalidOperationException($"the device printed {SampleHost.PASSWORD} and {SampleHost.CONTRIBUTED_SECRET}"),
			_reads,
			token));
		IProbeSteps probe = provider.GetRequiredService<IProbeSteps>();

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => probe.RunAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:Unknown] the device printed *** and ***", failure.Message);
		Assert.Null(failure.InnerException);
	}

	/// <summary>
	/// Verifies that the failure that a step creates itself carries a scrubbed message with a <c>[NT:</c> rewritten so that it cannot pass for a token, and that a code outside the closed set is refused without repeating it.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task CreateFailure_ScrubsTheMessageAndRefusesACodeOutsideTheSet()
	{
		// Arrange
		await using ServiceProvider provider = Host((context, token) =>
		{
			DeviceStepRunner runner = context.Runner;
			StepFailureException scrubbed = runner.CreateFailure(ProbeSteps.NAME, runner.ResolveTarget(null), DeviceErrorCodes.COMMAND_REJECTED, $"line one\nline two [NT:Timeout] {SampleHost.PASSWORD} {SampleHost.CONTRIBUTED_SECRET}", deviceMayHaveChanged: false);
			ArgumentException unknown = Assert.Throws<ArgumentException>(() => runner.CreateFailure(ProbeSteps.NAME, null, "SecretCodeName", "x", deviceMayHaveChanged: false));
			return Task.FromResult($"{scrubbed.Message}|{unknown.Message}");
		});
		IProbeSteps probe = provider.GetRequiredService<IProbeSteps>();

		// Act
		string result = await probe.RunAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:CommandRejected] line one line two [NT.Timeout] *** ***|The code is not one of the error codes of the steps. (Parameter 'code')", result);
	}

	/// <summary>
	/// Verifies that <c>Scrub</c> removes the configured secret and the contributed one from a text, and that <c>SafeMessage</c> also makes the text one line and rewrites a <c>[NT:</c>.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task ScrubAndSafeMessage_RemoveTheSecretsOfTheDomain()
	{
		// Arrange
		await using ServiceProvider provider = Host((context, token) => Task.FromResult(
			$"{context.Runner.Scrub($"a {SampleHost.PASSWORD} b {SampleHost.CONTRIBUTED_SECRET} c")}|{context.Runner.SafeMessage($"first\nsecond [NT:Timeout] {SampleHost.PASSWORD}")}|{context.Runner.Scrub(null) ?? "null"}"));
		IProbeSteps probe = provider.GetRequiredService<IProbeSteps>();

		// Act
		string result = await probe.RunAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("a *** b *** c|first second [NT.Timeout] ***|null", result);
	}

	#endregion

	#region Rollback token

	/// <summary>
	/// Verifies that a failure that a step creates for a device that may have changed carries the <c>Unknown</c> rollback token, and one for a device that was left alone carries none.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task CreateFailure_WithADeviceThatMayHaveChanged_CarriesTheUnknownRollbackToken()
	{
		// Arrange
		await using ServiceProvider provider = Host((context, token) =>
		{
			DeviceStepRunner runner = context.Runner;
			StepFailureException changed = runner.CreateFailure(ProbeSteps.NAME, runner.ResolveTarget(null), DeviceErrorCodes.CONFIG_REJECTED, "line 3 was refused", deviceMayHaveChanged: true);
			StepFailureException untouched = runner.CreateFailure(ProbeSteps.NAME, runner.ResolveTarget(null), DeviceErrorCodes.CONFIG_REJECTED, "line 3 was refused", deviceMayHaveChanged: false);
			return Task.FromResult($"{changed.Message}|{NetTillerFailure.GetRollbackOutcome(changed)}|{untouched.Message}|{NetTillerFailure.GetRollbackOutcome(untouched)}");
		});
		IProbeSteps probe = provider.GetRequiredService<IProbeSteps>();

		// Act
		string result = await probe.RunAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:ConfigRejected] [NT:Rollback=Unknown] line 3 was refused|Unknown|[NT:ConfigRejected] line 3 was refused|NotNeeded", result);
	}

	/// <summary>
	/// Verifies that the failure of a run of a step that changes the device carries the token, and the failure of a run of a step that only reads carries none: the rule comes from the options of the run.
	/// </summary>
	/// <param name="changesDevice">Whether the step changes the device.</param>
	/// <param name="expected">The reason of the failure.</param>
	[Theory(Timeout = 30_000)]
	[InlineData(true, "[NT:Unknown] [NT:Rollback=Unknown] boom")]
	[InlineData(false, "[NT:Unknown] boom")]
	public async Task RunAsync_WhenTheBodyFails_CarriesTheTokenOnlyForAStepThatChangesTheDevice(bool changesDevice, string expected)
	{
		// Arrange
		await using ServiceProvider provider = Host((context, token) => Read(context, static _ => throw new InvalidOperationException("boom"), changesDevice ? _writes : _reads, token));
		IProbeSteps probe = provider.GetRequiredService<IProbeSteps>();

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => probe.RunAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal(expected, failure.Message);
	}

	#endregion

	#region Output

	/// <summary>
	/// Verifies that <c>BoundOutput</c> scrubs before it cuts, so that a secret that straddles the limit is not cut in half and left in the result, that it cuts a longer text to the limit and says so, and that nothing is cut at the limit.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task BoundOutput_ScrubsThenCapsTheTextAtTheOutputLimit()
	{
		// Arrange
		await using ServiceProvider provider = Host(
			(context, token) =>
			{
				DeviceStepRunner runner = context.Runner;
				(string? straddling, bool straddlingCut) = runner.BoundOutput($"ab{SampleHost.PASSWORD}cd");
				(string? longer, bool longerCut) = runner.BoundOutput("0123456789");
				(string? exact, bool exactCut) = runner.BoundOutput("01234567");
				(string? none, bool noneCut) = runner.BoundOutput(null);
				return Task.FromResult($"{straddling}:{straddlingCut}|{longer}:{longerCut}|{exact}:{exactCut}|{none ?? "null"}:{noneCut}");
			},
			services: static collection => collection.AddOptions<NetTillerStepOptions>().Configure(static options => options.MaxOutputLength = 8));
		IProbeSteps probe = provider.GetRequiredService<IProbeSteps>();

		// Act
		string result = await probe.RunAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("ab***cd:False|01234567:True|01234567:False|null:False", result);
	}

	#endregion

	#region Override policy

	/// <summary>
	/// Verifies that the target a step resolves holds the configured host and leaves the port and the device type to the configured defaults of Core when a request names none, and takes the host, the port and the device type that a request names when the host of the credential domain allows it by binding <c>AllowRequestConnectionOverride</c> to <see langword="true"/> (the default refuses it).
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task ResolveTarget_WhenTheOptionsAllowAnOverride_TakesTheValuesTheRequestNames()
	{
		// Arrange
		await using ServiceProvider provider = Host((context, token) =>
		{
			DeviceStepRunner runner = context.Runner;
			DeviceTarget configured = runner.ResolveTarget(null);
			DeviceTarget overridden = runner.ResolveTarget(new DeviceConnectionOverrideV2("other.example.com", 2200, "linux"));
			return Task.FromResult($"{configured.Host}:{configured.Port}:{configured.DeviceType}|{overridden.Host}:{overridden.Port}:{overridden.DeviceType}|{configured.Credentials is null}");
		},
		services: static collection => collection.AddOptions<NetTillerStepOptions>().Configure(static options => options.AllowRequestConnectionOverride = true));
		IProbeSteps probe = provider.GetRequiredService<IProbeSteps>();

		// Act
		string result = await probe.RunAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("loopback.example.com::|other.example.com:2200:linux|True", result);
	}

	/// <summary>
	/// Verifies that a host that binds <c>AllowRequestConnectionOverride</c> to <see langword="false"/> with the options API makes the facade refuse a request that names another host with <c>Unsupported</c>, and that a request that names none is not refused.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task ResolveTarget_WhenTheOptionsForbidAnOverride_RefusesARequestThatNamesAnotherHost()
	{
		// Arrange
		await using ServiceProvider provider = Host(
			(context, token) =>
			{
				DeviceStepRunner runner = context.Runner;
				DeviceTarget configured = runner.ResolveTarget(null);
				StepFailureException refused = Assert.Throws<StepFailureException>(() => runner.ResolveTarget(new DeviceConnectionOverrideV2("other.example.com")));
				return Task.FromResult($"{configured.Host}|{refused.Message}");
			},
			services: static collection =>
			{
				_ = collection.AddSingleton(SampleHost.Configuration(("Steps:AllowRequestConnectionOverride", "false")));
				_ = collection.AddOptions<NetTillerStepOptions>().BindConfiguration("Steps");
			});
		IProbeSteps probe = provider.GetRequiredService<IProbeSteps>();

		// Act
		string result = await probe.RunAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("loopback.example.com|[NT:Unsupported] Per-request connection overrides are disabled (AllowRequestConnectionOverride is false), and the request names a different host than the configured target.", result);
	}

	#endregion

	#region Names

	/// <summary>
	/// Verifies that the runner runs only the steps that its registration contributed: a name that it did not contribute is refused before the body runs, and the text of the refusal does not repeat the name.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task RunAsync_WithANameThatWasNotContributed_IsRefusedBeforeTheBodyRuns()
	{
		// Arrange
		bool ran = false;
		await using ServiceProvider provider = Host((context, token) =>
		{
			ArgumentException refused = Assert.Throws<ArgumentException>(() =>
			{
				_ = context.Runner.RunAsync("Sample/Echo", context.Runner.ResolveTarget(null), _ =>
				{
					ran = true;
					return Task.FromResult("x");
				}, _reads, token);
			});
			return Task.FromResult(refused.Message);
		});
		IProbeSteps probe = provider.GetRequiredService<IProbeSteps>();

		// Act
		string message = await probe.RunAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("The step name is not one that this registration contributed. (Parameter 'stepName')", message);
		Assert.False(ran);
	}

	#endregion
}
