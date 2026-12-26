// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Separation.UserProcess;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>What one end of a forwarded connection takes from the other, which may be hostile.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UserStreamTests
{
	[Fact]
	[Trait("Case", "TC-ACCOUNTS-140")]
	public async Task Frames_BeyondTheWindowOrUnasked_AreViolations()
	{
		using MemoryStream channel = new();
		using SshUserLink link = new(channel);
		await using SshUserStreamEnd end = new(link, 1);

		for (int i = 0; i < SshUserLink.WINDOW; i++)
		{
			end.Receive(SshUserFrame.StreamData, [1]);
		}

		_ = Assert.Throws<IOException>(() => end.Receive(SshUserFrame.StreamData, [1]));
		_ = Assert.Throws<IOException>(() => end.Receive(SshUserFrame.StreamData, []));
		_ = Assert.Throws<IOException>(() => end.Receive(SshUserFrame.StreamCredit, []));
		_ = Assert.Throws<IOException>(() => end.Receive(SshUserFrame.Output, [1]));
	}
}
