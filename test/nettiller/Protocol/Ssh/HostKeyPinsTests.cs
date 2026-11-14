// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Tests of the host key pin lookup: <c>host:port</c> (and <c>[ipv6]:port</c>), then <c>host@port</c>, then <c>host</c>, and what
/// configuration binding does with the spellings of the pins of the SSH options.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class HostKeyPinsTests
{
	private const string HOST = "10.0.0.5";

	private const string FINGERPRINT_A = "3nu+JVmB3PW/BsKEQdzqZe139Q49QQr3aZ4jEP62RiQ";

	private const string FINGERPRINT_B = "7Qk0pHn1d3tTq8mYw0nq2m5g2v0y1rJb9m8c2n0bX4Y";

	private static Dictionary<string, string> Pins(params (string Key, string Fingerprint)[] entries) =>
		new(entries.Select(static entry => new KeyValuePair<string, string>(entry.Key, entry.Fingerprint)), StringComparer.OrdinalIgnoreCase);

	#region EndpointKey

	/// <summary>
	/// Verifies the endpoint spelling: <c>host:port</c>, and brackets around an IPv6 address that has none.
	/// </summary>
	[Theory]
	[InlineData("sw01.example.com", 22, "sw01.example.com:22")]
	[InlineData("10.0.0.5", 2222, "10.0.0.5:2222")]
	[InlineData("2001:db8::1", 22, "[2001:db8::1]:22")]
	[InlineData("::1", 830, "[::1]:830")]
	[InlineData("[2001:db8::1]", 22, "[2001:db8::1]:22")]
	public void EndpointKey_ForAHostAndPort_UsesTheBracketFormOnlyForIpv6(string host, int port, string expected)
	{
		// Act
		string key = HostKeyPins.EndpointKey(host, port);

		// Assert
		Assert.Equal(expected, key);
		Assert.Equal($"{host}@{port}", HostKeyPins.ConfigurationEndpointKey(host, port));
	}

	#endregion

	#region TryGet

	/// <summary>
	/// Verifies the lookup order: the entry for the endpoint wins over the configuration spelling, which wins over the bare host.
	/// </summary>
	[Fact]
	public void TryGet_WithSeveralEntries_PrefersTheMostSpecificOne()
	{
		// Arrange
		Dictionary<string, string> all = Pins(($"{HOST}:2222", "endpoint"), ($"{HOST}@2222", "configuration"), (HOST, "host"));
		Dictionary<string, string> noEndpoint = Pins(($"{HOST}@2222", "configuration"), (HOST, "host"));
		Dictionary<string, string> hostOnly = Pins((HOST, "host"));

		// Act
		bool foundAll = HostKeyPins.TryGet(all, HOST, 2222, out string? fromAll);
		bool foundNoEndpoint = HostKeyPins.TryGet(noEndpoint, HOST, 2222, out string? fromNoEndpoint);
		bool foundHostOnly = HostKeyPins.TryGet(hostOnly, HOST, 2222, out string? fromHostOnly);

		// Assert
		Assert.True(foundAll);
		Assert.Equal("endpoint", fromAll);
		Assert.True(foundNoEndpoint);
		Assert.Equal("configuration", fromNoEndpoint);
		Assert.True(foundHostOnly);
		Assert.Equal("host", fromHostOnly);
	}

	/// <summary>
	/// Verifies that an entry for one port does not pin another port, and that the bare host entry still pins every port.
	/// </summary>
	[Fact]
	public void TryGet_ForAnotherPort_IgnoresTheEntryOfThePort()
	{
		// Arrange
		Dictionary<string, string> pins = Pins(($"{HOST}:2222", "endpoint"));

		// Act
		bool otherPort = HostKeyPins.TryGet(pins, HOST, 22, out string? fingerprint);
		bool contains = HostKeyPins.Contains(pins, HOST, 2222);

		// Assert
		Assert.False(otherPort);
		Assert.Null(fingerprint);
		Assert.True(contains);
	}

	/// <summary>
	/// Verifies that the lookup ignores case, and that an IPv6 endpoint is found by its bracket form and never by <c>host:port</c>.
	/// </summary>
	[Fact]
	public void TryGet_WithIpv6AndCaseDifferences_UsesTheBracketFormCaseInsensitively()
	{
		// Arrange
		Dictionary<string, string> bracket = Pins(("[2001:DB8::1]:22", "bracket"));
		Dictionary<string, string> ambiguous = Pins(("2001:db8::1:22", "ambiguous"));
		Dictionary<string, string> named = Pins(("SW01.Example.COM:2222", "named"));

		// Act
		bool foundBracket = HostKeyPins.TryGet(bracket, "2001:db8::1", 22, out string? bracketFingerprint);
		bool foundAmbiguous = HostKeyPins.TryGet(ambiguous, "2001:db8::1", 22, out _);
		bool foundNamed = HostKeyPins.TryGet(named, "sw01.example.com", 2222, out string? namedFingerprint);

		// Assert
		Assert.True(foundBracket);
		Assert.Equal("bracket", bracketFingerprint);
		Assert.False(foundAmbiguous);
		Assert.True(foundNamed);
		Assert.Equal("named", namedFingerprint);
	}

	#endregion

	#region Configuration binding

	/// <summary>
	/// Documents what the configuration binder does with the spellings: <c>host@port</c> and <c>host</c> bind, while a <c>host:port</c>
	/// key is split at the colon by the configuration system and is silently dropped.
	/// </summary>
	[Fact]
	public void BindConfiguration_HostKeyFingerprints_BindsTheAtSpellingAndDropsTheColonSpelling()
	{
		// Arrange
		IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
		{
			["NetTiller:Ssh:HostKeyFingerprints:10.0.0.5@2222"] = FINGERPRINT_A,
			["NetTiller:Ssh:HostKeyFingerprints:10.0.0.6:2222"] = FINGERPRINT_A,
			["NetTiller:Ssh:HostKeyFingerprints:sw01"] = FINGERPRINT_B,
		}).Build();
		ServiceCollection services = new();
		services.AddSingleton(configuration);
		services.AddNetTillerWithDefaultDrivers().UseSshProtocol("NetTiller:Ssh");
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		SshOptions options = provider.GetRequiredService<IOptionsMonitor<SshOptions>>().CurrentValue;

		// Assert
		Assert.Equal(FINGERPRINT_A, options.HostKeyFingerprints["10.0.0.5@2222"]);
		Assert.Equal(FINGERPRINT_B, options.HostKeyFingerprints["sw01"]);
		Assert.Equal(2, options.HostKeyFingerprints.Count);
	}

	#endregion
}
