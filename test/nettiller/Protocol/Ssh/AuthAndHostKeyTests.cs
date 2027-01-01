// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The authentication matrix against the in-process server.
/// </summary>
public sealed class AuthenticationTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static ClientKeyMaterial SharedKey { get; } = ClientKeyMaterial.Create();

	private static ClientKeyMaterial ProtectedKey { get; } = ClientKeyMaterial.Create("correct horse battery");

	[Fact]
	public async Task Password_Login_OpensAShell()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);

		await AuthenticationScenarios.PasswordLoginAsync(SshScenarioEndpoint.For(server), Ct);

		Assert.Equal([CarrierServerOptions.DEFAULT_USER], server.Logins);
	}

	[Fact]
	public async Task PrivateKey_Login_OpensAShell()
	{
		CarrierServerOptions options = new();
		options.AuthorizedKeys[CarrierServerOptions.DEFAULT_USER] = [SharedKey.PublicBlob];
		await using CarrierServer server = await CarrierServer.StartAsync(options, cancellationToken: Ct);

		await AuthenticationScenarios.KeyLoginAsync(SshScenarioEndpoint.For(server), SharedKey, Ct);

		Assert.Contains(server.AuthAttempts, static attempt => attempt.StartsWith("publickey:", StringComparison.Ordinal) && attempt.EndsWith(":True", StringComparison.Ordinal));
	}

	[Fact]
	public async Task PrivateKey_WithPassphrase_Login_OpensAShell()
	{
		CarrierServerOptions options = new();
		options.AuthorizedKeys[CarrierServerOptions.DEFAULT_USER] = [ProtectedKey.PublicBlob];
		await using CarrierServer server = await CarrierServer.StartAsync(options, cancellationToken: Ct);

		await AuthenticationScenarios.KeyWithPassphraseLoginAsync(SshScenarioEndpoint.For(server), ProtectedKey, Ct);
	}

	[Fact]
	public async Task WrongPassword_IsRefused_WithoutRepeatingIt()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);

		await AuthenticationScenarios.WrongPasswordIsRefusedAsync(SshScenarioEndpoint.For(server), Ct);

		Assert.Empty(server.Logins);
	}

	[Fact]
	public async Task UnknownKey_IsRefused_WithoutCarryingIt()
	{
		CarrierServerOptions options = new();
		options.AuthorizedKeys[CarrierServerOptions.DEFAULT_USER] = [SharedKey.PublicBlob];
		await using CarrierServer server = await CarrierServer.StartAsync(options, cancellationToken: Ct);

		await AuthenticationScenarios.UnknownKeyIsRefusedAsync(SshScenarioEndpoint.For(server), ClientKeyMaterial.Create(), Ct);

		Assert.Empty(server.Logins);
	}

	[Fact]
	public async Task WrongPassphrase_IsRefused_WithoutTheParsersMessage()
	{
		CarrierServerOptions options = new();
		options.AuthorizedKeys[CarrierServerOptions.DEFAULT_USER] = [ProtectedKey.PublicBlob];
		await using CarrierServer server = await CarrierServer.StartAsync(options, cancellationToken: Ct);

		await AuthenticationScenarios.WrongPassphraseIsRefusedAsync(SshScenarioEndpoint.For(server), ProtectedKey, Ct);

		Assert.Equal(0, server.AcceptedConnections);
	}

	[Fact]
	public async Task NoMethod_IsRefused_BeforeASocketIsOpened()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);

		await AuthenticationScenarios.NoMethodIsRefusedBeforeConnectingAsync(SshScenarioEndpoint.For(server), () => server.AcceptedConnections, Ct);
	}

	[Fact]
	public async Task NoUserName_IsRefused_BeforeASocketIsOpened()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);

		await AuthenticationScenarios.NoUserNameIsRefusedBeforeConnectingAsync(SshScenarioEndpoint.For(server), () => server.AcceptedConnections, Ct);
	}
}

/// <summary>
/// Host-key pinning against the in-process server.
/// </summary>
public sealed class HostKeyTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Pin_Match_Connects()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);

		await HostKeyScenarios.PinMatchConnectsAsync(SshScenarioEndpoint.For(server), Ct);
	}

	[Fact]
	public async Task Pin_Mismatch_IsRefused_BeforeAnyLogin()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);

		await HostKeyScenarios.PinMismatchIsRefusedAsync(SshScenarioEndpoint.For(server), HostKeyMaterial.Create().FingerprintSha256, () => server.AuthAttempts.Count, Ct);

		Assert.Equal(1, server.AcceptedConnections);
	}

	[Fact]
	public async Task RotationSet_AcceptsEitherKey()
	{
		HostKeyMaterial oldKey = HostKeyMaterial.Create();
		HostKeyMaterial newKey = HostKeyMaterial.Create();
		await using CarrierServer onNewKey = await CarrierServer.StartAsync(new CarrierServerOptions { HostKey = newKey }, cancellationToken: Ct);
		await using CarrierServer onOldKey = await CarrierServer.StartAsync(new CarrierServerOptions { HostKey = oldKey }, cancellationToken: Ct);

		await HostKeyScenarios.RotationSetAcceptsTheKeyOfTheServerAsync(SshScenarioEndpoint.For(onNewKey), oldKey.FingerprintSha256, Ct);
		await HostKeyScenarios.RotationSetAcceptsTheKeyOfTheServerAsync(SshScenarioEndpoint.For(onOldKey), newKey.FingerprintSha256, Ct);
	}

	[Fact]
	public async Task RotationSet_WithoutTheServersKey_IsRefused()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);

		await HostKeyScenarios.RotationSetWithoutTheKeyOfTheServerIsRefusedAsync(SshScenarioEndpoint.For(server), HostKeyMaterial.Create().FingerprintSha256, HostKeyMaterial.Create().FingerprintSha256, Ct);
	}

	[Fact]
	public async Task VerificationOff_AcceptsAnyKey()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);

		await HostKeyScenarios.VerificationOffAcceptsAnyKeyAsync(SshScenarioEndpoint.For(server), Ct);
	}

	[Fact]
	public async Task Strict_WithoutAPin_OpensNoSocket()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);

		await HostKeyScenarios.StrictWithoutAPinOpensNoSocketAsync(SshScenarioEndpoint.For(server), () => server.AcceptedConnections, Ct);
	}

	[Fact]
	public async Task PinKeyForms_ConfigurationFormAndBareHost_Match()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(cancellationToken: Ct);

		await HostKeyScenarios.PinKeyFormsMatchAsync(SshScenarioEndpoint.For(server), Ct);
	}
}
