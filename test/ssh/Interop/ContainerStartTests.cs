// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Interop.OpenSsh;

namespace GoldBull.Ssh.Interop;

/// <summary>
/// The OpenSSH server that the interoperability tests talk to starts, answers from outside and holds the keys of this run.
/// </summary>
[Collection(nameof(OpenSshServerCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerStartTests(OpenSshServerFixture server)
{
	[Fact]
	public async Task Server_AnswersOnItsPublishedPort_AndHoldsTheKeysOfThisRun()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		IContainer container = server.RequireContainer();

		string identification = await server.ReadIdentificationAsync(cancellationToken);
		ExecResult installed = await container.ExecAsync(["cat", "/config/.ssh/authorized_keys"], cancellationToken);

		Assert.StartsWith("SSH-2.0-OpenSSH", identification, StringComparison.Ordinal);
		Assert.Equal("ecdsa-sha2-nistp256", server.RequireHostKey().KeyType);
		Assert.Contains(Convert.ToBase64String(server.UserKey.PublicKey.Blob.Span), installed.Stdout, StringComparison.Ordinal);
	}
}
