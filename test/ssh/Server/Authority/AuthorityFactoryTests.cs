// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Authority;

/// <summary>A server takes the authority of its connections from the factory that is registered.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AuthorityFactoryTests
{
	// Every server test runs over whatever is registered, which holds only if the server asks it.
	[Fact]
	[Trait("Case", "TC-SRVAUTH-031")]
	public async Task RegisteredFactory_MakesTheAuthorityOfAConnection()
	{
		using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		timeout.CancelAfter(TimeSpan.FromSeconds(30));
		Counting factory = new();
		await using ServerHost host = await ServerHost.StartAsync(
			timeout.Token,
			builder => builder.Services.AddSingleton<ISshServerAuthorityFactory>(factory));

		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), timeout.Token);

		Assert.Equal(1, factory.Made);
	}

	private sealed class Counting : ISshServerAuthorityFactory
	{
		private readonly SshInProcessAuthorityFactory _inner = new();
		private int _made;

		public int Made => Volatile.Read(ref _made);

		public ValueTask<ISshServerAuthority> CreateAsync(
			SshServerConnection connection,
			EndPoint? reportedRemoteEndPoint,
			Func<ValueTask> unusableKeys,
			CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref _made);

			return _inner.CreateAsync(connection, reportedRemoteEndPoint, unusableKeys, cancellationToken);
		}
	}
}
