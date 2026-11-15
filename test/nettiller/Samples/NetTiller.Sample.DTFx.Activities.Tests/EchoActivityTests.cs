// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using TestKitTime = GoldBull.NetTiller.Testing.ManualTimeProvider;

namespace GoldBull.NetTiller.Sample.DTFx.Activities;

/// <summary>
/// Tests of the <c>Sample/Echo</c> activity through the container that a host writes: the activity sends the text to the loopback device through the real client and returns the scrubbed and bounded output, and the facade of
/// <c>NetTiller.DTFx.Activities</c> does for it what it does for the built-in activities (the deadline, the failure reasons, the scrubbing and the policy on the override of a connection).
/// </summary>
/// <remarks>
/// The activity is resolved from the container the way the worker resolves it for each run, and called as the worker calls it, with no token: the Durable Task worker passes an activity none. The tests run no orchestration, because that needs the engine
/// to run a whole instance; the worker is built, on the in-memory storage, in the tests of the registration.
/// </remarks>
public sealed class EchoActivityTests
{
	private const string INVALID_TEXT = "[NT:Unsupported] The text must be one line of printable characters, at most 256 of them.";

	private static EchoActivityRequestV1 Request(string text, DeviceConnectionOverrideV2? connection = null) => new() { Text = text, Connection = connection };

	private static ServiceProvider Host(LoopbackDevice device, string? key = null, Action<NetTillerOptions>? configure = null, TimeProvider? time = null, Action<ServiceCollection>? services = null)
	{
		ServiceCollection collection = SampleHost.Services(device, key, configure, time).WithSampleActivities(key);
		services?.Invoke(collection);
		return collection.BuildServiceProvider();
	}

	#region Echo

	/// <summary>
	/// Verifies that the activity sends <c>echo</c> and the text to the device through the real client, returns what the device printed for it, and leaves no connection open.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task EchoAsync_SendsTheTextToTheDeviceAndReturnsItsOutput()
	{
		// Arrange
		LoopbackDevice device = new();
		_ = device.Respond("echo hello", "hello");
		await using ServiceProvider provider = Host(device);

		// Act
		EchoActivityResultV1 result = await SampleHost.Activities(provider).EchoAsync(Request("hello")).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("hello", result.Text);
		Assert.False(result.Truncated);
		Assert.Contains("echo hello", device.Commands);
		Assert.Equal(1, device.Connections);
		Assert.Equal(0, device.OpenConnections);
	}

	/// <summary>
	/// Verifies that the activity of a keyed credential domain is resolved under the key and reaches the device that the domain selected.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task EchoAsync_ForAKeyedDomain_ReachesTheDeviceOfThatDomain()
	{
		// Arrange
		LoopbackDevice device = new();
		_ = device.Respond("echo hello", "hello from lab");
		await using ServiceProvider provider = Host(device, SampleHost.KEY);

		// Act
		EchoActivityResultV1 result = await SampleHost.Activities(provider, SampleHost.KEY).EchoAsync(Request("hello")).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("hello from lab", result.Text);
		Assert.Equal(1, device.Connections);
	}

	/// <summary>
	/// Verifies that the text that a device prints for a command that nobody scripted is returned as it is: the activity does not judge what the device answers.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task EchoAsync_ForACommandTheDeviceDoesNotKnow_ReturnsTheRefusalOfTheDevice()
	{
		// Arrange
		LoopbackDevice device = new();
		await using ServiceProvider provider = Host(device);

		// Act
		EchoActivityResultV1 result = await SampleHost.Activities(provider).EchoAsync(Request("anything")).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("% Unknown command.", result.Text);
	}

	#endregion

	#region Request

