// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ssh.Server.Policy.Doubles;

using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>Bounds on connections, sources and the settings that set them.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RateLimitTests : IDisposable
{
	private const string RELAY = "192.0.2.1";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public RateLimitTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-DEFENCE-002")]
	public async Task NewConnectionsOverTheRate_AreRefusedBeforeKeyExchange()
	{
		ManualTimeProvider time = new();
		await using PolicyServer server = await PolicyServer.StartAsync(
			Token,
			static builder => builder.UpdateDefenceOptions(PolicyServer.OWNER, static options =>
			{
				options.MaximumUnauthenticatedConnections = 1000;
				options.MaximumUnauthenticatedPerSource = 1000;
				options.MaximumNewConnectionsPerSecondPerSource = 1000;
			}),
			time);
		List<InMemoryCarrier> served = [];

		for (int index = 0; index < 100; index++)
		{
			InMemoryCarrier carrier = server.Listener.Connect();
			served.Add(carrier);
			Assert.Equal(SshMessageNumbers.KEXINIT, await Waiting.FirstMessageAsync(carrier, Token));
		}

		await using InMemoryCarrier refused = server.Listener.Connect();
		Assert.Equal(SshDisconnectReason.TooManyConnections, await Waiting.RefusalAsync(refused, Token));
		await Waiting.UntilAsync(
			() => server.Audit.Events.Any(static record => record.Outcome == SshAuditOutcome.Denied && record.DisconnectReason == SshDisconnectReason.TooManyConnections),
			Token);

		foreach (InMemoryCarrier carrier in served)
		{
			await carrier.DisposeAsync();
		}
	}

	[Fact]
	[Trait("Case", "TC-DEFENCE-003")]
	public Task UnauthenticatedConnectionsOfOneSource_AreCapped() =>
		AssertEleventhRefusedAsync(static _ => "192.0.2.7", other: "192.0.2.8");

	[Fact]
	[Trait("Case", "TC-DEFENCE-004")]
	public Task IPv6Addresses_OfOnePrefixCountAsOneSource() =>
		AssertEleventhRefusedAsync(static index => $"2001:db8:0:1::{index + 1:x}", other: "2001:db8:0:2::1");

	// The clock stands still, so every connection of a test falls in one second.
	[Theory]
	[InlineData("192.0.2.7", "192.0.2.7", "192.0.2.8")]
	[InlineData("2001:db8:0:1::1", "2001:db8:0:1::2", "2001:db8:0:2::1")]
	[Trait("Case", "TC-DEFENCE-002")]
	public async Task OneSourceOverItsRate_IsRefusedAndTakesNothingFromOthers(string source, string alike, string other)
	{
		ManualTimeProvider time = new();
		await using PolicyServer server = await PolicyServer.StartAsync(Token, static builder => ManyAtOnce(builder), time);
		await using Served served = new();

		for (int index = 0; index < 20; index++)
		{
			await served.ConnectAsync(server.Listener.Connect(source), Token);
		}

		// More than the rate of all sources: were they counted against it, nobody else would be served.
		for (int index = 0; index < 120; index++)
		{
			await AssertTooManyAsync(server.Listener.Connect(index % 2 == 0 ? source : alike));
		}

		for (int index = 0; index < 80; index++)
		{
			await served.ConnectAsync(server.Listener.Connect(index < 20 ? other : $"198.51.100.{index / 20}"), Token);
		}

		await AssertTooManyAsync(server.Listener.Connect("203.0.113.1"));
		await Waiting.UntilAsync(
			() => server.Audit.Events.Any(static record => record.Type == SshAuditEventTypes.CONNECTION
				&& record.DisconnectReason == SshDisconnectReason.TooManyConnections),
			Token);
		time.Advance(TimeSpan.FromSeconds(1));
		await served.ConnectAsync(server.Listener.Connect(source), Token);
	}

	// Behind a trusted relay the source is the address the relay names, not the relay.
	[Fact]
	[Trait("Case", "TC-DEFENCE-002")]
	public async Task RelayedSourceOverItsRate_IsRefusedByItsOwnAddressAndTakesNothingFromOthers()
	{
		ManualTimeProvider time = new();
		await using PolicyServer server = await StartBehindRelayAsync(time);
		await using Served served = new();

		for (int index = 0; index < 20; index++)
		{
			await served.ConnectAsync(await RelayedAsync(server, "203.0.113.9"), Token);
		}

		for (int index = 0; index < 120; index++)
		{
			await AssertTooManyAsync(await RelayedAsync(server, "203.0.113.9"));
		}

		for (int index = 0; index < 80; index++)
		{
			await served.ConnectAsync(await RelayedAsync(server, $"198.51.100.{index / 20}"), Token);
		}

		// Recorded as the refusals at the accept are: a flood makes no more than a few events, with the rest counted.
		IPAddress source = IPAddress.Parse("203.0.113.9");
		Func<SshAuditEvent, bool> refused = record => record.DisconnectReason == SshDisconnectReason.TooManyConnections
			&& record.RemoteEndPoint is IPEndPoint end && end.Address.Equals(source);
		await Waiting.UntilAsync(() => server.Audit.Events.Any(refused), Token);
		Assert.InRange(server.Audit.Events.Count(refused), 1, 10);
	}

	// A client that holds its header back until the second has passed is still counted when it is named.
	[Fact]
	[Trait("Case", "TC-DEFENCE-002")]
	public async Task RelayedSourceThatNamesItselfLate_IsCountedWhenItDoes()
	{
		ManualTimeProvider time = new();
		await using PolicyServer server = await StartBehindRelayAsync(time);
		await using Served served = new();
		List<InMemoryCarrier> late = [];

		for (int index = 0; index < 25; index++)
		{
			late.Add(server.Listener.Connect(RELAY));
		}

		await served.ConnectAsync(await RelayedAsync(server, "192.0.2.200"), Token);
		time.Advance(TimeSpan.FromSeconds(2));

		foreach (InMemoryCarrier carrier in late.Take(20))
		{
			await carrier.Stream.WriteAsync(Header("203.0.113.9"), Token);
			await served.ConnectAsync(carrier, Token);
		}

		foreach (InMemoryCarrier carrier in late.Skip(20))
		{
			await carrier.Stream.WriteAsync(Header("203.0.113.9"), Token);
			await AssertTooManyAsync(carrier);
		}
	}

	[Theory]
	[InlineData(nameof(SshServerDefenceOptions.MaximumNewConnectionsPerSecond), 0)]
	[InlineData(nameof(SshServerDefenceOptions.MaximumNewConnectionsPerSecond), -1)]
	[InlineData(nameof(SshServerDefenceOptions.MaximumNewConnectionsPerSecondPerSource), 0)]
	[InlineData(nameof(SshServerDefenceOptions.MaximumNewConnectionsPerSecondPerSource), -1)]
	[InlineData(nameof(SshServerDefenceOptions.MaximumUnauthenticatedConnections), 0)]
	[InlineData(nameof(SshServerDefenceOptions.MaximumUnauthenticatedPerSource), -1)]
	[InlineData(nameof(SshServerDefenceOptions.LockoutFailures), 0)]
	[InlineData(nameof(SshServerDefenceOptions.LockoutFailures), -1)]
	[InlineData(nameof(SshServerDefenceOptions.LockoutWindow), 0)]
	[InlineData(nameof(SshServerDefenceOptions.LockoutDuration), -1)]
	[InlineData(nameof(SshServerDefenceOptions.AccountFailureThreshold), 0)]
	[InlineData(nameof(SshServerDefenceOptions.MaximumTrackedEntries), -1)]
	[Trait("Case", "TC-DEFENCE-023")]
	public async Task LimitOutOfRange_StopsTheStartAndIsNamed(string setting, int value)
	{
		await using PolicyServer server = new(builder => builder.UpdateDefenceOptions(PolicyServer.OWNER, options => Set(options, setting, value)));

		OptionsValidationException error = await Assert.ThrowsAsync<OptionsValidationException>(() => server.StartServicesAsync(Token));

		Assert.Contains(error.Failures, text => text.Contains(setting, StringComparison.Ordinal));
	}

	// The connections that got their key exchange, kept open until the test ends.
	private sealed class Served : IAsyncDisposable
	{
		private readonly List<InMemoryCarrier> _carriers = [];

		public async Task ConnectAsync(InMemoryCarrier carrier, CancellationToken cancellationToken)
		{
			_carriers.Add(carrier);
			Assert.Equal(SshMessageNumbers.KEXINIT, await Waiting.FirstMessageAsync(carrier, cancellationToken));
		}

		public async ValueTask DisposeAsync()
		{
			foreach (InMemoryCarrier carrier in _carriers)
			{
				await carrier.DisposeAsync();
			}
		}
	}

	private static void Set(SshServerDefenceOptions options, string setting, int value)
	{
		switch (setting)
		{
			case nameof(SshServerDefenceOptions.MaximumNewConnectionsPerSecond):
				options.MaximumNewConnectionsPerSecond = value;
				break;
			case nameof(SshServerDefenceOptions.MaximumNewConnectionsPerSecondPerSource):
				options.MaximumNewConnectionsPerSecondPerSource = value;
				break;
			case nameof(SshServerDefenceOptions.MaximumUnauthenticatedConnections):
				options.MaximumUnauthenticatedConnections = value;
				break;
			case nameof(SshServerDefenceOptions.MaximumUnauthenticatedPerSource):
				options.MaximumUnauthenticatedPerSource = value;
				break;
			case nameof(SshServerDefenceOptions.LockoutFailures):
				options.LockoutFailures = value;
				break;
			case nameof(SshServerDefenceOptions.LockoutWindow):
				options.LockoutWindow = TimeSpan.FromMinutes(value);
				break;
			case nameof(SshServerDefenceOptions.LockoutDuration):
				options.LockoutDuration = TimeSpan.FromMinutes(value);
				break;
			case nameof(SshServerDefenceOptions.AccountFailureThreshold):
				options.AccountFailureThreshold = value;
				break;
			default:
				options.MaximumTrackedEntries = value;
				break;
		}
	}

	private static void ManyAtOnce(ISshServerBuilder builder) =>
		builder.UpdateDefenceOptions(PolicyServer.OWNER, static options =>
		{
			options.MaximumUnauthenticatedConnections = 1000;
			options.MaximumUnauthenticatedPerSource = 1000;
		});

	private Task<PolicyServer> StartBehindRelayAsync(TimeProvider time)
	{
		SshProxyProtocolOptions proxy = new();
		proxy.TrustedRelays.Add(IPNetwork.Parse(RELAY + "/32"));

		return PolicyServer.StartAsync(
			Token,
			builder =>
			{
				ManyAtOnce(builder);
				builder.ConfigureTransport(transport => transport.AddCarrierLayer(PolicyServer.OWNER, "proxy", new SshProxyProtocolCarrierLayer(proxy)));
			},
			time);
	}

	private static byte[] Header(string source) => Encoding.ASCII.GetBytes($"PROXY TCP4 {source} 127.0.0.1 50000 22\r\n");

	private async Task<InMemoryCarrier> RelayedAsync(PolicyServer server, string source)
	{
		InMemoryCarrier carrier = server.Listener.Connect(RELAY);
		await carrier.Stream.WriteAsync(Header(source), Token);

		return carrier;
	}

	private async Task AssertTooManyAsync(InMemoryCarrier carrier)
	{
		await using (carrier)
		{
			Assert.Equal(SshDisconnectReason.TooManyConnections, await Waiting.RefusalAsync(carrier, Token));
		}
	}

	private async Task AssertEleventhRefusedAsync(Func<int, string> source, string other)
	{
		await using PolicyServer server = await PolicyServer.StartAsync(Token);
		List<InMemoryCarrier> served = [];

		for (int index = 0; index < 10; index++)
		{
			InMemoryCarrier carrier = server.Listener.Connect(source(index));
			served.Add(carrier);
			Assert.Equal(SshMessageNumbers.KEXINIT, await Waiting.FirstMessageAsync(carrier, Token));
		}

		await using InMemoryCarrier refused = server.Listener.Connect(source(10));
		Assert.Equal(SshDisconnectReason.TooManyConnections, await Waiting.RefusalAsync(refused, Token));
		await using InMemoryCarrier elsewhere = server.Listener.Connect(other);
		Assert.Equal(SshMessageNumbers.KEXINIT, await Waiting.FirstMessageAsync(elsewhere, Token));

		foreach (InMemoryCarrier carrier in served)
		{
			await carrier.DisposeAsync();
		}
	}
}
