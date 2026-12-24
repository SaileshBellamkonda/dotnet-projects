// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GoldBull.NetTiller.Inventory.Nautobot;

/// <summary>
/// Which options the source starts with, and what a refusal says.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes.")]
public sealed class NautobotInventoryOptionsValidatorTests
{
	private const string SECRET = "Zq9Mark";

	// Each case breaks one setting of valid options; the name of the setting has to be in the message.
	private static readonly Dictionary<string, (Action<NautobotInventoryOptions> Change, string Setting)> _refused = new(StringComparer.Ordinal)
	{
		["no name"] = (static options => options.Name = " ", "Name"),
		["name too long"] = (static options => options.Name = SECRET + new string('a', 65 - SECRET.Length), "Name"),
		["name with a space"] = (static options => options.Name = SECRET + " east", "Name"),
		["name with a colon"] = (static options => options.Name = SECRET + ":east", "Name"),
		["control character in name"] = (static options => options.Name = SECRET + "\n", "Name"),
		["no address"] = (static options => options.BaseAddress = null, "BaseAddress"),
		["relative address"] = (static options => options.BaseAddress = new Uri(SECRET, UriKind.Relative), "BaseAddress"),
		["http"] = (static options => options.BaseAddress = new Uri("http://zq9mark.example.net/"), "AllowInsecureHttp"),
		["user name"] = (static options => options.BaseAddress = new Uri("https://Zq9Mark@example.net/"), "BaseAddress"),
		["query"] = (static options => options.BaseAddress = new Uri("https://example.net/?q=Zq9Mark"), "BaseAddress"),
		["fragment"] = (static options => options.BaseAddress = new Uri("https://example.net/#Zq9Mark"), "BaseAddress"),
		["no token"] = (static options => options.Token = null, "TokenProvider"),
		["token and provider"] = (static options => options.TokenProvider = static _ => ValueTask.FromResult(SECRET), "TokenProvider"),
		["empty token"] = (static options => options.Token = string.Empty, "Token"),
		["line break in token"] = (static options => options.Token = SECRET + "\r\nX: y", "Token"),
		["page size"] = (static options => options.PageSize = 0, "PageSize"),
		["entries"] = (static options => options.MaxEntries = 0, "MaxEntries"),
		["response bytes"] = (static options => options.MaxResponseBytes = 0, "MaxResponseBytes"),
		["timeout"] = (static options => options.Timeout = TimeSpan.Zero, "Timeout"),
		["endless timeout"] = (static options => options.Timeout = TimeSpan.MaxValue, "Timeout"),
		["list timeout"] = (static options => options.ListTimeout = TimeSpan.FromSeconds(-1), "ListTimeout"),
		["blank filter"] = (static options => options.Filters.Locations.Add(string.Empty), "Filters"),
		["blank status"] = (static options => options.Filters.Statuses.Add(" "), "Filters"),
		["blank device type"] = (static options => options.PlatformMap[SECRET] = " ", "PlatformMap"),
		["blank credential domain"] = (static options => options.CredentialDomainMap[SECRET] = string.Empty, "CredentialDomainMap"),
		["host source"] = (static options => options.HostSource = (InventoryHostSource)99, "HostSource"),
		["blank custom field"] = (static options => options.IncludedCustomFields.Add(" "), "IncludedCustomFields"),
		["blank port field"] = (static options => options.PortCustomField = " ", "PortCustomField"),
		["no host rule"] = (static options => options.AllowAnyHost = false, "AllowAnyHost"),
		["both host rules"] = (static options => options.AllowedHosts.Add("example.net"), "AllowedHosts"),
		["blank host"] = (static options => OnlyHost(options, string.Empty), "AllowedHosts"),
		["address as URL"] = (static options => OnlyHost(options, "https://Zq9Mark"), "AllowedHosts"),
		["range with host bits"] = (static options => OnlyHost(options, "192.0.2.1/24"), "AllowedHosts"),
		["wildcard"] = (static options => OnlyHost(options, "*.example.net"), "AllowedHosts"),
		["unknown credential field"] = (static options => Domains(options, SECRET), "CredentialDomainField"),
		["site as credential field"] = (static options => Domains(options, "site"), "CredentialDomainField"),
		["unnamed custom credential field"] = (static options => Domains(options, "custom. "), "CredentialDomainField"),
		["credential field without a map"] = (static options => options.CredentialDomainField = "location", "CredentialDomainMap"),
		["credential map without a field"] = (static options => options.CredentialDomainMap[SECRET] = "branch", "CredentialDomainField"),
	};

