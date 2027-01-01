// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// T1: credential domains (<c>AddNetTiller(..., serviceKey)</c> and <c>[FromKeyedServices]</c>) and per-target credentials, over real SSH: every domain logs in
/// with its own account and trusts only its own host keys.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScriptedCredentialDomainTests
{
	private const string DEVICE_TYPE = "cisco_ios";

	private const string LAB_KEY = "lab";

	private const int TIMEOUT_MILLISECONDS = 120_000;

	private static readonly ScriptedServerOptions _labServer = new()
	{
		Accounts = new Dictionary<string, string>(StringComparer.Ordinal) { [ScriptedCredentials.LAB_USER] = ScriptedCredentials.LAB_PASSWORD },
	};

	#region Keyed domains

	/// <summary>
	/// Verifies that the default domain logs in with its own account to its own server and the keyed domain with its account to its server, each accepted
	/// through its own pin, and that a domain refuses the other domain's server because it holds no pin for it.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task KeyedDomains_LogInWithTheirOwnAccountAndTrustOnlyTheirOwnHostKeys()
	{
		// Arrange
		DeviceScenario scenario = DeviceScenarios.For(DEVICE_TYPE);
		await using ScriptedSshServer defaultServer = await scenario.StartServerAsync(cancellationToken: TestContext.Current.CancellationToken);
		await using ScriptedSshServer labServer = await scenario.StartServerAsync(_labServer, cancellationToken: TestContext.Current.CancellationToken);
		using ServiceProvider provider = BuildProvider(defaultServer, labServer, sharePins: false);
		INetTillerClient defaultClient = provider.GetRequiredService<INetTillerClient>();
		INetTillerClient labClient = provider.GetRequiredKeyedService<INetTillerClient>(LAB_KEY);
		DeviceTarget defaultTarget = new(ScriptedSshServer.Host, defaultServer.Port, DEVICE_TYPE);
		DeviceTarget labTarget = new(ScriptedSshServer.Host, labServer.Port, DEVICE_TYPE);
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		CommandResult fromDefault = await defaultClient.SendCommandAsync(defaultTarget, scenario.ShowCommand, cancellationToken: testToken);
		CommandResult fromLab = await labClient.SendCommandAsync(labTarget, scenario.ShowCommand, cancellationToken: testToken);
		await Assert.ThrowsAsync<DeviceHostKeyException>(() => defaultClient.SendCommandAsync(labTarget, scenario.ShowCommand, cancellationToken: testToken));
		await Assert.ThrowsAsync<DeviceHostKeyException>(() => labClient.SendCommandAsync(defaultTarget, scenario.ShowCommand, cancellationToken: testToken));

		// Assert
		Assert.Contains(scenario.ShowExpected, fromDefault.Output, StringComparison.Ordinal);
		Assert.Contains(scenario.ShowExpected, fromLab.Output, StringComparison.Ordinal);
		Assert.Equal([ScriptedCredentials.USER], defaultServer.Logins);
		Assert.Equal([ScriptedCredentials.LAB_USER], labServer.Logins);
	}

	/// <summary>
	/// Verifies, with both servers pinned in both domains so that host keys cannot be what refuses the connection, that the accounts do not leak across domains:
	/// the default domain's account is refused by the lab server and the lab domain's account by the default server.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task KeyedDomains_WithSharedPins_RefuseTheOtherDomainsAccount()
	{
		// Arrange
		DeviceScenario scenario = DeviceScenarios.For(DEVICE_TYPE);
		await using ScriptedSshServer defaultServer = await scenario.StartServerAsync(cancellationToken: TestContext.Current.CancellationToken);
		await using ScriptedSshServer labServer = await scenario.StartServerAsync(_labServer, cancellationToken: TestContext.Current.CancellationToken);
		using ServiceProvider provider = BuildProvider(defaultServer, labServer, sharePins: true);
		INetTillerClient defaultClient = provider.GetRequiredService<INetTillerClient>();
		INetTillerClient labClient = provider.GetRequiredKeyedService<INetTillerClient>(LAB_KEY);
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act and Assert
		await Assert.ThrowsAsync<DeviceAuthenticationException>(
			() => defaultClient.SendCommandAsync(new DeviceTarget(ScriptedSshServer.Host, labServer.Port, DEVICE_TYPE), scenario.ShowCommand, cancellationToken: testToken));
		await Assert.ThrowsAsync<DeviceAuthenticationException>(
			() => labClient.SendCommandAsync(new DeviceTarget(ScriptedSshServer.Host, defaultServer.Port, DEVICE_TYPE), scenario.ShowCommand, cancellationToken: testToken));
		Assert.Empty(defaultServer.Logins);
		Assert.Empty(labServer.Logins);
	}

	#endregion

	#region Per-target credentials

	/// <summary>
	/// Verifies that the credentials on a <see cref="DeviceTarget"/> replace the domain's account for that call only: the same client logs in as the target's user
	/// once, and as the domain's user on the next call.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WithTargetCredentials_LogsInWithThemForThatCallOnly()
	{
		// Arrange
		DeviceScenario scenario = DeviceScenarios.For(DEVICE_TYPE);
		await using ScriptedSshServer server = await scenario.StartServerAsync(new ScriptedServerOptions
		{
			Accounts = new Dictionary<string, string>(StringComparer.Ordinal)
			{
				[ScriptedCredentials.USER] = ScriptedCredentials.PASSWORD,
				[ScriptedCredentials.LAB_USER] = ScriptedCredentials.LAB_PASSWORD,
			},
		}, cancellationToken: TestContext.Current.CancellationToken);
		using ScriptedClient host = ScriptedClient.Create(server, DEVICE_TYPE);
		DeviceTarget own = host.Target with { Credentials = new DeviceCredentials(ScriptedCredentials.LAB_USER, ScriptedCredentials.LAB_PASSWORD) };
		CancellationToken testToken = TestContext.Current.CancellationToken;

		// Act
		await host.Client.SendCommandAsync(own, scenario.ShowCommand, cancellationToken: testToken);
		await host.Client.SendCommandAsync(host.Target, scenario.ShowCommand, cancellationToken: testToken);

		// Assert
		Assert.Equal([ScriptedCredentials.LAB_USER, ScriptedCredentials.USER], server.Logins);
		Assert.DoesNotContain(ScriptedCredentials.LAB_PASSWORD, own.Credentials!.ToString(), StringComparison.Ordinal);
	}

	#endregion

	private static ServiceProvider BuildProvider(ScriptedSshServer defaultServer, ScriptedSshServer labServer, bool sharePins)
	{
		ServiceCollection services = new();
		services
			.AddNetTillerWithDefaultDrivers(options => ScriptedClient.ApplyDefaults(options, defaultServer, DEVICE_TYPE))
			.UseSshProtocol(ssh =>
			{
				ScriptedClient.ApplySshDefaults(ssh, defaultServer);
				if (sharePins)
				{
					ssh.HostKeyFingerprints[labServer.Endpoint] = ScriptedSshServer.HostKeyFingerprintSha256;
				}
			});
		services
			.AddNetTiller(
				options =>
				{
					ScriptedClient.ApplyDefaults(options, labServer, DEVICE_TYPE);
					options.Username = ScriptedCredentials.LAB_USER;
					options.Password = ScriptedCredentials.LAB_PASSWORD;
				},
				serviceKey: LAB_KEY)
			.UseSshProtocol(ssh =>
			{
				ScriptedClient.ApplySshDefaults(ssh, labServer);
				if (sharePins)
				{
					ssh.HostKeyFingerprints[defaultServer.Endpoint] = ScriptedSshServer.HostKeyFingerprintSha256;
				}
			});
		return services.BuildServiceProvider();
	}
}
