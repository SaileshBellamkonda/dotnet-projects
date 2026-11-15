// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using TestKitTime = GoldBull.NetTiller.Testing.ManualTimeProvider;

namespace GoldBull.NetTiller.Sample.Workflow.Steps;

/// <summary>
/// Tests of the <c>Sample/Echo</c> step through the container that a host writes: the step sends the text to the loopback device through the real client and returns the scrubbed and bounded output, and the facade of <c>NetTiller.Workflow.Steps</c>
/// does for it what it does for the built-in steps (the deadline, the failure reasons, the scrubbing and the policy on the override of a connection).
/// </summary>
/// <remarks>
/// The step is resolved from the container the way the worker resolves it for each run, and called with the token of the test. The tests run no worker loop, because that needs a store; the worker is built, with a store that is never called, in the tests of the
/// registration.
/// </remarks>
public sealed class EchoStepTests
{
	private const string INVALID_TEXT = "[NT:Unsupported] The text must be one line of printable characters, at most 256 of them.";

	private static EchoStepRequestV1 Request(string text, DeviceConnectionOverrideV2? connection = null) => new() { Text = text, Connection = connection };

	private static ServiceProvider Host(LoopbackDevice device, string? key = null, Action<NetTillerOptions>? configure = null, TimeProvider? time = null, Action<ServiceCollection>? services = null)
	{
		ServiceCollection collection = SampleHost.Services(device, key, configure, time).WithSampleSteps(key);
		services?.Invoke(collection);
		return collection.BuildServiceProvider();
	}

	#region Echo

