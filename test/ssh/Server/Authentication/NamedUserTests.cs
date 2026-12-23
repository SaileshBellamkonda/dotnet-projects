// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Protocol.Authentication;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>A request that names nobody, where the method that accepts it says who the user is.</summary>
/// <remarks>
/// <para>
/// Specification: RFC 4252 section 5.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NamedUserTests : IDisposable
{
	private const string USER = "alice";
	private const string FIRST = "first-word";
	private const string SECOND = "second-word";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public NamedUserTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-SRVAUTH-009")]
	public async Task NamedUser_PassesWhatItsOwnNameAsks()
	{
		await using ServerHost host = await StartAsync(USER, USER, [[FIRST, SECOND]]);
		await using ClientPeer peer = await ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);

		SshAuthenticationFailure partial = Replies.Failure(await AttemptAsync(peer, FIRST), partialSuccess: true);

		Assert.Equal([SECOND], partial.Methods);
		Replies.Success(await AttemptAsync(peer, SECOND));
		Assert.Equal(USER, Assert.Single(host.Connections.List()).User?.UserName);
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-009")]
	public async Task NamedUser_WhoseSequencesDoNotStartWithTheMethod_IsRefused()
	{
		await using ServerHost host = await StartAsync(USER, USER, [[SECOND, FIRST]]);
		await using ClientPeer peer = await ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);

		Replies.Failure(await AttemptAsync(peer, FIRST));
	}

	// Two credentials of two users make no login of either.
	[Fact]
	[Trait("Case", "TC-SRVAUTH-009")]
	public async Task SecondMethodThatNamesAnotherUser_IsRefused()
	{
		await using ServerHost host = await StartAsync(USER, "bob", [[FIRST, SECOND]]);
		await using ClientPeer peer = await ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);

		Replies.Failure(await AttemptAsync(peer, FIRST), partialSuccess: true);
		Replies.Failure(await AttemptAsync(peer, SECOND));
		Assert.Null(Assert.Single(host.Connections.List()).User);
	}

	private Task<SshMessage> AttemptAsync(ClientPeer peer, string method) => peer.AuthenticateAsync(string.Empty, method, [], Token);

	// A request that names nobody is offered both methods; a named user has the sequences that are given.
	private Task<ServerHost> StartAsync(string first, string second, IReadOnlyList<IReadOnlyList<string>> sequences) =>
		AuthServer.StartAsync(Token, builder =>
		{
			builder.AddAuthenticationMethod(ServerHost.OWNER, new Naming(FIRST, first));
			builder.AddAuthenticationMethod(ServerHost.OWNER, new Naming(SECOND, second));
			builder.Requiring(new Requirements(name => new SshAuthenticationRequirement
			{
				Sequences = name.Length == 0 ? [[FIRST], [SECOND]] : sequences,
			}));
		});

	// A method of a consumer that accepts whoever asks and says who that is.
	private sealed class Naming(string name, string user) : ISshServerAuthenticationMethod
	{
		public string Name => name;

		public SshTransportProtections RequiredProtection => SshTransportProtections.None;

		public IReadOnlyList<SshMessageDeclaration> Messages => [];

		public ValueTask<SshServerAuthenticationResult> AuthenticateAsync(
			ISshServerAuthenticationContext context,
			CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshServerAuthenticationResult { Decision = SshServerAuthenticationDecision.Accepted, UserName = user });
	}
}
