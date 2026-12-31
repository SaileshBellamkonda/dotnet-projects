// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace GoldBull.Workflow.Steps.Ldap;

/// <summary>What the real session does before any server has to answer. Needs <c>libldap</c>, and no container.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LdapSessionTests
{
	[Theory]
	[InlineData("Ldaps")]
	[InlineData("StartTls")]
	[InlineData("None")]
	public async Task EveryMode_ConnectsToTheHostOfTheConnection(string mode)
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The client of Windows reports these failures in another way.");
		Assert.SkipUnless(
			OperatingSystem.IsMacOS() || ((string[])["libldap.so.2", "libldap-2.5.so.0", "libldap-2.4.so.2"]).Any(static name => NativeLibrary.TryLoad(name, out _)),
			"libldap is not installed.");
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		LdapSettings settings = new()
		{
			Host = "127.0.0.1",
			Port = ((IPEndPoint)listener.LocalEndpoint).Port,
			Tls = Enum.Parse<LdapTlsMode>(mode),
			UserName = "cn=a",
			Password = "p",
			Timeout = TimeSpan.FromSeconds(10),
		};

		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(30));
		ValueTask<TcpClient> accepted = listener.AcceptTcpClientAsync(limit.Token);
		Task<ILdapSession> opening = LdapSession.OpenAsync(settings, limit.Token);

		// The server hangs up, so the sign in fails; what counts is that it was asked
		(await accepted.ConfigureAwait(true)).Dispose();
		_ = await Assert.ThrowsAsync<LdapSessionException>(() => opening);
	}
}