	/// <summary>
	/// Verifies that a text that is blank, longer than 256 characters or holds a control character is refused as <c>Unsupported</c> with the fixed text, before any connection is made, and that the failure carries no rollback token because the activity only reads.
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
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => SampleHost.Activities(provider).EchoAsync(Request(text))).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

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
		EchoActivityResultV1 accepted = await SampleHost.Activities(provider).EchoAsync(Request(longest)).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		DurableTaskFailureException refused = await Assert.ThrowsAsync<DurableTaskFailureException>(() => SampleHost.Activities(provider).EchoAsync(Request(longest + "x"))).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("accepted", accepted.Text);
		Assert.Equal(INVALID_TEXT, refused.Message);
		Assert.Equal(1, device.Connections);
	}

	/// <summary>
	/// Verifies that the activity refuses a missing request.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task EchoAsync_WithNoRequest_Throws()
	{
		// Arrange
		await using ServiceProvider provider = Host(new LoopbackDevice());

		// Act
		ArgumentNullException refused = await Assert.ThrowsAsync<ArgumentNullException>(() => SampleHost.Activities(provider).EchoAsync(null!)).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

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
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => SampleHost.Activities(provider).EchoAsync(Request("hello"))).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(NetTillerFailure.TryParseReason(failure.Message, out string? code));
		Assert.Equal("ConnectFailed", code);
		Assert.StartsWith("[NT:ConnectFailed] ", failure.Message, StringComparison.Ordinal);
		Assert.Null(failure.InnerException);
		Assert.Equal(NetTillerRollbackOutcome.NotNeeded, NetTillerFailure.GetRollbackOutcome(failure));
		Assert.Equal(0, device.Connections);
	}

	/// <summary>
	/// Verifies that a device that never prints a prompt ends the activity as <c>Timeout</c> at the activity timeout of the credential domain, on the clock of the host, with the fixed text of the deadline.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task EchoAsync_WhenTheDeviceNeverAnswers_EndsAsTimeoutAtTheActivityTimeoutOfTheDomain()
	{
		// Arrange
		TestKitTime time = new();
		LoopbackDevice silent = new(prompt: null);
		await using ServiceProvider provider = Host(
			silent,
			time: time,
			services: static services => services.AddOptions<NetTillerActivityOptions>().Configure(static options => options.ActivityTimeout = TimeSpan.FromSeconds(10)));

		// Act
		Task<EchoActivityResultV1> running = SampleHost.Activities(provider).EchoAsync(Request("hello"));
		time.Advance(TimeSpan.FromSeconds(10));
		DurableTaskFailureException failure = await Assert.ThrowsAsync<DurableTaskFailureException>(() => running.WaitAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:Timeout] The activity exceeded its timeout of 00:00:10.", failure.Message);
		Assert.Null(failure.InnerException);
	}

	#endregion

	#region Scrubbing and the bound on the output

	/// <summary>
	/// Verifies that the output that the activity returns holds neither the password of the credential domain nor a secret that a contributor of the domain supplies, however the device printed them.
	/// </summary>
	[Fact(Timeout = 30_000)]
	public async Task EchoAsync_ReturnsOutputWithoutTheConfiguredSecretAndTheContributedSecret()
	{
		// Arrange
		LoopbackDevice device = new();
		_ = device.Respond("echo hello", $"password {SampleHost.PASSWORD} token {SampleHost.CONTRIBUTED_SECRET}");
		await using ServiceProvider provider = Host(device);

		// Act
		EchoActivityResultV1 result = await SampleHost.Activities(provider).EchoAsync(Request("hello")).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("password *** token ***", result.Text);
	}

	/// <summary>
	/// Verifies that the output is cut to the output limit that the host binds for the credential domain, with the flag set, that a secret that straddles the limit is scrubbed before the cut, and that output of the length of the limit is not flagged.
	/// </summary>
	/// <param name="output">What the device prints.</param>
	/// <param name="expectedText">The text that the activity returns.</param>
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
			services: static services => services.AddOptions<NetTillerActivityOptions>(SampleHost.KEY).Configure(static options => options.MaxOutputLength = 16));

		// Act
		EchoActivityResultV1 result = await SampleHost.Activities(provider, SampleHost.KEY).EchoAsync(Request("hello")).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(expectedText, result.Text);
		Assert.Equal(expectedTruncated, result.Truncated);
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
				_ = services.AddSingleton(SampleHost.Configuration(("Activities:AllowRequestConnectionOverride", "true")));
				_ = services.AddOptions<NetTillerActivityOptions>(SampleHost.KEY).BindConfiguration("Activities");
			});

		// Act
		EchoActivityResultV1 result = await SampleHost.Activities(provider, SampleHost.KEY).EchoAsync(Request("hello", new DeviceConnectionOverrideV2("other.example.com"))).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("hello", result.Text);
		Assert.Equal(1, device.Connections);
	}

	/// <summary>
	/// Verifies that a request that names another host is refused as <c>Unsupported</c> when the host binds <c>AllowRequestConnectionOverride</c> to <see langword="false"/> for the keyed domain with the options API, before any connection is made, and that a
	/// request without an override is served.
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
				_ = services.AddSingleton(SampleHost.Configuration(("Activities:AllowRequestConnectionOverride", "false")));
				_ = services.AddOptions<NetTillerActivityOptions>(SampleHost.KEY).BindConfiguration("Activities");
			});
		ISampleActivities activities = SampleHost.Activities(provider, SampleHost.KEY);

		// Act
		DurableTaskFailureException refused = await Assert.ThrowsAsync<DurableTaskFailureException>(() => activities.EchoAsync(Request("hello", new DeviceConnectionOverrideV2("other.example.com")))).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		int connectionsAfterTheRefusal = device.Connections;
		EchoActivityResultV1 served = await activities.EchoAsync(Request("hello")).WaitAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:Unsupported] Per-request connection overrides are disabled (AllowRequestConnectionOverride is false), and the request names a different host than the configured target.", refused.Message);
		Assert.Equal(0, connectionsAfterTheRefusal);
		Assert.Equal("hello", served.Text);
	}

	#endregion
}
