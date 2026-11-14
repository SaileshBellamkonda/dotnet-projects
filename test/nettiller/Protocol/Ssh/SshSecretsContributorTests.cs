// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.Telnet;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Tests of the secrets contributor that <c>UseSshProtocol</c> registers for its credential domain: it supplies the three secrets of the jump host and nothing else, reads the options of its own domain when it is asked, and goes
/// with the SSH protocol when the domain selects another one.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshSecretsContributorTests
{
	private const string LAB = "lab";

	private const string JUMP_PASSWORD = "jump-password-1";

	private const string JUMP_PRIVATE_KEY = "-----BEGIN KEY-----\nAAAAB3NzaC1yc2E\n-----END KEY-----";

	private const string JUMP_PASSPHRASE = "jump-passphrase-1";

	private static SshJumpHostOptions JumpHost(string password, string? privateKey = null, string? passphrase = null) => new()
	{
		Host = "bastion",
		Username = "jump-user",
		Password = password,
		PrivateKey = privateKey,
		PrivateKeyPath = "/keys/jump-key",
		PrivateKeyPassphrase = passphrase,
	};

	// The options are validated when they are read, and a jump host needs a host-key policy of its own: the tests accept any key, as the tests of the layers that scrub secrets do.
	private static void Configure(SshOptions options, SshJumpHostOptions? jumpHost)
	{
		options.HostKeyVerification = SshHostKeyVerificationMode.AcceptAny;
		options.JumpHost = jumpHost;
	}

	private static ISecretsContributor[] ContributorsOf(IServiceProvider provider, string? domain) =>
		[.. domain is null ? provider.GetServices<ISecretsContributor>() : provider.GetKeyedServices<ISecretsContributor>(domain)];

	private static string[] SecretsOf(IServiceProvider provider, string? domain) =>
		[.. ContributorsOf(provider, domain).SelectMany(static contributor => contributor.GetSecrets()).OfType<string>().Where(static secret => secret.Length > 0).Order(StringComparer.Ordinal)];

	/// <summary>
	/// Verifies that selecting SSH registers one contributor for the credential domain of the builder and none for any other domain.
	/// </summary>
	/// <param name="domain">The credential domain: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void UseSshProtocol_RegistersOneContributorForItsOwnDomainOnly(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		string? otherDomain = domain is null ? LAB : null;

		// Act
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseSshProtocol();
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		_ = Assert.Single(ContributorsOf(provider, domain));
		Assert.Empty(ContributorsOf(provider, otherDomain));
	}

	/// <summary>
	/// Verifies that the contributor supplies the password, the private key and the key passphrase of the jump host as whole raw values (the private key stays one multi-line string), and neither the user name, the host nor the
	/// path of a key file.
	/// </summary>
	/// <param name="domain">The credential domain: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void GetSecrets_ReturnsTheThreeSecretsOfTheJumpHost(string? domain)
	{
		// Arrange
		string[] expected = [JUMP_PASSWORD, JUMP_PRIVATE_KEY, JUMP_PASSPHRASE];
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseSshProtocol(o => Configure(o, JumpHost(JUMP_PASSWORD, JUMP_PRIVATE_KEY, JUMP_PASSPHRASE)));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		string[] secrets = SecretsOf(provider, domain);

		// Assert
		Assert.Equal([.. expected.Order(StringComparer.Ordinal)], secrets);
	}

	/// <summary>
	/// Verifies that the contributor supplies no secret when the options name no jump host, and none for a jump host that only names a key file.
	/// </summary>
	/// <param name="withJumpHost">Whether the options name a jump host that has no secret.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void GetSecrets_WithoutAJumpHostSecret_ReturnsNoSecret(bool withJumpHost)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol(o => Configure(o, withJumpHost ? new SshJumpHostOptions { Host = "bastion", Username = "jump-user", PrivateKeyPath = "/keys/jump-key" } : null));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		string[] secrets = SecretsOf(provider, null);

		// Assert
		Assert.Empty(secrets);
	}

	/// <summary>
	/// Verifies that each credential domain reads the options of its own name and never those of another domain.
	/// </summary>
	[Fact]
	public void GetSecrets_OfEachDomain_ReadsTheOptionsOfThatDomainOnly()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol(o => Configure(o, JumpHost("default-jump-secret")));
		_ = services.AddNetTiller(serviceKey: LAB).UseSshProtocol(o => Configure(o, JumpHost("lab-jump-secret")));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		string[] defaultSecrets = SecretsOf(provider, null);
		string[] labSecrets = SecretsOf(provider, LAB);

		// Assert
		Assert.Equal(["default-jump-secret"], defaultSecrets);
		Assert.Equal(["lab-jump-secret"], labSecrets);
	}

	/// <summary>
	/// Verifies that the contributor does not keep what it read: a change of the options that the container holds shows in the next call.
	/// </summary>
	/// <param name="domain">The credential domain: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void GetSecrets_AfterTheOptionsChanged_ReturnsTheCurrentValues(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers(serviceKey: domain).UseSshProtocol(o => Configure(o, JumpHost("first-jump-secret")));
		using ServiceProvider provider = services.BuildServiceProvider();
		ISecretsContributor contributor = Assert.Single(ContributorsOf(provider, domain));
		string[] before = [.. contributor.GetSecrets().OfType<string>()];
		IOptionsMonitor<SshOptions> monitor = provider.GetRequiredService<IOptionsMonitor<SshOptions>>();
		SshOptions current = domain is null ? monitor.CurrentValue : monitor.Get(domain);

		// Act
		current.JumpHost = JumpHost("second-jump-secret");
		string[] after = [.. contributor.GetSecrets().OfType<string>()];

		// Assert
		Assert.Equal(["first-jump-secret"], before);
		Assert.Equal(["second-jump-secret"], after);
	}

	/// <summary>
	/// Verifies that selecting SSH again for the same domain leaves one contributor, and that <c>UpdateSshProtocol</c> keeps it and supplies the secrets that its callback set.
	/// </summary>
	/// <param name="domain">The credential domain: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void UseSshProtocol_AgainAndUpdateSshProtocol_LeaveOneContributorWithTheUpdatedSecrets(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(serviceKey: domain);

		// Act
		_ = builder.UseSshProtocol().UseSshProtocol().UpdateSshProtocol(o => Configure(o, JumpHost("updated-jump-secret")));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		_ = Assert.Single(ContributorsOf(provider, domain));
		Assert.Equal(["updated-jump-secret"], SecretsOf(provider, domain));
	}

	/// <summary>
	/// Verifies that selecting Telnet in the domain of SSH removes the contributor of SSH, that Telnet registers none, and that selecting SSH again brings one back: a domain holds the contributor of its active protocol only.
	/// </summary>
	/// <param name="domain">The credential domain: <see langword="null"/> for the default one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData(LAB)]
	public void UseTelnetProtocol_AfterUseSshProtocol_RemovesTheContributorAndUseSshProtocolRestoresIt(string? domain)
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers(serviceKey: domain);

		// Act
		_ = builder.UseSshProtocol(o => Configure(o, JumpHost("jump-secret-1")));
		using ServiceProvider withSsh = services.BuildServiceProvider();
		int afterSsh = ContributorsOf(withSsh, domain).Length;
		_ = builder.UseTelnetProtocol();
		using ServiceProvider withTelnet = services.BuildServiceProvider();
		int afterTelnet = ContributorsOf(withTelnet, domain).Length;
		_ = builder.UseSshProtocol();
		using ServiceProvider withSshAgain = services.BuildServiceProvider();
		int afterSshAgain = ContributorsOf(withSshAgain, domain).Length;

		// Assert
		Assert.Equal(1, afterSsh);
		Assert.Equal(0, afterTelnet);
		Assert.Equal(1, afterSshAgain);
	}

	/// <summary>
	/// Verifies that selecting SSH in a domain leaves the contributors of the other domains alone, whichever protocol they selected.
	/// </summary>
	[Fact]
	public void UseSshProtocol_InOneDomain_LeavesTheContributorsOfOtherDomainsAlone()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().UseSshProtocol(o => Configure(o, JumpHost("default-jump-secret")));
		_ = services.AddNetTiller(serviceKey: LAB).UseTelnetProtocol();

		// Act
		_ = services.AddNetTiller(serviceKey: "prod").UseSshProtocol(o => Configure(o, JumpHost("prod-jump-secret")));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Equal(["default-jump-secret"], SecretsOf(provider, null));
		Assert.Empty(ContributorsOf(provider, LAB));
		Assert.Equal(["prod-jump-secret"], SecretsOf(provider, "prod"));
	}
}
