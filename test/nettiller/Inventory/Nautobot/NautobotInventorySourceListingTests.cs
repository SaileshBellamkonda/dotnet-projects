// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// What holds for a whole listing: the token stays out of every log and failure.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NautobotInventorySourceListingTests : IDisposable
{
	private readonly StubNautobotServer _server = new();

	private readonly ListLogger<NautobotInventorySource> _logger = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	public void Dispose() => _server.Dispose();

	[Theory]
	[InlineData(HttpStatusCode.OK)]
	[InlineData(HttpStatusCode.Unauthorized)]
	[InlineData(HttpStatusCode.InternalServerError)]
	public async Task ListDetailedAsync_ServerThatRepeatsTheToken_PutsItInNoLogOrFailure(HttpStatusCode status)
	{
		// The server says the token back in a body that is no page, and in the reason of the failure.
		_server.DeviceTypes = () => StubNautobotServer.Json($"{{\"detail\":\"{NautobotTestData.TOKEN}\"}}", status);
		using NautobotInventorySource source = new(NautobotTestData.Options(), _server, logger: _logger);

		Exception failure = await Assert.ThrowsAnyAsync<Exception>(() => source.ListDetailedAsync(Ct));

		Assert.DoesNotContain("secret-token", failure.ToString(), StringComparison.Ordinal);
		Assert.All(_logger.Entries, static entry => Assert.DoesNotContain("secret-token", entry.Text, StringComparison.Ordinal));
	}

	[Fact]
	public async Task ListDetailedAsync_TokenProviderThatFails_PutsNothingOfItInTheFailure()
	{
		using NautobotInventorySource source = new(
			NautobotTestData.Options(static options =>
			{
				options.Token = null;
				options.TokenProvider = static _ => throw new InvalidDataException("vault said " + NautobotTestData.TOKEN);
			}),
			_server,
			logger: _logger);

		Exception failure = await Assert.ThrowsAnyAsync<Exception>(() => source.ListDetailedAsync(Ct));

		Assert.DoesNotContain("secret-token", failure.ToString(), StringComparison.Ordinal);
		Assert.Empty(_server.Requests);
	}

	// A token of a vault is asked for at each request, so a rotated one is taken.
	[Fact]
	public async Task ListDetailedAsync_TokenProvider_GivesTheTokenOfEveryRequest()
	{
		int asked = 0;
		using NautobotInventorySource source = new(
			NautobotTestData.Options(options =>
			{
				options.Token = null;
				options.TokenProvider = _ => ValueTask.FromResult("token" + (++asked).ToString(CultureInfo.InvariantCulture));
			}),
			_server);

		_ = await source.ListDetailedAsync(Ct);

		Assert.Equal(["Token token1", "Token token2", "Token token3"], _server.Authorizations);
	}

	[Fact]
	public async Task ListDetailedAsync_ListingWithWarnings_LogsNoToken()
	{
		using NautobotInventorySource source = new(NautobotTestData.Options(), _server, logger: _logger);

		_ = await source.ListDetailedAsync(Ct);

		Assert.NotEmpty(_logger.Entries);
		Assert.All(_logger.Entries, static entry => Assert.DoesNotContain("secret-token", entry.Text, StringComparison.Ordinal));
	}
}
