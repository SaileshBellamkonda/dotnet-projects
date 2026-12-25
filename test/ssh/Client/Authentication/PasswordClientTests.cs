// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Doubles;

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>What our client sends for the <c>password</c> method (RFC 4252 section 8).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PasswordClientTests : IDisposable
{
	private const string PASSWORD = "pässwörd-€42";
	private const string NEW_PASSWORD = "nöw-password-7";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public PasswordClientTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-009")]
	public async Task Password_IsSentAsUtf8_AndTheArrayOverwritten()
	{
		PasswordProviderDouble provider = new(PASSWORD);
		AuthenticationContextDouble context = new(AuthenticationWire.Success());
		SshPasswordAuthenticationMethod method = new(provider);

		await method.AuthenticateAsync(context, Token);

		PeerDataReader reader = new(Assert.Single(context.Requests));
		Assert.False(reader.ReadBoolean());
		Assert.Equal(PASSWORD, reader.ReadText());
		Assert.Equal(TestServer.USER, Assert.Single(provider.PasswordRequests).UserName);
		Assert.True(provider.AllOverwritten);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-010")]
	public Task WithoutConfidentiality_NoPasswordIsAskedForOrSent() =>
		AssertNoPasswordAsync(SshTransportProtections.Integrity | SshTransportProtections.ServerAuthentication);

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-039")]
	public Task WithoutServerAuthentication_NoPasswordIsAskedForOrSent() =>
		AssertNoPasswordAsync(SshTransportProtections.Confidentiality | SshTransportProtections.Integrity);

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-011")]
	public async Task WithoutIntegrity_NoNewPasswordIsSent()
	{
		PasswordProviderDouble provider = new(PASSWORD, NEW_PASSWORD);
		AuthenticationContextDouble context = new(AuthenticationWire.ChangeRequest())
		{
			Protection = SshTransportProtections.Confidentiality | SshTransportProtections.ServerAuthentication,
		};
		SshPasswordAuthenticationMethod method = new(provider);

		await context.RunAsync(method, Token);

		Assert.Single(context.Requests);
		Assert.True(provider.AllOverwritten);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-012")]
	public async Task ServerThatKeepsAskingForANewPassword_IsGivenUpOn()
	{
		PasswordProviderDouble provider = new(PASSWORD, NEW_PASSWORD);
		AuthenticationContextDouble context = new() { Afterwards = AuthenticationWire.ChangeRequest() };
		context.Options.MaximumPasswordChangeRounds = 3;
		SshPasswordAuthenticationMethod method = new(provider);

		SshException? failure = await context.RunAsync(method, Token);

		Assert.IsType<SshAuthenticationException>(failure);
		Assert.Equal(3, provider.NewPasswordRequests.Count);
		Assert.Equal(4, context.Requests.Count);
		PeerDataReader change = new(context.Requests[1]);
		Assert.True(change.ReadBoolean());
		Assert.Equal(PASSWORD, change.ReadText());
		Assert.Equal(NEW_PASSWORD, change.ReadText());
		Assert.True(provider.AllOverwritten);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-014")]
	public async Task PromptOfAChangeRequest_ReachesTheProviderEscaped()
	{
		PasswordProviderDouble provider = new(PASSWORD);
		AuthenticationContextDouble context = new(AuthenticationWire.ChangeRequest("\u001b[2Jexpired\u0007"));
		SshPasswordAuthenticationMethod method = new(provider);

		await context.RunAsync(method, Token);

		string? prompt = Assert.Single(provider.NewPasswordRequests).Prompt;
		Assert.NotNull(prompt);
		Assert.Contains("expired", prompt, StringComparison.Ordinal);
		Assert.DoesNotContain('\u001b', prompt);
		Assert.DoesNotContain('\u0007', prompt);
		Assert.Single(context.Requests);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-013")]
	public async Task WithoutANewPassword_TheMethodIsGivenUp()
	{
		PasswordProviderDouble provider = new(PASSWORD);
		AuthenticationContextDouble context = new(AuthenticationWire.ChangeRequest());

		SshException? failure = await context.RunAsync(new SshPasswordAuthenticationMethod(provider), Token);

		Assert.IsType<SshAuthenticationException>(failure);
		Assert.Null(failure.DisconnectReason);
		Assert.Single(context.Requests);
		Assert.True(provider.AllOverwritten);
	}

	public void Dispose() => _timeout.Dispose();

	private async Task AssertNoPasswordAsync(SshTransportProtections protection)
	{
		PasswordProviderDouble provider = new(PASSWORD);
		AuthenticationContextDouble context = new() { Protection = protection };
		SshPasswordAuthenticationMethod method = new(provider);

		SshException? failure = await context.RunAsync(method, Token);

		Assert.IsType<SshAuthenticationException>(failure);
		Assert.Empty(provider.PasswordRequests);
		Assert.Empty(context.Requests);
	}
}
