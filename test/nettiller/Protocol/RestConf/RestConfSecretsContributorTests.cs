// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.NetTiller.Protocol.Telnet;

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// Tests of the secrets contributor of RESTCONF. Core already masks the password, token and PEM texts of the credentials of a call; the contributor adds the form the password has on the wire with HTTP basic
/// authentication (RFC 7617 section 2), which Core does not know.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestConfSecretsContributorTests
{
	private const string LAB = "lab";

	private const string USER = "operator";

	private const string PASSWORD = "canary-password-1";

	private static string Basic => Convert.ToBase64String(Encoding.UTF8.GetBytes($"{USER}:{PASSWORD}"));

	private static ISecretsContributor[] ContributorsOf(IServiceProvider provider, string? domain) =>
		[.. domain is null ? provider.GetServices<ISecretsContributor>() : provider.GetKeyedServices<ISecretsContributor>(domain)];

	private static string?[] SecretsOf(IServiceProvider provider, string? domain) => [.. ContributorsOf(provider, domain).SelectMany(static contributor => contributor.GetSecrets())];

	/// <summary>
	/// Verifies that the verb registers one contributor for its own domain, however often it is called.
	/// </summary>
	/// <param name="domain">The credential domain: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void UseRestConfProtocol_Twice_RegistersOneContributorForItsDomainOnly(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		string? other = domain is null ? LAB : null;

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseRestConfProtocol().UseRestConfProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		_ = Assert.Single(ContributorsOf(provider, domain));
		Assert.Empty(ContributorsOf(provider, other));
	}

	/// <summary>
	/// Verifies that a repeat of the verb adds the contributor again after the selection of a session protocol removed it, and still only once.
	/// </summary>
	/// <param name="domain">The credential domain: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void UseRestConfProtocol_AfterASessionProtocolRemovedTheContributor_AddsItAgain(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(serviceKey: domain);

		// Act
		_ = builder.UseRestConfProtocol().UseTelnetProtocol().UseRestConfProtocol().UseRestConfProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		_ = Assert.Single(ContributorsOf(provider, domain));
	}

	/// <summary>
	/// Verifies that the contributor supplies the basic credential of the options of its domain, and that the masker of the domain removes it.
	/// </summary>
	/// <param name="domain">The credential domain: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void GetSecrets_ReturnsTheBasicCredentialOfTheDomain(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseRestConfProtocol();
		_ = services.Configure<NetTillerOptions>(domain ?? Options.DefaultName, options =>
		{
			options.Username = USER;
			options.Password = PASSWORD;
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		string?[] secrets = SecretsOf(provider, domain);
		SecretMasker masker = SecretMasker.ForCredentialDomain(provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get(domain ?? Options.DefaultName), ContributorsOf(provider, domain));

		// Assert
		Assert.Equal([Basic], secrets);
		Assert.DoesNotContain(Basic, masker.Mask($"Authorization: Basic {Basic}"), StringComparison.Ordinal);
		Assert.DoesNotContain(PASSWORD, masker.Mask($"password {PASSWORD}"), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that no secret is supplied while the options of the domain hold no user name or no password.
	/// </summary>
	/// <param name="username">The user name of the options.</param>
	/// <param name="password">The password of the options.</param>
	[Theory]
	[InlineData(null, null)]
	[InlineData(USER, null)]
	[InlineData(null, PASSWORD)]
	public void GetSecrets_WithoutBothUserNameAndPassword_ReturnsNone(string? username, string? password)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseRestConfProtocol();
		_ = services.Configure<NetTillerOptions>(options =>
		{
			options.Username = username;
			options.Password = password;
		});
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		string?[] secrets = SecretsOf(provider, null);

		// Assert
		Assert.Empty(secrets);
	}
}
