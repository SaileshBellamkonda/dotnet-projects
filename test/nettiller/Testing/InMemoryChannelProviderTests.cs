// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

#pragma warning disable GBNP0005 // The neutral channel contract is experimental; these tests are of its in-memory implementation.

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Tests <see cref="InMemoryChannelProvider"/>: what it hands to the server callback, the kinds it refuses, its channel budget and
/// the loss of its connection.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InMemoryChannelProviderTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	[Fact]
	public void ByDefault_EveryKindIsSupported()
	{
		DeviceChannelCapabilities capabilities = new InMemoryChannelProvider().Capabilities;

		Assert.True(capabilities is { SupportsCommand: true, SupportsService: true, SupportsForward: true, MaxConcurrentChannels: 8 });
	}

	[Fact]
	public async Task TheServerCallback_GetsTheRequestAndTheServerSide()
	{
		List<DeviceChannelRequest> requests = [];
		InMemoryChannelProvider provider = new((request, pair) =>
		{
			requests.Add(request);
			pair.ServerStream.Write("hello"u8);
			pair.Exit(0);
		});
		DeviceChannelRequest request = DeviceChannelRequest.ForCommand("show clock");

		await using IDeviceChannel channel = await provider.OpenAsync(request, Token);
		using StreamReader reader = new(channel.Stream, Encoding.UTF8, leaveOpen: true);

		Assert.Equal("hello", await reader.ReadToEndAsync(Token));
		Assert.Same(request, Assert.Single(requests));
		Assert.Equal(DeviceChannelKind.Command, channel.Kind);
	}

	[Fact]
	public async Task AChannelPastTheBudget_IsRefused_AndADisposedOneFreesItsPlace()
	{
		int opened = 0;
		InMemoryChannelProvider provider = new((_, _) => opened++) { Capabilities = new() { SupportsCommand = true, MaxConcurrentChannels = 1 } };

		IDeviceChannel first = await provider.OpenAsync(DeviceChannelRequest.ForCommand("one"), Token);
		_ = await Assert.ThrowsAsync<DeviceBusyException>(async () => await provider.OpenAsync(DeviceChannelRequest.ForCommand("two"), Token));
		Assert.Equal(1, opened);
		Assert.Equal(1, provider.OpenChannelCount);

		await first.DisposeAsync();
		await first.DisposeAsync();
		Assert.Equal(0, provider.OpenChannelCount);
		await using IDeviceChannel next = await provider.OpenAsync(DeviceChannelRequest.ForCommand("three"), Token);
		Assert.Equal(1, provider.OpenChannelCount);
	}

	[Theory]
	[InlineData(DeviceChannelKind.Command)]
	[InlineData(DeviceChannelKind.Service)]
	[InlineData(DeviceChannelKind.Forward)]
	public async Task AKindThatIsSwitchedOff_IsUnsupported(DeviceChannelKind kind)
	{
		InMemoryChannelProvider provider = new() { Capabilities = new() { MaxConcurrentChannels = 1 } };
		DeviceChannelRequest request = new() { Kind = kind, Value = "host:80" };

		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(async () => await provider.OpenAsync(request, Token));

		Assert.Equal(0, provider.OpenChannelCount);
	}

	[Fact]
	public async Task ARequestThatCannotBeOpened_IsRefused()
	{
		InMemoryChannelProvider provider = new();
		DeviceChannelRequest request = new() { Kind = DeviceChannelKind.Forward, Value = "no-port" };

		_ = await Assert.ThrowsAsync<ArgumentException>(async () => await provider.OpenAsync(request, Token));
		_ = await Assert.ThrowsAsync<ArgumentNullException>(async () => await provider.OpenAsync(null!, Token));
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await provider.OpenAsync(DeviceChannelRequest.ForCommand("x"), new CancellationToken(canceled: true)));
	}

	[Fact]
	public async Task TheLimitOfTheRequest_AppliesToItsChannel()
	{
		InMemoryChannelProvider provider = new((_, pair) => pair.ServerStream.Write("12345"u8));
		DeviceChannelRequest request = DeviceChannelRequest.ForCommand("flood") with { MaxBufferedBytes = 4 };

		await using IDeviceChannel channel = await provider.OpenAsync(request, Token);

		_ = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(async () => await channel.Stream.ReadExactlyAsync(new byte[8], Token));
	}

	[Fact]
	public async Task BytesSent_CountsWhatTheClientWrote()
	{
		InMemoryChannelProvider provider = new();
		await using IDeviceChannel channel = await provider.OpenAsync(DeviceChannelRequest.ForCommand("cat"), Token);

		await channel.Stream.WriteAsync(new byte[3], Token);

		Assert.Equal(3, provider.BytesSent);
	}

	[Fact]
	public async Task ACallbackThatThrows_LeavesNoChannelBehind()
	{
		InMemoryChannelProvider provider = new((_, _) => throw new InvalidOperationException("server"));

		_ = await Assert.ThrowsAsync<InvalidOperationException>(async () => await provider.OpenAsync(DeviceChannelRequest.ForCommand("x"), Token));

		Assert.Equal(0, provider.OpenChannelCount);
	}

	[Fact]
	public async Task AProviderWithoutAnyKind_MakesTheScenariosOfAChannelNotApplicable()
	{
		await using InMemoryChannelHarness harness = new(new DeviceChannelCapabilities { MaxConcurrentChannels = 3 });

		_ = await Assert.ThrowsAsync<ContractNotApplicableException>(
			() => DeviceChannelProviderContractScenarios.Find("Read_AtTheRemoteEnd_ReturnsZero").RunAsync(harness, Token));
		_ = Assert.Throws<ArgumentException>(() => DeviceChannelProviderContractScenarios.Find("no such scenario"));
	}

	[Fact]
	public async Task LosingTheConnection_FailsOpenChannelsAndLaterOpenings()
	{
		InMemoryChannelProvider provider = new();
		await using IDeviceChannel channel = await provider.OpenAsync(DeviceChannelRequest.ForCommand("cat"), Token);

		provider.LoseConnection();

		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await channel.Stream.ReadExactlyAsync(new byte[8], Token));
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await provider.OpenAsync(DeviceChannelRequest.ForCommand("cat"), Token));
	}
}
