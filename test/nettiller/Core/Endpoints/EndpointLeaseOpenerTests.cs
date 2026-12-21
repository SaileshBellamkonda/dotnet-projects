// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests read the resolved endpoint and name the lease groups, both experimental
#pragma warning disable GBNP0005 // the neutral channel contract

using GoldBull.NetTiller.Core.Capabilities;
using GoldBull.NetTiller.Core.Sessions;

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// Tests of <see cref="EndpointLeaseOpener"/>: the slot that a lease takes and gives back, the credentials that are checked before anything connects, what the connect delegate is given, the channel of a carried protocol, and what a failure leaves behind.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The leases and the rig are disposed by the tests; a lease that must not exist is never made.")]
public sealed class EndpointLeaseOpenerTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that a free device gives one slot of the group of the protocol, under the identity and the group, and that the lease describes the endpoint and hands out the connection of the delegate.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_OnAFreeDevice_TakesOneSlotOfItsGroupAndReturnsTheConnection()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new() { ServiceKey = "core-routers" };
		rig.Options.ConnectionTimeout = TimeSpan.FromSeconds(7);

		// Act
		await using DeviceEndpointLease lease = await rig.OpenAsync();

		// Assert
		DeviceLeaseRequest claim = Assert.Single(rig.Leases.Requests);
		Assert.Equal("h.example.com:7#echo", claim.Key);
		Assert.Equal(1, claim.Slots);
		Assert.Equal(1, claim.Capacity);
		Assert.Equal(rig.Options.SessionAcquireTimeout, claim.WaitTimeout);
		Assert.Equal(DeviceLeaseRequest.DefaultTtl, claim.Ttl);
		Assert.Equal(DeviceLeaseFailurePolicy.FailClosed, claim.FailurePolicy);
		Assert.Equal(new ResolvedEndpoint("echo", "h.example.com", 7, "h.example.com:7", "h.example.com:7#echo", "linux", null, "core-routers"), lease.Endpoint);
		Assert.Equal("h.example.com:7", lease.Identity);
		Assert.Equal("echo/1", lease.Info.ServerIdentity);
		Assert.Equal("ping", LoopbackEchoConnection.Echo("ping"));
		Assert.Same(rig.Echo.Connections[0], lease.Connection<LoopbackEchoConnection>());
		DeviceEndpointConnectContext context = Assert.Single(rig.Echo.Connects);
		Assert.Same(lease.Endpoint, context.Endpoint);
		Assert.Equal(LoopbackEchoEndpoint.TOKEN, context.Credentials.Token);
		Assert.Equal(TimeSpan.FromSeconds(7), context.ConnectionTimeout);
		Assert.Same(rig.Time, context.TimeProvider);
		Assert.Same(rig.Logger, context.Logger);
		Assert.Null(context.Channels);
		Assert.Empty(rig.Carriers.Requests);
		Assert.Equal(0, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that a full group makes the next open fail as a busy device, before its delegate runs.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_WhenTheGroupIsFull_FailsAsABusyDevice()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		await using DeviceEndpointLease held = await rig.OpenAsync();

		// Act
		DeviceBusyException busy = await Assert.ThrowsAsync<DeviceBusyException>(() => rig.OpenAsync());

		// Assert
		Assert.Equal(NetTillerFailureKind.DeviceBusy, busy.FailureKind);
		Assert.Single(rig.Echo.Connects);
	}

	/// <summary>
	/// Verifies that disposal gives the slot back, so the next open succeeds, and that a connection that fails to close does not make the disposal throw.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task DisposeAsync_WithAConnectionThatFailsToClose_GivesTheSlotBackAndDoesNotThrow()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		rig.Echo.OnClose = static () => throw new InvalidOperationException("close failed");
		DeviceEndpointLease lease = await rig.OpenAsync();

		// Act
		await lease.DisposeAsync();
		rig.Echo.OnClose = null;
		await using DeviceEndpointLease next = await rig.OpenAsync();

		// Assert
		Assert.Equal(1, rig.Leases.Releases);
		Assert.Equal(1, rig.Echo.Connections[0].Disposals);
	}

	/// <summary>
	/// Verifies that the protocols that declare the pool of the command-line sessions claim the bare identity with the session capacity of the device.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_InTheSessionGroup_ClaimsTheIdentityWithTheSessionCapacity()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		rig.Options.MaxConcurrentSessionsPerDevice = 3;
		DeviceEndpointDescriptor descriptor = new() { Key = "echo", DefaultPort = 7, AcceptedSecrets = TransportSecretKinds.Token, LeaseGroup = EndpointLeaseGroups.Session };

		// Act
		await using DeviceEndpointLease lease = await rig.OpenAsync(rig.Echo.Request(descriptor: descriptor));

		// Assert
		DeviceLeaseRequest claim = Assert.Single(rig.Leases.Requests);
		Assert.Equal("h.example.com:7", claim.Key);
		Assert.Equal(3, claim.Capacity);
		Assert.Equal("h.example.com:7", lease.Endpoint.PoolKey);
	}

	/// <summary>
	/// Verifies that two protocols of one device have capacities of their own, and that they share one when they name the same group.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_ForTwoProtocolsOfOneDevice_SharesACapacityOnlyWithinAGroup()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		DeviceEndpointDescriptor mirror = LoopbackEchoEndpoint.Descriptor("mirror");
		DeviceTarget device = new("h.example.com") { DeviceKey = "edge-1", Credentials = new DeviceCredentials { Token = LoopbackEchoEndpoint.TOKEN } };
		await using DeviceEndpointLease first = await rig.OpenAsync(rig.Echo.Request() with { Target = device });

		// Act
		await using DeviceEndpointLease second = await rig.OpenAsync(rig.Echo.Request(descriptor: mirror) with { Target = device });
		DeviceBusyException shared = await Assert.ThrowsAsync<DeviceBusyException>(() => rig.OpenAsync(rig.Echo.Request(descriptor: LoopbackEchoEndpoint.Descriptor("third")) with { Target = device, PoolGroup = "echo" }));

		// Assert
		Assert.Equal("edge-1#echo", first.Endpoint.PoolKey);
		Assert.Equal("edge-1#mirror", second.Endpoint.PoolKey);
		Assert.Equal(NetTillerFailureKind.DeviceBusy, shared.FailureKind);
	}

	/// <summary>
	/// Verifies that the port of the target wins over the port of the protocol, that the command-line port of the options plays no part, and that a device key is the identity.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_WithAPortAndADeviceKey_UsesThemAndNeverTheCommandLinePort()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		rig.Options.Port = 22;
		DeviceEndpointRequest request = rig.Echo.Request();

		// Act
		await using DeviceEndpointLease other = await rig.OpenAsync(request with { Target = request.Target with { Port = 830 } });
		await using DeviceEndpointLease keyed = await rig.OpenAsync(request with { Target = request.Target with { DeviceKey = " edge-7 ", DeviceType = "vyos" } });

		// Assert
		Assert.Equal(830, other.Endpoint.Port);
		Assert.Equal("h.example.com:830", other.Identity);
		Assert.Equal(7, keyed.Endpoint.Port);
		Assert.Equal("edge-7", keyed.Identity);
		Assert.Equal("edge-7", keyed.Endpoint.DeviceKey);
		Assert.Equal("vyos", keyed.Endpoint.DeviceType);
	}

	/// <summary>
	/// Verifies that a request that asks to continue when the lease store cannot be reached asks its coordinator for that.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_WithFailOpenAsked_ClaimsWithTheFailOpenPolicy()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();

		// Act
		await using DeviceEndpointLease lease = await rig.OpenAsync(rig.Echo.Request() with { FailOpenOnLeaseStoreFailure = true });

		// Assert
		Assert.Equal(DeviceLeaseFailurePolicy.FailOpen, Assert.Single(rig.Leases.Requests).FailurePolicy);
	}

	/// <summary>
	/// Verifies that a protocol that needs a user name is refused without one, before anything connects or takes a slot.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_WithoutARequiredUserName_FailsBeforeAnythingConnects()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		DeviceEndpointDescriptor descriptor = new() { Key = "echo", DefaultPort = 7, RequiresUsername = true };

		// Act
		DeviceAuthenticationException refusal = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => rig.OpenAsync(rig.Echo.Request(descriptor: descriptor, credentials: new DeviceCredentials(" "))));

		// Assert
		Assert.StartsWith("The device user name is not configured.", refusal.Message, StringComparison.Ordinal);
		Assert.Empty(rig.Echo.Connects);
		Assert.Empty(rig.Leases.Requests);
	}

	/// <summary>
	/// Verifies that a protocol that accepts a kind of secret is refused without one, before anything connects or takes a slot.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_WithoutARequiredSecret_FailsBeforeAnythingConnects()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();

		// Act
		DeviceAuthenticationException refusal = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => rig.OpenAsync(rig.Echo.Request(credentials: new DeviceCredentials("netops"))));

		// Assert
		Assert.Equal(EndpointLeaseOpener.SECRET_REQUIRED_MESSAGE, refusal.Message);
		Assert.Empty(rig.Echo.Connects);
		Assert.Empty(rig.Leases.Requests);
	}

	/// <summary>
	/// Verifies that a secret of a kind that the protocol does not accept is refused instead of being ignored.
	/// </summary>
	/// <param name="kind">The secret that the credentials hold besides the token.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("password")]
	[InlineData("private-key")]
	[InlineData("certificate")]
	[InlineData("certificate-key")]
	public async Task OpenAsync_WithASecretOfAnotherKind_FailsBeforeAnythingConnects(string kind)
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		DeviceCredentials token = new() { Token = LoopbackEchoEndpoint.TOKEN };
		DeviceCredentials credentials = kind switch
		{
			"password" => token with { Password = "not-accepted" },
			"private-key" => token with { PrivateKey = "not-accepted" },
			"certificate" => token with { ClientCertificatePem = "not-accepted" },
			_ => token with { ClientCertificateKeyPem = "not-accepted" },
		};

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.OpenAsync(rig.Echo.Request(credentials: credentials)));

		// Assert
		Assert.Equal(EndpointLeaseOpener.SECRET_REFUSED_MESSAGE, refusal.Message);
		Assert.DoesNotContain("not-accepted", refusal.Message, StringComparison.Ordinal);
		Assert.Empty(rig.Echo.Connects);
		Assert.Empty(rig.Leases.Requests);
	}

	/// <summary>
	/// Verifies that a protocol that accepts no kind of secret is given what the caller has, with nothing required.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_ForAProtocolWithoutSecretKinds_RequiresNothing()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		DeviceEndpointDescriptor descriptor = new() { Key = "echo", DefaultPort = 7 };
		DeviceCredentials community = new() { Additional = new Dictionary<string, string> { ["community"] = "public-fake" } };

		// Act
		await using DeviceEndpointLease lease = await rig.OpenAsync(rig.Echo.Request(descriptor: descriptor, credentials: community));

		// Assert
		Assert.Equal("public-fake", Assert.Single(rig.Echo.Connects).Credentials.Additional!["community"]);
	}

	/// <summary>
	/// Verifies that a secret reference is decoded for the delegate, and that a refused call does not ask the decoder.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_WithASecretReference_DecodesItAfterTheCheck()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		RecordingSecretDecoder decoder = RecordingSecretDecoder.Fixed("vault", "decoded-fake");
		rig.Decoders = SecretDecoders.Create([decoder]);
		DeviceCredentials reference = new() { Token = "secret:vault:echo/token" };

		// Act
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.OpenAsync(rig.Echo.Request(credentials: reference with { Password = "secret:vault:echo/password" })));
		int asked = decoder.Calls;
		await using DeviceEndpointLease lease = await rig.OpenAsync(rig.Echo.Request(credentials: reference));

		// Assert
		Assert.Equal(0, asked);
		Assert.Equal("decoded-fake", Assert.Single(rig.Echo.Connects).Credentials.Token);
	}

	/// <summary>
	/// Verifies that a target without credentials gets those of the credential provider, and those of the options when there is no provider or it has none.
	/// </summary>
	/// <param name="provider">Whether the domain has a provider, and whether it answers.</param>
	/// <param name="expected">The password that the delegate is given.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("answers", "provider-fake")]
	[InlineData("has-none", "options-fake")]
	[InlineData("absent", "options-fake")]
	public async Task OpenAsync_WithoutCredentialsOnTheTarget_TakesThemFromTheDomain(string provider, string expected)
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		rig.Options.Username = "netops";
		rig.Options.Password = "options-fake";
		rig.Credentials = provider switch
		{
			"answers" => new RecordingCredentialProvider(new DeviceCredentials("netops", "provider-fake")),
			"has-none" => new RecordingCredentialProvider(null),
			_ => null,
		};
		DeviceEndpointDescriptor descriptor = new() { Key = "echo", DefaultPort = 7, RequiresUsername = true, AcceptedSecrets = TransportSecretKinds.Password };
		DeviceEndpointRequest request = rig.Echo.Request(descriptor: descriptor);

		// Act
		await using DeviceEndpointLease lease = await rig.OpenAsync(request with { Target = new DeviceTarget("h.example.com") });

		// Assert
		DeviceCredentials given = Assert.Single(rig.Echo.Connects).Credentials;
		Assert.Equal("netops", given.Username);
		Assert.Equal(expected, given.Password);
	}

	/// <summary>
	/// Verifies that a request that is not valid, and a protocol description that is not valid, are refused before anything happens.
	/// </summary>
	/// <param name="what">What is wrong.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("host")]
	[InlineData("descriptor")]
	public async Task OpenAsync_WithARequestThatIsNotValid_ThrowsBeforeAnythingHappens(string what)
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		DeviceEndpointRequest request = what == "host"
			? rig.Echo.Request(host: " ")
			: rig.Echo.Request(descriptor: new DeviceEndpointDescriptor { Key = "Not A Key", DefaultPort = 7 });

		// Act
		ArgumentException refusal = await Assert.ThrowsAsync<ArgumentException>(() => rig.OpenAsync(request));

		// Assert
		Assert.StartsWith(EndpointLeaseOpener.NOT_VALID_MESSAGE, refusal.Message, StringComparison.Ordinal);
		Assert.Empty(rig.Leases.Requests);
		Assert.Empty(rig.Echo.Connects);
	}

	/// <summary>
	/// Verifies that an endpoint needs a device type, from the target or the options, as a command-line call does.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_WithoutADeviceType_IsRefused()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		rig.Options.DeviceType = null;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => rig.OpenAsync());

		// Assert
		Assert.StartsWith("The device type is not configured.", refusal.Message, StringComparison.Ordinal);
		Assert.Empty(rig.Leases.Requests);
	}

	/// <summary>
	/// Verifies that a call that is already cancelled does nothing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_WithACancelledToken_TakesNoSlot()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		using CancellationTokenSource cancelled = new();
		await cancelled.CancelAsync();

		// Act and Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => rig.OpenAsync(cancellationToken: cancelled.Token));
		Assert.Empty(rig.Leases.Requests);
	}

	/// <summary>
	/// Verifies that a connect that fails gives the slot back and reaches the caller as it was thrown.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_WhenTheConnectFails_GivesTheSlotBackAndRethrows()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		DeviceConnectionException failure = new("refused");
		rig.Echo.FailNext(failure);

		// Act
		DeviceConnectionException thrown = await Assert.ThrowsAsync<DeviceConnectionException>(() => rig.OpenAsync());
		await using DeviceEndpointLease next = await rig.OpenAsync();

		// Assert
		Assert.Same(failure, thrown);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that a delegate that returns no connection, or no description, is refused and leaves neither a slot nor a connection behind.
	/// </summary>
	/// <param name="what">What the delegate leaves out.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("everything")]
	[InlineData("connection")]
	[InlineData("info")]
	public async Task OpenAsync_WhenTheDelegateReturnsNoConnection_GivesTheSlotBack(string what)
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		LoopbackEchoConnection orphan = new(rig.Echo);
		rig.Echo.Answer = () => what switch
		{
			"everything" => null!,
			"connection" => new DeviceEndpointConnection(null!, new DeviceEndpointInfo()),
			_ => new DeviceEndpointConnection(orphan, null!),
		};

		// Act
		InvalidOperationException refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => rig.OpenAsync());

		// Assert
		Assert.Equal(EndpointLeaseOpener.NO_CONNECTION_MESSAGE, refusal.Message);
		Assert.Equal(1, rig.Leases.Releases);
		Assert.Equal(what == "info" ? 1 : 0, orphan.Disposals);
	}

	/// <summary>
	/// Verifies that the lease of a session that redacts its output hands out no facility, as the command-line lease does, and that it does without the redaction.
	/// </summary>
	/// <param name="redact">Whether the output is redacted.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task GetCapabilityAsync_OnAnOpenedLease_IsRefusedWhileTheOutputIsRedacted(bool redact)
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		rig.Options.RedactCommandOutput = redact;
		int asked = 0;
		rig.Capabilities.Add<OtherFacility>(new DelegateProvider<OtherFacility>((_, _) =>
		{
			asked++;
			return ValueTask.FromResult<OtherFacility?>(new OtherFacility());
		}));
		await using DeviceEndpointLease lease = await rig.OpenAsync();

		// Act
		Exception? refusal = await Record.ExceptionAsync(async () => await lease.GetCapabilityAsync<OtherFacility>(Ct));

		// Assert
		if (redact)
		{
			Assert.Equal(DeviceEndpointLease.CAPABILITIES_REFUSED_MESSAGE, Assert.IsType<DeviceUnsupportedException>(refusal).Message);
			Assert.Equal(0, asked);
		}
		else
		{
			Assert.Null(refusal);
			Assert.Equal(1, asked);
		}
	}

	/// <summary>
	/// Verifies that a protocol carried on a channel is given the channel provider of a connection without a shell to its own port, signed in with the credentials of the call, and that the end of the lease closes the connection of the protocol before that connection.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_ForAChannelCarrier_GivesTheChannelsOfAConnectionWithoutAShell()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		DeviceEndpointDescriptor descriptor = Carried();
		DeviceCredentials credentials = new("netops", "carrier-fake");

		// Act
		DeviceEndpointLease lease = await rig.OpenAsync(rig.Echo.Request(descriptor: descriptor, credentials: credentials));
		IDeviceChannelProvider? held = await lease.GetCapabilityAsync<IDeviceChannelProvider>(Ct);
		await lease.DisposeAsync();

		// Assert
		DeviceTransportRequest carrier = Assert.Single(rig.Carriers.Requests);
		Assert.False(carrier.OpenShell);
		Assert.Equal("h.example.com", carrier.Host);
		Assert.Equal(830, carrier.Port);
		Assert.Equal("netops", carrier.Username);
		Assert.Equal("carrier-fake", carrier.Password);
		Assert.Null(carrier.PrivateKeyPath);
		Assert.Same(rig.Channels, Assert.Single(rig.Echo.Connects).Channels);
		Assert.Same(rig.Channels, held);
		Assert.Equal(["connection", "transport"], rig.Echo.Closed);
		Assert.Empty(rig.Logger.Entries);
	}

	/// <summary>
	/// Verifies that the key file of the options signs a carried protocol in when the credentials are those of the options.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_ForAChannelCarrierWithTheKeyFileOfTheOptions_PassesItToTheConnection()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		rig.Options.Username = "netops";
		rig.Options.PrivateKeyPath = "/keys/id_fake";
		DeviceEndpointRequest request = rig.Echo.Request(descriptor: Carried());

		// Act
		await using DeviceEndpointLease lease = await rig.OpenAsync(request with { Target = new DeviceTarget("h.example.com") });

		// Assert
		Assert.Equal("/keys/id_fake", Assert.Single(rig.Carriers.Requests).PrivateKeyPath);
	}

	/// <summary>
	/// Verifies that a carried protocol in a domain that offers no channel is given none, and that this is reported once at Warning.
	/// </summary>
	/// <param name="domain">Why there is no channel.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("no-session-protocol")]
	[InlineData("needs-a-shell")]
	[InlineData("replaced-session-factory")]
	[InlineData("no-channel-provider")]
	public async Task OpenAsync_ForAChannelCarrierWithoutAChannel_GivesNoneAndWarnsOnce(string domain)
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		switch (domain)
		{
			case "no-session-protocol":
				rig.Transport = null;
				break;
			case "needs-a-shell":
				rig.Transport = TransportDescriptor.ForSshLike() with { SupportsShelllessConnection = false };
				break;
			case "replaced-session-factory":
				rig.Sessions = new FakeDeviceSessionFactory(static _ => throw new NotSupportedException());
				break;
			default:
				rig.Channels = null;
				break;
		}

		DeviceEndpointRequest request = rig.Echo.Request(descriptor: Carried(), credentials: new DeviceCredentials("netops", "carrier-fake"));

		// Act
		DeviceEndpointLease first = await rig.OpenAsync(request);
		await first.DisposeAsync();
		await using DeviceEndpointLease second = await rig.OpenAsync(request);

		// Assert
		Assert.All(rig.Echo.Connects, static context => Assert.Null(context.Channels));
		CapturedLog warning = Assert.Single(rig.Logger.Entries);
		Assert.Equal(LogLevel.Warning, warning.Level);
		Assert.Equal(NetTillerLogEvents.Lease.ENDPOINT_CHANNEL_UNAVAILABLE, warning.EventId.Id);
		Assert.DoesNotContain("h.example.com", warning.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("netops", warning.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an opener with none of the optional services opens and closes a carried protocol, whose delegate is given a logger that drops everything.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_WithoutOptionalServices_OpensAndCloses()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		await using EndpointLeaseOpener opener = new(
			rig.Options,
			rig.Pools,
			AllDrivers.Registry,
			rig.Sessions,
			rig.Leases,
			new IdleSessionRegistry(),
			rig.Telemetry,
			rig.Time,
			SingleAttemptConnectRetryPolicy.Instance,
			transport: rig.Transport);

		// Act
		DeviceEndpointLease lease = await opener.OpenAsync(rig.Echo.Request(descriptor: Carried(), credentials: new DeviceCredentials("netops", "carrier-fake")), Ct);
		await lease.DisposeAsync();

		// Assert
		DeviceEndpointConnectContext context = Assert.Single(rig.Echo.Connects);
		Assert.Null(context.Channels);
		Assert.Same(NullLogger.Instance, context.Logger);
		Assert.Equal(["connection", "transport"], rig.Echo.Closed);
	}

	/// <summary>
	/// Verifies that a connect that fails on a carried protocol closes the connection that carries it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_WhenACarriedConnectFails_ClosesTheCarrier()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		rig.Echo.FailNext(new DeviceConnectionException("refused"));

		// Act
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => rig.OpenAsync(rig.Echo.Request(descriptor: Carried(), credentials: new DeviceCredentials("netops", "carrier-fake"))));

		// Assert
		Assert.Equal(["transport"], rig.Echo.Closed);
		Assert.Equal(1, rig.Leases.Releases);
	}

	/// <summary>
	/// Verifies that a lease that the coordinator loses closes its connection and its carrier, that it cannot be used afterwards, and that the loss is reported.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task OpenAsync_WhenTheLeaseIsLost_CutsTheConnectionAndReportsIt()
	{
		// Arrange
		await using EndpointLeaseOpenerRig rig = new();
		LosableLeaseCoordinator coordinator = new(new InProcessDeviceLeaseCoordinator(rig.Time));
		rig.Coordinator = coordinator;
		await using DeviceEndpointLease lease = await rig.OpenAsync(rig.Echo.Request(descriptor: Carried(), credentials: new DeviceCredentials("netops", "carrier-fake")));

		// Act
		coordinator.Lose();
		DeviceConnectionException lost = Assert.Throws<DeviceConnectionException>(() => lease.Connection<LoopbackEchoConnection>());
		await lease.DisposeAsync();

		// Assert
		Assert.Equal(DeviceSessionLease.LOST_MESSAGE, lost.Message);
		Assert.True(lease.LostToken.IsCancellationRequested);
		Assert.Equal(["connection", "transport"], rig.Echo.Closed);
		Assert.Equal(NetTillerLogEvents.Lease.LEASE_LOST, Assert.Single(rig.Logger.Entries).EventId.Id);
	}

	private static DeviceEndpointDescriptor Carried() => new()
	{
		Key = "echo",
		DefaultPort = 830,
		Carrier = EndpointCarrier.Channel,
		CarrierService = "echo",
		AcceptedSecrets = TransportSecretKinds.Password | TransportSecretKinds.PrivateKey,
		RequiresUsername = true,
	};
}
