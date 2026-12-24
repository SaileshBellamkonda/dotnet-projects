// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Connections;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectionValueTests
{
	[Fact]
	public void AccessToken_AsText_HoldsNoToken()
	{
		ConnectionAccessToken token = new("marker-token", new DateTimeOffset(2030, 1, 2, 3, 4, 5, TimeSpan.Zero));

		Assert.DoesNotContain("marker-token", token.ToString(), StringComparison.Ordinal);
		Assert.Contains("ExpiresAt", token.ToString(), StringComparison.Ordinal);
	}

	[Fact]
	public void GuardedType_KeepsACopyOfThePrefixes()
	{
		string[] prefixes = ["Ssh/"];
		GuardedConnectionType guarded = new("ssh", prefixes);

		prefixes[0] = "Http/";

		Assert.Equal(["Ssh/"], guarded.OwnerStepPrefixes);
		Assert.Throws<NotSupportedException>(() => ((IList<string>)guarded.OwnerStepPrefixes)[0] = "Http/");
	}

	[Fact]
	public void PagedRequest_KeepsAReadOnlyCopyOfTheHeaders()
	{
		Dictionary<string, string> headers = new() { ["Accept"] = "application/json" };
		PagedRequest request = new() { Path = "items", Style = PagingStyle.Offset, Headers = headers };

		headers["Accept"] = "text/plain";

		Assert.Equal("application/json", request.Headers["accept"]);
		Assert.Throws<NotSupportedException>(() => ((IDictionary<string, string>)request.Headers).Clear());
	}

	[Fact]
	public void PagedResult_KeepsAReadOnlyCopyOfTheItems()
	{
		List<JsonElement> items = [default];
		PagedResult result = new() { Items = items };

		items.Clear();

		_ = Assert.Single(result.Items);
		Assert.Throws<NotSupportedException>(() => ((IList<JsonElement>)result.Items).Clear());
	}
}
