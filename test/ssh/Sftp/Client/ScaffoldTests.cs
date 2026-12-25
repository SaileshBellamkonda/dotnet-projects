// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Reflection;

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>
/// Keeps the test project runnable until it has tests of its own, because a run without tests fails.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScaffoldTests
{
	[Fact]
	public void ProjectUnderTest_Loads()
	{
		Assembly assembly = Assembly.Load("GoldBull.Ssh.Sftp.Client");

		Assert.Equal("GoldBull.Ssh.Sftp.Client", assembly.GetName().Name);
	}
}
