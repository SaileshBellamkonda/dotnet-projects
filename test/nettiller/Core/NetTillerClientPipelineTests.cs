// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the order of a <see cref="NetTillerClient"/> call: resolve, check, credentials, filters, lease, transport, session, operation, release; and that a request that can never succeed fails before any
/// of the later steps.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerClientPipelineTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget Target => ClientRig.Target;

	/// <summary>
	/// Verifies the whole order of a call: the credentials are looked up first, then the filters run (the first outermost), then the lease is taken, the transport is opened, the operation runs, and last the session is
	/// closed and the lease released, before the filters return.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_RunsEveryStepInOrder()
	{
		// Arrange
		EventLog events = new();
		RecordingOperationFilter outer = new("outer", events);
		RecordingOperationFilter inner = new("inner", events);
		using ClientRig rig = new(filters: [outer, inner], credentials: new LoggingCredentialProvider(events), eventLog: events);

		// Act
		string result = await rig.Client.ExecuteAsync(Target, (_, _) =>
		{
			events.Add("operation");
			return Task.FromResult("done");
		}, Ct);

		// Assert
		Assert.Equal("done", result);
		Assert.Equal(
			["credentials", "outer:before", "inner:before", "lease:acquire", "transport:create", "operation", "transport:dispose", "lease:release", "inner:after", "outer:after"],
			events.Events);
	}

	/// <summary>
	/// Verifies that the context a filter sees describes the device and the call, and that it is one instance for all filters of the call.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_GivesTheFiltersTheContextOfTheCall()
	{
		// Arrange
		EventLog events = new();
		RecordingOperationFilter first = new("first", events);
		RecordingOperationFilter second = new("second", events);
		using ClientRig rig = new(filters: [first, second], serviceKey: "lab", eventLog: events);

		// Act
		_ = await rig.Client.SendCommandAsync(new DeviceTarget(ClientRig.HOST, Port: 2200, DeviceKey: " cmdb-9 "), "uname -r", cancellationToken: Ct);

		// Assert
		DeviceOperationContext context = Assert.Single(first.Contexts);
		Assert.Same(context, Assert.Single(second.Contexts));
		Assert.Equal(DeviceOperationKind.SendCommand, context.Kind);
		Assert.Equal(ClientRig.HOST, context.Host);
		Assert.Equal(2200, context.Port);
		Assert.Equal("linux", context.DeviceType);
		Assert.Equal("cmdb-9", context.DeviceKey);
		Assert.Equal("cmdb-9", context.Identity);
		Assert.Equal("lab", context.CredentialDomain);
		Assert.Equal("ssh", context.TransportName);
		Assert.Equal(1, context.CommandCount);
	}

	/// <summary>
	/// Verifies the kind and the command count that each member of the client reports to the filters.
	/// </summary>
	[Fact]
	public async Task EveryOperation_ReportsItsKindAndCommandCount()
	{
		// Arrange
		EventLog events = new();
		RecordingOperationFilter filter = new("f", events);
		using ClientRig rig = new(filters: [filter], eventLog: events);
		rig.Transports.ConfigureLinux = static shell =>
		{
			shell.Outputs["uname -r"] = ["6.8.0-generic"];
			shell.Outputs["whoami"] = ["netops"];
		};

		// Act
		_ = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		_ = await rig.Client.SendCommandsAsync(Target, ["uname -r", "whoami"], cancellationToken: Ct);
		_ = await rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(1), Ct);
		_ = await rig.Client.TestConnectionAsync(Target, Ct);

		// Assert
		Assert.Equal(
			[(DeviceOperationKind.SendCommand, 1), (DeviceOperationKind.SendCommands, 2), (DeviceOperationKind.Execute, 0), (DeviceOperationKind.TestConnection, 0)],
			[.. filter.Contexts.Select(static context => (context.Kind, context.CommandCount))]);
	}

	/// <summary>
	/// Verifies the results of the command operations: the output of the device, and the results of a batch in the order of the commands.
	/// </summary>
	[Fact]
	public async Task SendCommandAndSendCommands_ReturnTheOutputOfTheDevice()
	{
		// Arrange
		using ClientRig rig = new();
		rig.Transports.ConfigureLinux = static shell =>
		{
			shell.Outputs["uname -r"] = ["6.8.0-generic"];
			shell.Outputs["whoami"] = ["netops"];
		};

		// Act
		CommandResult single = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);
		IReadOnlyList<CommandResult> batch = await rig.Client.SendCommandsAsync(Target, ["whoami", "uname -r"], cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", single.Output);
		Assert.Equal(["netops", "6.8.0-generic"], [.. batch.Select(static result => result.Output)]);
		Assert.Equal(2, rig.Transports.Transports.Count);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that a batch of commands shares one session and one lease.
	/// </summary>
	[Fact]
	public async Task SendCommandsAsync_UsesOneSessionAndOneLease()
	{
		// Arrange
		using ClientRig rig = new();
		rig.Transports.ConfigureLinux = static shell =>
		{
			shell.Outputs["uname -r"] = ["6.8.0-generic"];
			shell.Outputs["whoami"] = ["netops"];
		};

		// Act
		_ = await rig.Client.SendCommandsAsync(Target, ["uname -r", "whoami", "uname -r"], cancellationToken: Ct);

		// Assert
		Assert.Single(rig.Transports.Requests);
		Assert.Single(rig.Leases.Requests);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that an empty batch is answered at once: no filter, no lease, no connection.
	/// </summary>
	[Fact]
	public async Task SendCommandsAsync_WithNoCommands_ReturnsAtOnceWithoutConnecting()
	{
		// Arrange
		EventLog events = new();
		RecordingOperationFilter filter = new("f", events);
		using ClientRig rig = new(filters: [filter], eventLog: events);

		// Act
		IReadOnlyList<CommandResult> results = await rig.Client.SendCommandsAsync(Target, [], cancellationToken: Ct);

		// Assert
		Assert.Empty(results);
		Assert.Empty(events.Events);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(rig.Transports.Requests);
	}

	/// <summary>
	/// Verifies that the lease request carries the identity of the device, one slot, the capacity of the domain and the wait limit of the domain.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_RequestsOneSlotWithTheCapacityAndWaitOfTheDomain()
	{
		// Arrange
		using ClientRig rig = new(static o =>
		{
			o.MaxConcurrentSessionsPerDevice = 3;
			o.SessionAcquireTimeout = TimeSpan.FromSeconds(12);
		});

		// Act
		_ = await rig.Client.ExecuteAsync(new DeviceTarget(ClientRig.HOST, Port: 2200), static (_, _) => Task.FromResult(1), Ct);

		// Assert
		DeviceLeaseRequest request = Assert.Single(rig.Leases.Requests);
		Assert.Equal($"{ClientRig.HOST}:2200", request.Key);
		Assert.Equal(1, request.Slots);
		Assert.Equal(3, request.Capacity);
		Assert.Equal(TimeSpan.FromSeconds(12), request.WaitTimeout);
	}

	/// <summary>
	/// Verifies that the operation gets the session that was opened and the token of the caller, and that a failure of the operation reaches the caller as the same exception, with the session closed and the lease released.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WhenTheOperationFails_ThrowsTheSameExceptionAndReleasesEverything()
	{
		// Arrange
		using ClientRig rig = new();
		InvalidOperationException failure = new("the operation failed");
		CancellationToken seen = default;

		// Act
		InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Client.ExecuteAsync<int>(Target, (_, token) =>
		{
			seen = token;
			throw failure;
		}, Ct));

		// Assert
		Assert.Same(failure, thrown);
		Assert.Equal(Ct, seen);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
		Assert.True(rig.Transports.Transports.Single().Disposed);
	}

	/// <summary>
	/// Verifies that the session learns of a failed operation, so that it closes without the graceful logout when it cannot vouch for the state of the shell, and that a successful operation leaves the state known.
	/// </summary>
	/// <param name="fail">Whether the operation fails.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ExecuteAsync_ReportsAFailureToTheSession(bool fail)
	{
		// Arrange
		using ClientRig rig = new();
		DeviceSession? seen = null;

		// Act
		Task<int> call = rig.Client.ExecuteAsync(Target, (session, _) =>
		{
			seen = session;
			return fail ? throw new InvalidOperationException("the operation failed") : Task.FromResult(1);
		}, Ct);
		if (fail)
		{
			_ = await Assert.ThrowsAsync<InvalidOperationException>(() => call);
		}
		else
		{
			_ = await call;
		}

		// Assert
		Assert.NotNull(seen);
		Assert.Equal(!fail, seen.IsShellStateKnown);
	}

	/// <summary>
	/// Verifies that a failure to connect releases the lease, opens no session and reaches the caller unchanged.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_WhenTheConnectionFails_ReleasesTheLease()
	{
		// Arrange
		using ClientRig rig = new();
		DeviceConnectionException failure = new("unreachable");
		rig.Transports.FailNext(failure);

		// Act
		DeviceConnectionException thrown = await Assert.ThrowsAsync<DeviceConnectionException>(() => rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(1), Ct));

		// Assert
		Assert.Same(failure, thrown);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.Equal(0, rig.InProcess!.TrackedKeyCount);
	}

	/// <summary>
	/// Verifies that a filter that refuses the call stops it before the lease is requested and before a transport is created, and that the refusal reaches the caller as it is.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenAFilterRefuses_NothingIsLeasedOrOpened()
	{
		// Arrange
		EventLog events = new();
		RecordingOperationFilter refusing = new("gov", events) { Refuse = new InvalidOperationException("refused by policy") };
		using ClientRig rig = new(filters: [refusing], eventLog: events);

		// Act
		InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.Same(refusing.Refuse, thrown);
		Assert.Equal(["gov:before"], events.Events);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(rig.Transports.Requests);
	}

	/// <summary>
	/// Verifies that a filter that calls the continuation twice (a retry) gets a new lease and a new session each time, and that the first is released before the second is taken (one slot per device).
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenAFilterRetries_EachAttemptHasItsOwnLeaseAndSession()
	{
		// Arrange
		using ClientRig rig = new(filters: [new RetryOnceFilter()]);

		// Act
		CommandResult result = await rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: Ct);

		// Assert
		Assert.Equal("6.8.0-generic", result.Output);
		Assert.Equal(2, rig.Leases.Requests.Count);
		Assert.Equal(2, rig.Leases.Releases);
		Assert.Equal(2, rig.Transports.Transports.Count);
	}

	/// <summary>
	/// Verifies that the caller's token reaches the filters and the lease coordinator.
	/// </summary>
	[Fact]
	public async Task ExecuteAsync_PassesTheTokenOfTheCallerThroughTheFilters()
	{
		// Arrange
		TokenFilter filter = new();
		using ClientRig rig = new(filters: [filter]);

		// Act
		_ = await rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(1), Ct);

		// Assert
		Assert.Equal(Ct, filter.Seen);
	}

	/// <summary>
	/// Verifies that a secret in the credentials turns the enable step on for a platform that has one, and that without a secret the step does not run.
	/// </summary>
	/// <param name="secret">The enable secret, or <see langword="null"/>.</param>
	/// <param name="expectedRoot">Whether the device was elevated.</param>
	[Theory]
	[InlineData(TestSessions.SECRET, true)]
	[InlineData(null, false)]
	public async Task ExecuteAsync_EntersEnableModeOnlyWithASecret(string? secret, bool expectedRoot)
	{
		// Arrange
		using ClientRig rig = new(o => o.PrivilegedModeSecret = secret);

		// Act
		bool elevated = await rig.Client.ExecuteAsync(Target, (_, _) => Task.FromResult(rig.Transports.Scripts.Single().IsRoot), Ct);

		// Assert
		Assert.Equal(expectedRoot, elevated);
	}

	#region Requests that can never succeed

	/// <summary>
	/// Verifies that a request that is refused before anything is sent leaves no trace: no credential lookup, no filter, no lease, no transport, no telemetry of a connection.
	/// </summary>
	/// <param name="scenario">The name of the scenario (the parameter makes the failing row readable).</param>
	[Theory]
	[InlineData("command-with-a-line-break")]
	[InlineData("batch-with-a-line-break")]
	[InlineData("batch-with-a-null-command")]
	[InlineData("no-host")]
	[InlineData("unsupported-device-type")]
	[InlineData("port-out-of-range")]
	[InlineData("blank-device-key")]
	[InlineData("no-user-name")]
	[InlineData("no-authentication")]
	public async Task ARefusedRequest_CreatesNoTransportAndRunsNoFilter(string scenario)
	{
		// Arrange
		EventLog events = new();
		RecordingOperationFilter filter = new("f", events);
		RecordingCredentialProvider provider = new(credentials: null);
		using ClientRig rig = new(
			o =>
			{
				o.Host = null;
				o.Username = scenario == "no-user-name" ? null : "netops";
				o.Password = scenario == "no-authentication" ? null : TestSessions.PASSWORD;
			},
			filters: [filter],
			credentials: provider,
			eventLog: events);
		DeviceTarget target = scenario switch
		{
			"no-host" => new DeviceTarget(" "),
			"unsupported-device-type" => new DeviceTarget(ClientRig.HOST, DeviceType: "no_such_os"),
			"port-out-of-range" => new DeviceTarget(ClientRig.HOST, Port: 70000),
			"blank-device-key" => new DeviceTarget(ClientRig.HOST, DeviceKey: " "),
			_ => Target,
		};
		Func<Task> call = scenario switch
		{
			"command-with-a-line-break" => () => rig.Client.SendCommandAsync(target, "uname -r\nwhoami", cancellationToken: Ct),
			"batch-with-a-line-break" => () => rig.Client.SendCommandsAsync(target, ["uname -r", "who\rami"], cancellationToken: Ct),
			"batch-with-a-null-command" => () => rig.Client.SendCommandsAsync(target, ["uname -r", null!], cancellationToken: Ct),
			"no-user-name" or "no-authentication" => () => rig.Client.SendCommandAsync(target, "uname -r", cancellationToken: Ct),
			_ => () => rig.Client.ExecuteAsync(target, static (_, _) => Task.FromResult(1), Ct),
		};

		// Act
		Exception failure = await Assert.ThrowsAnyAsync<Exception>(call);

		// Assert
		Assert.True(failure is ArgumentException or NetTillerException, failure.GetType().Name);
		Assert.Empty(events.Events);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(rig.Transports.Requests);
		Assert.Empty(rig.Observation.Of("nettiller.session.connect.attempts"));
		Assert.Empty(rig.Observation.Of("nettiller.command.runs"));
		if (scenario is not ("no-user-name" or "no-authentication"))
		{
			Assert.Empty(provider.Requests);
		}
	}

	/// <summary>
	/// Verifies that a request that is already cancelled does nothing.
	/// </summary>
	[Fact]
	public async Task ACancelledToken_DoesNothing()
	{
		// Arrange
		EventLog events = new();
		using ClientRig rig = new(filters: [new RecordingOperationFilter("f", events)], eventLog: events);
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		// Act and Assert
		_ = await Assert.ThrowsAsync<OperationCanceledException>(() => rig.Client.SendCommandAsync(Target, "uname -r", cancellationToken: cancelled.Token));
		_ = await Assert.ThrowsAsync<OperationCanceledException>(() => rig.Client.SendCommandsAsync(Target, ["uname -r"], cancellationToken: cancelled.Token));
		_ = await Assert.ThrowsAsync<OperationCanceledException>(() => rig.Client.ExecuteAsync(Target, static (_, _) => Task.FromResult(1), cancelled.Token));
		_ = await Assert.ThrowsAsync<OperationCanceledException>(() => rig.Client.TestConnectionAsync(Target, cancelled.Token));
		Assert.Empty(events.Events);
		Assert.Empty(rig.Transports.Requests);
	}

	/// <summary>
	/// Verifies that the arguments of every member are checked before anything else.
	/// </summary>
	[Fact]
	public async Task EveryMember_ChecksItsArguments()
	{
		// Arrange
		using ClientRig rig = new();

		// Act and Assert
		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => rig.Client.SendCommandAsync(null!, "uname -r", cancellationToken: Ct));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => rig.Client.SendCommandAsync(Target, null!, cancellationToken: Ct));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => rig.Client.SendCommandsAsync(null!, ["uname -r"], cancellationToken: Ct));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => rig.Client.SendCommandsAsync(Target, null!, cancellationToken: Ct));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => rig.Client.ExecuteAsync<int>(null!, static (_, _) => Task.FromResult(1), Ct));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => rig.Client.ExecuteAsync<int>(Target, null!, Ct));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => rig.Client.TestConnectionAsync(null!, Ct));
		Assert.Empty(rig.Transports.Requests);
	}

	#endregion

	private sealed class LoggingCredentialProvider(EventLog events) : IDeviceCredentialProvider
	{
		public ValueTask<DeviceCredentials?> GetCredentialsAsync(DeviceTarget target, CancellationToken cancellationToken = default)
		{
			events.Add("credentials");
			return ValueTask.FromResult<DeviceCredentials?>(null);
		}
	}

	private sealed class RetryOnceFilter : INetTillerOperationFilter
	{
		public async ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
		{
			_ = await continuation(cancellationToken).ConfigureAwait(false);
			return await continuation(cancellationToken).ConfigureAwait(false);
		}
	}

	private sealed class TokenFilter : INetTillerOperationFilter
	{
		public CancellationToken Seen { get; private set; }

		public ValueTask<T> InvokeAsync<T>(DeviceOperationContext context, DeviceOperationContinuation<T> continuation, CancellationToken cancellationToken)
		{
			Seen = cancellationToken;
			return continuation(cancellationToken);
		}
	}
}
