// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// Tests of <see cref="TestProtocols"/>, the one vocabulary that the tests of NetTiller use to name the two first-party session protocols: its keys are the ones the protocol packages own.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TestProtocolsTests
{
	/// <summary>
	/// Verifies that the SSH key of the vocabulary is the key the SSH package owns, and that the descriptor of the SSH protocol carries it.
	/// </summary>
	[Fact]
	public void Ssh_IsTheKeyOfThePackage_AndOfItsDescriptor()
	{
		// Act
		string key = TestProtocols.SSH;
		string descriptorKey = SshTransportFactory.Descriptor.Key;

		// Assert
		Assert.Equal("ssh", key);
		Assert.Equal("ssh", descriptorKey);
	}
}