	public static TheoryData<string> Refused => [.. _refused.Keys];

	private static NautobotInventoryOptions Valid() => new() { BaseAddress = new Uri("https://nautobot.example.net/nautobot/"), Token = "0123456789abcdef" + SECRET, AllowAnyHost = true };

	private static void OnlyHost(NautobotInventoryOptions options, string rule)
	{
		options.AllowAnyHost = false;
		options.AllowedHosts.Add(rule);
	}

	private static void Domains(NautobotInventoryOptions options, string field)
	{
		options.CredentialDomainField = field;
		options.CredentialDomainMap[SECRET] = "branch";
	}

	[Theory]
	[InlineData("role")]
	[InlineData("location")]
	[InlineData("tag")]
	[InlineData("custom.credential_zone")]
	public void Validate_OfACredentialDomainField_Succeeds(string field)
	{
		NautobotInventoryOptions options = Valid();
		Domains(options, field);

		ValidateOptionsResult result = new NautobotInventoryOptionsValidator().Validate(Options.DefaultName, options);

		Assert.True(result.Succeeded, result.FailureMessage);
	}

	[Theory]
	[MemberData(nameof(Refused))]
	public void Validate_OfAWrongSetting_NamesItAndQuotesNoValue(string problem)
	{
		NautobotInventoryOptions options = Valid();
		_refused[problem].Change(options);

		ValidateOptionsResult result = new NautobotInventoryOptionsValidator().Validate(Options.DefaultName, options);

		Assert.True(result.Failed);
		Assert.Contains(_refused[problem].Setting, result.FailureMessage, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET, result.FailureMessage, StringComparison.OrdinalIgnoreCase);
	}

	[Fact]
	public void Validate_OfTheAllowedForms_Succeeds()
	{
		NautobotInventoryOptions options = Valid();
		options.BaseAddress = new Uri("http://nautobot.example.net/");
		options.AllowInsecureHttp = true;
		options.Token = null;
		options.TokenProvider = static _ => ValueTask.FromResult(SECRET);
		options.AllowAnyHost = false;
		foreach (string rule in (string[])["example.net", ".example.org", "192.0.2.10", "192.0.2.0/24", "2001:db8::/32", "2001:db8::1", "edge-1"])
		{
			options.AllowedHosts.Add(rule);
		}

		ValidateOptionsResult result = new NautobotInventoryOptionsValidator().Validate(Options.DefaultName, options);

		Assert.True(result.Succeeded, result.FailureMessage);
	}

	[Fact]
	public void Validate_OfANameOfTheGreatestLength_Succeeds()
	{
		NautobotInventoryOptions options = Valid();
		options.Name = "East.site_1-" + new string('a', 52);

		ValidateOptionsResult result = new NautobotInventoryOptionsValidator().Validate(Options.DefaultName, options);

		Assert.Equal(64, options.Name.Length);
		Assert.True(result.Succeeded, result.FailureMessage);
	}

	[Fact]
	public void ToString_OfTheOptions_DoesNotShowTheToken() =>
		Assert.DoesNotContain(SECRET, Valid().ToString(), StringComparison.Ordinal);

	// A source that the host makes itself passes no options pipeline, so the constructor checks.
	[Fact]
	public void Constructor_OfTheSource_RunsTheSameCheck()
	{
		NautobotInventoryOptions options = Valid();
		options.AllowAnyHost = false;

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => new NautobotInventorySource(Options.Create(options)));

		Assert.Contains("AllowedHosts", failure.Message, StringComparison.Ordinal);
		Assert.Contains("AllowAnyHost", failure.Message, StringComparison.Ordinal);
		using NautobotInventorySource source = new(Options.Create(Valid()));
		Assert.Equal(NautobotInventoryOptions.DEFAULT_NAME, source.Name);
	}

	[Fact]
	public void AddNautobotOptions_FailsAtTheStartOfTheHost()
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<IDeviceInventorySource, NautobotInventorySource>();
		NautobotInventoryBuilderExtensions.AddNautobotOptions(services, static options => options.Token = SECRET);
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("BaseAddress", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET, failure.Message, StringComparison.Ordinal);
	}
}
