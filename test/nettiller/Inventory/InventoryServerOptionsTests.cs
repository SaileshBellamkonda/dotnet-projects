// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// The settings that every server source shares: what is refused, and what the reader of the server is made with.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InventoryServerOptionsTests
{
	private const string SECRET = "Zq9Mark";

	// Each case breaks one setting of valid options; the name of the setting has to be in the message.
	private static readonly Dictionary<string, (Action<Sample> Change, string Setting)> _refused = new(StringComparer.Ordinal)
	{
		["name with a space"] = (static options => options.Name = SECRET + " east", "Name"),
		["no address"] = (static options => options.BaseAddress = null, "BaseAddress"),
		["http"] = (static options => options.BaseAddress = new Uri("http://zq9mark.example.net/"), "AllowInsecureHttp"),
		["user name"] = (static options => options.BaseAddress = new Uri("https://Zq9Mark@example.net/"), "BaseAddress"),
		["no token"] = (static options => options.Token = null, "TokenProvider"),
		["line break in token"] = (static options => options.Token = SECRET + "\r\nX: y", "Token"),
		["page size"] = (static options => options.PageSize = 0, "PageSize"),
		["entries"] = (static options => options.MaxEntries = 0, "MaxEntries"),
		["response bytes"] = (static options => options.MaxResponseBytes = 0, "MaxResponseBytes"),
		["listing bytes"] = (static options => options.MaxListingBytes = 0, "MaxListingBytes"),
		["timeout"] = (static options => options.Timeout = TimeSpan.Zero, "Timeout"),
		["list timeout"] = (static options => options.ListTimeout = TimeSpan.MaxValue, "ListTimeout"),
	};

	public static TheoryData<string> Refused => [.. _refused.Keys];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Theory]
	[MemberData(nameof(Refused))]
	public void CheckServerSettings_OfAWrongSetting_NamesItAndQuotesNoValue(string problem)
	{
		Sample options = Valid();
		_refused[problem].Change(options);
		List<string> failures = [];

		options.CheckServerSettings(failures);

		string failure = Assert.Single(failures);
		Assert.Contains(_refused[problem].Setting, failure, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET, failure, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public void CheckServerSettings_OfValidOptions_AddsNothing()
	{
		List<string> failures = [];

		Valid().CheckServerSettings(failures);

		Assert.Empty(failures);
		Assert.Equal("sample", Valid().Name);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task ToRestOptions_TheCredential_IsMadeFromTheToken(bool fromProvider)
	{
		Sample options = Valid();
		if (fromProvider)
		{
			options.Token = null;
			options.TokenProvider = static _ => ValueTask.FromResult(SECRET);
		}

		options.PageSize = 7;
		options.MaxEntries = 8;
		options.MaxListingBytes = 9;

		InventoryRestOptions rest = options.ToRestOptions(static token => "Token " + token);

		Assert.Equal("Token " + SECRET, await rest.AuthorizationProvider!(Ct));
		Assert.Equal((options.BaseAddress, 8, 9L, options.MaxResponseBytes, options.Timeout, options.ListTimeout),
			(rest.BaseAddress, rest.MaxEntries, rest.MaxListingBytes, rest.MaxResponseBytes, rest.RequestTimeout, rest.ListTimeout));
	}

	// The reader refuses an empty value, which it could not do with a scheme that has nothing after it.
	[Fact]
	public async Task ToRestOptions_ATokenThatIsBlank_GivesAnEmptyCredential()
	{
		Sample options = Valid();
		options.Token = null;
		options.TokenProvider = static _ => ValueTask.FromResult(" ");

		InventoryRestOptions rest = options.ToRestOptions(static token => "Token " + token);

		Assert.Equal(string.Empty, await rest.AuthorizationProvider!(Ct));
	}

	private static Sample Valid() => new() { BaseAddress = new Uri("https://inventory.example/"), Token = SECRET };

	private sealed class Sample() : InventoryServerOptions("sample");
}
