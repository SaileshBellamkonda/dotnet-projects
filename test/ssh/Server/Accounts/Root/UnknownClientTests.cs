// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.Versioning;

using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Separation;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Accounts.Root;

/// <summary>A client whose address the server does not know is no local one to PAM.</summary>
/// <remarks>
/// <para>The service file lets in local logins alone: LOCAL of access.conf(5), a login without a network connection.</para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("linux")]
public sealed class UnknownClientTests
{
	/// <summary>TC-ACCOUNTS-151: a rule that lets in local logins refuses a client of unknown address.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Category", "Root")]
	[Trait("Case", "TC-ACCOUNTS-151")]
	public async Task PamAccess_ClientOfUnknownAddress_IsNotLocal()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux() && Environment.IsPrivilegedProcess, "Needs root on Linux.");
		await using LoginServer server = await LoginServer.StartAsync(more: static builder => builder.Services
			.PostConfigure<SshServerSeparationOptions>(static options => options.PamService = "goldbull-ssh-local"));
		server.NamesNoClient = true;

		_ = await Assert.ThrowsAnyAsync<SshException>(() => server.PasswordAsync(PamSessions.USER, PamSessions.PASSWORD));

		// The control: the same client logs in where the rules ask nothing of its origin.
		await using LoginServer open = await LoginServer.StartAsync();
		open.NamesNoClient = true;
		await using IAsyncDisposable connection = await open.PasswordAsync(PamSessions.USER, PamSessions.PASSWORD);
	}
}
