// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.Versioning;

using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Authorization;

namespace GoldBull.Ssh.Server.Terminal;

/// <summary>The terminal handler with a session of an operating system account.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SupportedOSPlatform("linux")]
public sealed class AccountSessionTests
{
	/// <summary>TC-ACCOUNTS-095: a process that is not the account's starts nothing for it.</summary>
	/// <returns>A <see cref="Task"/> that represents the test.</returns>
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-095")]
	public async Task Start_AnotherAccountsSession_IsRefused()
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "The case is for Linux.");

		SshLinuxTerminalHandler handler = new(new SshTerminalOptions());
		// An id this process cannot have.
		Session session = new((uint.MaxValue - 1).ToString(CultureInfo.InvariantCulture));

		IOException refused = await Assert.ThrowsAsync<IOException>(
			async () => await handler.StartAsync(session, "true", TestContext.Current.CancellationToken));

		Assert.Contains("not that of the account", refused.Message, StringComparison.Ordinal);
	}

	private sealed class Session(string id) : ISshServerSession
	{
		public SshAuthenticatedUser User { get; } = new()
		{
			UserName = "other",
			Account = new SshAccount { Name = "other", Id = id, HomeDirectory = "/", Shell = "/bin/sh", Groups = [] },
		};

		public ISshChannel Channel => throw new NotSupportedException();

		public SshTerminalRequest? Terminal => null;

		public IReadOnlyDictionary<string, string> Environment { get; } = new Dictionary<string, string>();

		public void ReportEcho(Func<bool> echoes) => throw new NotSupportedException();
	}
}
