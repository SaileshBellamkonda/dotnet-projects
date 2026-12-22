// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Doubles;

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>Running the methods of a connection one after the other (RFC 4252 sections 4 and 5.1).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class MultiMethodClientTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public MultiMethodClientTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-005")]
	public async Task FailingSigner_SendsNoSignedRequest_AndTheNextMethodIsTried()
	{
		SignerDouble signer = new() { Failure = new SshKeyException("The signer failed.") };
		bool signedRequestSeen = false;
		await using TestServer server = new();
		await using TestClient client = new(server.Connector);
		Task<SshConnection> serving = server.AcceptAsync(
			request =>
			{
				if (request is { MethodName: "publickey" })
				{
					(bool isSigned, string algorithm, byte[] key, byte[] _) = AuthenticationWire.PublicKey(request.MethodFields);
					signedRequestSeen |= isSigned;

					return [SshAuthenticationMessages.PublicKeyAccepted(algorithm, key)];
				}

				return request is { MethodName: "password" }
					? [SshAuthenticationMessages.Success()]
					: [SshAuthenticationMessages.Failure(["publickey", "password"], partialSuccess: false)];
			},
			Token);
		SshConnectionIdentity identity = TestClient.Identity(server, new SshPublicKeyAuthenticationMethod(signer), new PasswordMethod(TestServer.PASSWORD));

		await using ISshConnection connection = await client.ConnectAsync(identity, Token);
		await serving;

		Assert.False(signedRequestSeen);
		Assert.Equal(["publickey", "password"], Methods(server));
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-013")]
	public async Task PasswordThatCannotBeChanged_LeavesTheNextMethodToTry()
	{
		PasswordProviderDouble provider = new("expired-password");
		await using TestServer server = new();
		await using TestClient client = new(server.Connector);
		Task<SshConnection> serving = server.AcceptAsync(
			request => request?.MethodName switch
			{
				"password" => [SshAuthenticationMessages.PasswordChangeRequest("Your password has expired.")],
				"publickey" => AcceptKey(request, SshAuthenticationMessages.Success()),
				_ => [SshAuthenticationMessages.Failure(["password", "publickey"], partialSuccess: false)],
			},
			Token);
		SshConnectionIdentity identity = TestClient.Identity(server, new SshPasswordAuthenticationMethod(provider), new SshPublicKeyAuthenticationMethod(new SignerDouble()));

		await using ISshConnection connection = await client.ConnectAsync(identity, Token);
		await serving;

		Assert.Equal(["password", "publickey", "publickey"], Methods(server));
		Assert.True(provider.AllOverwritten);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-036")]
	public async Task PartialSuccess_GoesOnWithTheNextMethod()
	{
		await using TestServer server = new();
		await using TestClient client = new(server.Connector);
		Task<SshConnection> serving = server.AcceptAsync(
			request => request?.MethodName switch
			{
				"publickey" => AcceptKey(request, SshAuthenticationMessages.Failure(["password"], partialSuccess: true)),
				"password" => [SshAuthenticationMessages.Success()],
				_ => [SshAuthenticationMessages.Failure(["publickey"], partialSuccess: false)],
			},
			Token);
		SshConnectionIdentity identity = TestClient.Identity(server, new SshPublicKeyAuthenticationMethod(new SignerDouble()), new PasswordMethod(TestServer.PASSWORD));

		await using ISshConnection connection = await client.ConnectAsync(identity, Token);
		await serving;

		Assert.Equal(["publickey", "publickey", "password"], Methods(server));
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-037")]
	public async Task Methods_RunInTheCallersOrder_AndUnlistedOnesAreSkipped()
	{
		PromptHandlerDouble handler = new();
		await using TestServer server = new();
		await using TestClient client = new(server.Connector);
		Task<SshConnection> serving = server.AcceptAsync(
			request => request is { MethodName: "publickey" }
				? AcceptKey(request, SshAuthenticationMessages.Success())
				: [SshAuthenticationMessages.Failure(["publickey", "password"], partialSuccess: false)],
			Token);
		SshConnectionIdentity identity = TestClient.Identity(
			server,
			new PasswordMethod("wrong-password"),
			new SshKeyboardInteractiveAuthenticationMethod(handler),
			new SshPublicKeyAuthenticationMethod(new SignerDouble()));

		await using ISshConnection connection = await client.ConnectAsync(identity, Token);
		await serving;

		Assert.Equal(["password", "publickey", "publickey"], Methods(server));
		Assert.Empty(handler.Requests);
	}

	[Fact]
	[Trait("Case", "TC-AUTHCLIENT-038")]
	public async Task EveryMethodFailing_ReportsWhatIsLeft_AndThatOneHadSucceeded()
	{
		await using TestServer server = new();
		await using TestClient client = new(server.Connector);
		Task<SshConnection> serving = server.AcceptAsync(
			request => request?.MethodName switch
			{
				"publickey" => AcceptKey(request, SshAuthenticationMessages.Failure(["password"], partialSuccess: true)),
				"password" => [SshAuthenticationMessages.Failure(["password"], partialSuccess: false)],
				_ => [SshAuthenticationMessages.Failure(["publickey"], partialSuccess: false)],
			},
			Token);
		SshConnectionIdentity identity = TestClient.Identity(server, new SshPublicKeyAuthenticationMethod(new SignerDouble()), new PasswordMethod("wrong-password"));

		SshAuthenticationException failure = await Assert.ThrowsAsync<SshAuthenticationException>(() => client.ConnectAsync(identity, Token));

		Assert.Equal(["password"], failure.RemainingMethods);
		Assert.True(failure.PartialSuccess);
		Assert.False(serving.IsCompletedSuccessfully);
	}

	public void Dispose() => _timeout.Dispose();

	/// <summary>Accepts the key of a query and gives the result to a signed request.</summary>
	private static IReadOnlyList<SshMessage> AcceptKey(SshAuthenticationRequest request, SshMessage result)
	{
		(bool isSigned, string algorithm, byte[] key, byte[] _) = AuthenticationWire.PublicKey(request.MethodFields);

		return isSigned ? [result] : [SshAuthenticationMessages.PublicKeyAccepted(algorithm, key)];
	}

	/// <summary>Gets the methods the client asked for, leaving out the request for the list.</summary>
	private static IEnumerable<string> Methods(TestServer server) => server.AuthenticationRequests.Where(static method => method != "none");
}