	/// <summary>
	/// Verifies that the step sends <c>echo</c> and the text to the device through the real client, returns what the device printed for it, and leaves no connection open.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task EchoAsync_SendsTheTextToTheDeviceAndReturnsItsOutput()
	{
		// Arrange
		LoopbackDevice device = new();
		_ = device.Respond("echo hello", "hello");
		await using ServiceProvider provider = Host(device);

		// Act
		EchoStepResultV1 result = await SampleHost.Steps(provider).EchoAsync(Request("hello"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("hello", result.Text);
		Assert.False(result.Truncated);
		Assert.Contains("echo hello", device.Commands);
		Assert.Equal(1, device.Connections);
		Assert.Equal(0, device.OpenConnections);
	}

	/// <summary>
	/// Verifies that the step of a keyed credential domain is resolved under the key and reaches the device that the domain selected.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task EchoAsync_ForAKeyedDomain_ReachesTheDeviceOfThatDomain()
	{
		// Arrange
		LoopbackDevice device = new();
		_ = device.Respond("echo hello", "hello from lab");
		await using ServiceProvider provider = Host(device, SampleHost.KEY);

		// Act
		EchoStepResultV1 result = await SampleHost.Steps(provider, SampleHost.KEY).EchoAsync(Request("hello"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("hello from lab", result.Text);
		Assert.Equal(1, device.Connections);
	}

	/// <summary>
	/// Verifies that the text that a device prints for a command that nobody scripted is returned as it is: the step does not judge what the device answers.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task EchoAsync_ForACommandTheDeviceDoesNotKnow_ReturnsTheRefusalOfTheDevice()
	{
		// Arrange
		LoopbackDevice device = new();
		await using ServiceProvider provider = Host(device);

		// Act
		EchoStepResultV1 result = await SampleHost.Steps(provider).EchoAsync(Request("anything"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("% Unknown command.", result.Text);
	}

	#endregion

	#region Request

	/// <summary>
	/// Verifies that a text that is blank, longer than 256 characters or holds a control character is refused as <c>Unsupported</c> with the fixed text, before any connection is made, and that the failure carries no rollback token because the step only reads.
	/// </summary>
	/// <param name="text">The text.</param>
	[Theory(Timeout = 30_000)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("one\ntwo")]
	[InlineData("one\rtwo")]
	[InlineData("one\ttwo")]
	[InlineData("one\u0007two")]
	public async Task EchoAsync_WithATextThatIsNotOneLineOfPrintableCharacters_IsRefusedBeforeAnythingIsOpened(string text)
	{
		// Arrange
		LoopbackDevice device = new();
		await using ServiceProvider provider = Host(device);

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => SampleHost.Steps(provider).EchoAsync(Request(text), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal(INVALID_TEXT, failure.Message);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.Equal(0, device.Connections);
	}

	/// <summary>
	/// Verifies the bound of the length: a text of 256 characters is sent, and a text of 257 is refused.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task EchoAsync_AcceptsATextOf256CharactersAndRefusesOneOf257()
	{
		// Arrange
		LoopbackDevice device = new();
		string longest = new('x', 256);
		_ = device.Respond($"echo {longest}", "accepted");
		await using ServiceProvider provider = Host(device);

		// Act
		EchoStepResultV1 accepted = await SampleHost.Steps(provider).EchoAsync(Request(longest), TestContext.Current.CancellationToken).ConfigureAwait(true);
		StepFailureException refused = await Assert.ThrowsAsync<StepFailureException>(() => SampleHost.Steps(provider).EchoAsync(Request(longest + "x"), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("accepted", accepted.Text);
		Assert.Equal(INVALID_TEXT, refused.Message);
		Assert.Equal(1, device.Connections);
	}

	/// <summary>
	/// Verifies that the step refuses a missing request.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task EchoAsync_WithNoRequest_Throws()
	{
		// Arrange
		await using ServiceProvider provider = Host(new LoopbackDevice());

		// Act
		ArgumentNullException refused = await Assert.ThrowsAsync<ArgumentNullException>(() => SampleHost.Steps(provider).EchoAsync(null!, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("request", refused.ParamName);
	}

	#endregion

	#region Failure mapping

	/// <summary>
	/// Verifies that a failure of the client is raised as a failure with a <c>[NT:Code]</c> reason, no inner exception and no rollback token: a domain that names no port gives a connection that cannot be opened, which the client refuses before it opens anything.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task EchoAsync_WhenTheClientRefusesTheConnection_RaisesAFailureWithTheCodeAndNoCause()
	{
		// Arrange
		LoopbackDevice device = new();
		await using ServiceProvider provider = Host(device, configure: static options => options.Port = null);

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => SampleHost.Steps(provider).EchoAsync(Request("hello"), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.True(NetTillerFailure.TryParseReason(failure.Message, out string? code));
		Assert.Equal("ConnectFailed", code);
		Assert.StartsWith("[NT:ConnectFailed] ", failure.Message, StringComparison.Ordinal);
		Assert.Null(failure.InnerException);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.Equal(0, device.Connections);
	}

	/// <summary>
	/// Verifies that the engine's own cancellation is not a failure of the step: a token that is cancelled before the step runs reaches the engine as a cancellation, so that the engine delivers the work again.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task EchoAsync_WhenTheEngineCancels_RaisesTheCancellationAndNotAFailure()
	{
		// Arrange
		await using ServiceProvider provider = Host(new LoopbackDevice());
		using CancellationTokenSource engine = new();
		await engine.CancelAsync().ConfigureAwait(true);

		// Act
		OperationCanceledException canceled = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SampleHost.Steps(provider).EchoAsync(Request("hello"), engine.Token)).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(engine.Token, canceled.CancellationToken);
	}

	/// <summary>
	/// Verifies that a device that never prints a prompt ends the step as <c>Timeout</c> at the step timeout of the credential domain, on the clock of the host, with the fixed text of the deadline, and that no connection stays open.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task EchoAsync_WhenTheDeviceNeverAnswers_EndsAsTimeoutAtTheStepTimeoutOfTheDomain()
	{
		// Arrange
		TestKitTime time = new();
		LoopbackDevice silent = new(prompt: null);
		await using ServiceProvider provider = Host(
			silent,
			time: time,
			services: static services => services.AddOptions<NetTillerStepOptions>().Configure(static options => options.StepTimeout = TimeSpan.FromSeconds(10)));

		// Act
		Task<EchoStepResultV1> running = SampleHost.Steps(provider).EchoAsync(Request("hello"), TestContext.Current.CancellationToken);
		time.Advance(TimeSpan.FromSeconds(10));
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => running.WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:Timeout] The step exceeded its timeout of 00:00:10.", failure.Message);
		Assert.Null(failure.InnerException);
		Assert.Equal(1, silent.Connections);
		Assert.Equal(0, silent.OpenConnections);
	}

	#endregion

	#region Scrubbing and the bound on the output

	/// <summary>
	/// Verifies that the output that the step returns holds neither the password of the credential domain nor a secret that a contributor of the domain supplies, however the device printed them.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task EchoAsync_ReturnsOutputWithoutTheConfiguredSecretAndTheContributedSecret()
	{
		// Arrange
		LoopbackDevice device = new();
		_ = device.Respond("echo hello", $"password {SampleHost.PASSWORD} token {SampleHost.CONTRIBUTED_SECRET}");
		await using ServiceProvider provider = Host(device);

		// Act
		EchoStepResultV1 result = await SampleHost.Steps(provider).EchoAsync(Request("hello"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("password *** token ***", result.Text);
	}

	/// <summary>
	/// Verifies that the output is cut to the output limit that the host binds for the credential domain, with the flag set, that a secret that straddles the limit is scrubbed before the cut, and that output of the length of the limit is not flagged.
	/// </summary>
	/// <param name="output">What the device prints.</param>
	/// <param name="expectedText">The text that the step returns.</param>
	/// <param name="expectedTruncated">Whether the result says that it was cut.</param>
	[Theory(Timeout = 30_000)]
	[InlineData("0123456789ABCDEFGHIJ", "0123456789ABCDEF", true)]
	[InlineData("0123456789ABCDEF", "0123456789ABCDEF", false)]
	[InlineData("ab" + SampleHost.PASSWORD + "cd", "ab***cd", false)]
	public async Task EchoAsync_CutsTheOutputAtTheLimitOfTheDomainAfterScrubbingIt(string output, string expectedText, bool expectedTruncated)
	{
		// Arrange
		LoopbackDevice device = new();
		_ = device.Respond("echo hello", output);
		await using ServiceProvider provider = Host(
			device,
			SampleHost.KEY,
			services: static services => services.AddOptions<NetTillerStepOptions>(SampleHost.KEY).Configure(static options => options.MaxOutputLength = 16));

		// Act
		EchoStepResultV1 result = await SampleHost.Steps(provider, SampleHost.KEY).EchoAsync(Request("hello"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(expectedText, result.Text);
		Assert.Equal(expectedTruncated, result.Truncated);
	}

	#endregion

	#region Dispatch

	// Runs the step the way the engine does: the factory that the verb registered builds the definition of the step, and the definition binds the JSON arguments, calls the method and writes the result as JSON.
	private static async Task<string?> DispatchAsync(RecordingWorkerBuilder builder, ServiceProvider provider, string input, CancellationToken cancellationToken)
	{
		StepDefinition step = builder.Factories[("Sample/Echo", "V1")](provider);
		StepRunContext context = new() { Instance = new WorkflowInstanceId { InstanceId = "instance-1", ExecutionId = "execution-1" }, CancellationToken = cancellationToken };
		return await step.Run(context, input).ConfigureAwait(true);
	}

	/// <summary>
	/// Verifies, through the dispatch of the engine, that the step binds the JSON arguments that the engine schedules it with, sends the text to the device and returns the result as the JSON that the engine records.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task Run_WithTheJsonOfTheEngine_ReturnsTheResultAsJson()
	{
		// Arrange
		LoopbackDevice device = new();
		_ = device.Respond("echo hello", "hello");
		ServiceCollection services = SampleHost.Services(device);
		RecordingWorkerBuilder builder = new(services);
		_ = builder.AddNetTillerSampleSteps();
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		string? result = await DispatchAsync(builder, provider, """[{"text":"hello"}]""", TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("""{"text":"hello","truncated":false,"additionalData":{}}""", result);
		Assert.Contains("echo hello", device.Commands);
	}

	/// <summary>
	/// Verifies, through the dispatch of the engine, that a refusal of the step reaches the engine as the failure with the <c>[NT:Code]</c> reason itself and not as the exception of the reflective call that carried it, so that the engine records the reason.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task Run_WithATextThatIsRefused_RaisesTheFailureWithTheReason()
	{
		// Arrange
		LoopbackDevice device = new();
		ServiceCollection services = SampleHost.Services(device);
		RecordingWorkerBuilder builder = new(services);
		_ = builder.AddNetTillerSampleSteps();
		await using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => DispatchAsync(builder, provider, """[{"text":""}]""", TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal(INVALID_TEXT, failure.Message);
		Assert.Equal(0, device.Connections);
	}

	#endregion

	#region Override policy

	/// <summary>
	/// Verifies that a request that names another host is served, over the one device that the transport connects to, when the host binds <c>AllowRequestConnectionOverride</c> to <see langword="true"/> for the keyed domain with the options API: the default refuses it.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task EchoAsync_WithAnOverrideWhenTheOptionsAllowIt_IsServed()
	{
		// Arrange
		LoopbackDevice device = new();
		_ = device.Respond("echo hello", "hello");
		await using ServiceProvider provider = Host(
			device,
			SampleHost.KEY,
			services: static services =>
			{
				_ = services.AddSingleton(SampleHost.Configuration(("Steps:AllowRequestConnectionOverride", "true")));
				_ = services.AddOptions<NetTillerStepOptions>(SampleHost.KEY).BindConfiguration("Steps");
			});

		// Act
		EchoStepResultV1 result = await SampleHost.Steps(provider, SampleHost.KEY).EchoAsync(Request("hello", new DeviceConnectionOverrideV2("other.example.com")), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("hello", result.Text);
		Assert.Equal(1, device.Connections);
	}

	/// <summary>
	/// Verifies that a request that names another host is refused as <c>Unsupported</c> when the host binds <c>AllowRequestConnectionOverride</c> to <see langword="false"/> for the keyed domain with the options API, before any connection is made, and that a request without an override is served.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task EchoAsync_WithAnOverrideWhenTheOptionsForbidIt_IsRefusedAsUnsupported()
	{
		// Arrange
		LoopbackDevice device = new();
		_ = device.Respond("echo hello", "hello");
		await using ServiceProvider provider = Host(
			device,
			SampleHost.KEY,
			services: static services =>
			{
				_ = services.AddSingleton(SampleHost.Configuration(("Steps:AllowRequestConnectionOverride", "false")));
				_ = services.AddOptions<NetTillerStepOptions>(SampleHost.KEY).BindConfiguration("Steps");
			});
		ISampleSteps steps = SampleHost.Steps(provider, SampleHost.KEY);

		// Act
		StepFailureException refused = await Assert.ThrowsAsync<StepFailureException>(() => steps.EchoAsync(Request("hello", new DeviceConnectionOverrideV2("other.example.com")), TestContext.Current.CancellationToken)).ConfigureAwait(true);
		int connectionsAfterTheRefusal = device.Connections;
		EchoStepResultV1 served = await steps.EchoAsync(Request("hello"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:Unsupported] Per-request connection overrides are disabled (AllowRequestConnectionOverride is false), and the request names a different host than the configured target.", refused.Message);
		Assert.Equal(0, connectionsAfterTheRefusal);
		Assert.Equal("hello", served.Text);
	}

	#endregion
}
