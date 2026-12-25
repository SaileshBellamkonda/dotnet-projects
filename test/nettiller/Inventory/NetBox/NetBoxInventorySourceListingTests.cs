// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.NetTiller.Testing;

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// What holds for a whole listing: its time limit, and that the token stays out of every log and failure.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetBoxInventorySourceListingTests : IDisposable
{
	private readonly StubNetBoxServer _server = new();

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	public void Dispose() => _server.Dispose();

	// Each collection stays within the limit on its own; the two together do not.
	[Theory]
	[InlineData(3, false)]
	[InlineData(2, true)]
	public async Task ListDetailedAsync_CollectionsThatTogetherPassTheListTimeout_Fail(int minutes, bool listed)
	{
		_server.Devices = _ => Slow(minutes, "devices-page-2.json");
		_server.DeviceTypes = () => Slow(minutes, "device-types.json");
		using NetBoxInventorySource source = Create();

		Task<InventoryListing> listing = source.ListDetailedAsync(Ct);

		if (listed)
		{
			// The page holds three devices, none of which can be listed; that they are reported shows that the listing was read.
			Assert.Equal(3, (await listing).SkippedDevices.Count);
			return;
		}

		TimeoutException failure = await Assert.ThrowsAsync<TimeoutException>(() => listing);
		Assert.Null(failure.InnerException);
	}

	[Fact]
	public async Task ListDetailedAsync_CancelledByTheCaller_IsCancelledAndNotTimedOut()
	{
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		_server.DeviceTypes = () =>
		{
			caller.Cancel();
			return StubNetBoxServer.Fixture("device-types.json");
		};
		using NetBoxInventorySource source = Create();

		OperationCanceledException failure = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => source.ListDetailedAsync(caller.Token));

		Assert.Equal(caller.Token, failure.CancellationToken);
	}

	[Theory]
	[InlineData(HttpStatusCode.OK)]
	[InlineData(HttpStatusCode.Unauthorized)]
	[InlineData(HttpStatusCode.InternalServerError)]
	public async Task ListDetailedAsync_ServerThatRepeatsTheToken_PutsItInNoLogOrFailure(HttpStatusCode status)
	{
		// The server says the token back in a body that is no page, and in the reason of the failure.
		ListLogger<NetBoxInventorySource> logger = new();
		_server.Devices = _ => StubNetBoxServer.Json($"{{\"detail\":\"{NetBoxTestData.TOKEN}\"}}", status);
		using NetBoxInventorySource source = new(NetBoxTestData.Options(), _server, _time, logger);

		Exception failure = await Assert.ThrowsAnyAsync<Exception>(() => source.ListDetailedAsync(Ct));

		Assert.DoesNotContain("secret-token", failure.ToString(), StringComparison.Ordinal);
		Assert.All(logger.Entries, static entry => Assert.DoesNotContain("secret-token", entry.Text, StringComparison.Ordinal));
	}

	[Fact]
	public async Task ListDetailedAsync_TokenProviderThatFails_PutsNothingOfItInTheFailure()
	{
		using NetBoxInventorySource source = Create(static options =>
		{
			options.Token = null;
			options.TokenProvider = static _ => throw new InvalidDataException("vault said " + NetBoxTestData.TOKEN);
		});

		Exception failure = await Assert.ThrowsAnyAsync<Exception>(() => source.ListDetailedAsync(Ct));

		Assert.DoesNotContain("secret-token", failure.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public async Task ListDetailedAsync_ListingWithWarnings_LogsNoToken()
	{
		ListLogger<NetBoxInventorySource> logger = new();
		using NetBoxInventorySource source = new(NetBoxTestData.Options(static options => options.PlatformMap.Clear()), _server, _time, logger);

		_ = await source.ListDetailedAsync(Ct);

		Assert.NotEmpty(logger.Entries);
		Assert.All(logger.Entries, static entry => Assert.DoesNotContain("secret-token", entry.Text, StringComparison.Ordinal));
	}

	private NetBoxInventorySource Create(Action<NetBoxInventoryOptions>? configure = null) =>
		new(
			NetBoxTestData.Options(options =>
			{
				// The limit of one request is not what these tests are about.
				options.Timeout = TimeSpan.FromHours(1);
				configure?.Invoke(options);
			}),
			_server,
			_time);

	private HttpResponseMessage Slow(int minutes, string fixture)
	{
		_time.Advance(TimeSpan.FromMinutes(minutes));
		return StubNetBoxServer.Fixture(fixture);
	}
}
