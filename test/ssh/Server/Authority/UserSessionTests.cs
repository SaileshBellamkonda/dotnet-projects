// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Authority;

/// <summary>A session handler is given the session of the user, through which it asks for user work.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UserSessionTests
{
	// The user of the session is the one who logged in, and a handler without the marker can be told apart.
	[Fact]
	[Trait("Case", "TC-SRVAUTH-032")]
	public async Task CommandHandler_IsGivenTheUserSessionOfTheLogin()
	{
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		timeout.CancelAfter(TimeSpan.FromSeconds(30));
		await using ServerHost host = await ServerHost.StartAsync(timeout.Token);
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), timeout.Token);

		_ = await client.RunAsync("ok", timeout.Token);

		ISshUserSession session = Assert.Single(host.Commands.Started).Session;
		Assert.Equal(ClientPeer.USER, session.User.UserName);
		Assert.IsNotAssignableFrom<ISshUserScoped>(host.Commands);
	}
}
