// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Policy.Doubles;

using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Policy;

/// <summary>Bounds on connections, sources and the settings that set them.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RateLimitTests : IDisposable
{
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

	[Theory]
	[InlineData(nameof(SshServerDefenceOptions.MaximumNewConnectionsPerSecond), 0)]
	[InlineData(nameof(SshServerDefenceOptions.MaximumNewConnectionsPerSecond), -1)]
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

	private static void Set(SshServerDefenceOptions options, string setting, int value)
	{
		switch (setting)
		{
			case nameof(SshServerDefenceOptions.MaximumNewConnectionsPerSecond):
				options.MaximumNewConnectionsPerSecond = value;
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
