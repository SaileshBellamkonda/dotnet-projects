// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: RFC 4252 section 5.2.

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>What a server with operating system accounts refuses, whatever the application is set to.</summary>
/// <remarks>Specification: RFC 4252 section 5.2.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RefusalTests
{
	private const string USER = "guest";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>TC-OPERATIONS-008: an account is not entered with no proof, although the policy allows it.</summary>
	/// <param name="accounts">Whether the users are accounts of the operating system.</param>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-OPERATIONS-008")]
	public async Task Refusal_NoneForAnAccount_IsAFailureAndNamesTheOption(bool accounts)
	{
		using RecordingLoggerFactory log = new();
		Requirements policy = new(static _ => new SshAuthenticationRequirement { AllowsNone = true, Sequences = [["word"]] });
		await using AuthenticationSession session = await AuthenticationSession.StartAsync(
			_ => new SshServerAuthenticationSettings
			{
				Methods = [],
				Policy = policy,
				Accounts = accounts ? new Accounts() : null,
				IsAdministrator = static _ => false,
				Logger = log.CreateLogger("test"),
			},
			Token);

		SshMessage answer = await session.Client.AuthenticateAsync(USER, "none", [], Token);

		Assert.Equal(accounts ? SshMessageNumbers.USERAUTH_FAILURE : SshMessageNumbers.USERAUTH_SUCCESS, answer.Number);
		Assert.Equal(accounts, log.Entries.Any(static entry => entry.Message.Contains("SshAuthenticationRequirement.AllowsNone", StringComparison.Ordinal)));
	}

	private sealed class Accounts : ISshAccountProvider
	{
		public ValueTask<SshAccount?> FindAsync(string userName, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<SshAccount?>(new SshAccount { Name = userName, Id = "1000", HomeDirectory = "/", Shell = "/bin/sh", Groups = [] });
	}
}
