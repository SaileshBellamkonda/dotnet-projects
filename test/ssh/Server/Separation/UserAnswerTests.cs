// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Separation.UserProcess;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>What the server takes from the process of an account about sockets; that process is not trusted.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class UserAnswerTests
{
	[Theory]
	[Trait("Case", "TC-ACCOUNTS-144")]
	[InlineData("10.0.0.1", 80, "10.0.0.1", 80, true)]
	[InlineData("10.0.0.1", 0, "10.0.0.1", 40000, true)]
	[InlineData("10.0.0.1", 80, "10.0.0.1", 81, false)]
	[InlineData("10.0.0.1", 80, "0.0.0.0", 80, false)]
	[InlineData("localhost", 0, "localhost", 0, false)]
	public void Listener_ElsewhereThanAsked_IsRefused(string asked, int askedPort, string answered, int answeredPort, bool taken) =>
		Assert.Equal(taken, SshUserPrograms.IsAsAsked(new(asked, askedPort), new(answered, answeredPort)));

	[Theory]
	[Trait("Case", "TC-ACCOUNTS-148")]
	[InlineData("", "/usr/bin/xauth")]
	[InlineData("/opt/x/xauth", "/opt/x/xauth")]
	[InlineData("xauth", null)]
	[InlineData("bin/xauth", null)]
	[InlineData("/nowhere/xauth", null)]
	public void Xauth_IsTakenFromAFullPathOnly(string configured, string? taken)
	{
		Assert.SkipUnless(OperatingSystem.IsLinux(), "The account process is a Linux one.");

		// Also there under a name without a path, which must not be taken.
		Assert.Equal(taken, SshUserAuthorityFile.Locate(configured, static path => path != "/nowhere/xauth"));
	}

	[Theory]
	[Trait("Case", "TC-ACCOUNTS-145")]
	[InlineData("", 0, true)]
	[InlineData("127.0.0.1", 40000, true)]
	[InlineData("::1", 1, true)]
	[InlineData("host.example", 1, false)]
	[InlineData("127.0.0.1", 65536, false)]
	[InlineData("127.0.0.1", -1, false)]
	public void Originator_ThatIsNoAddress_IsRefused(string address, int port, bool taken) =>
		Assert.Equal(taken, SshUserPrograms.IsOriginator(address, port));
}
