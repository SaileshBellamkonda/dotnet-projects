// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server.Tests;

/// <summary>The operations on the files of an account that the processes of a separated server send each other.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AccountMessageTests
{
	public static TheoryData<byte> Operations => [.. Enum.GetValues<SshSftpAccountOperation>().Select(static operation => (byte)operation)];

	[Theory]
	[MemberData(nameof(Operations))]
	[Trait("Case", "TC-MONITOR-002")]
	public void FileOperation_ReadBack_EqualsWhatWasWritten(byte operation)
	{
		byte[] written = new SshSftpAccountRequest
		{
			Operation = (SshSftpAccountOperation)operation,
			Handle = 1,
			Path = "/a",
			TargetPath = "/b",
			Offset = 2,
			Length = 3,
			Flags = 4,
			Data = new byte[] { 5 },
			Attributes = new SshSftpAttributes { Permissions = 6, ExtendedAttributes = [new SshSftpExtendedAttribute("a@b", new byte[] { 7 })] },
		}.Encode();

		byte[] again = SshSftpAccountRequest.Decode(written).Encode();

		Assert.Equal(written, again);
	}

	// The sender is not trusted: a value without a meaning, a message cut short and one with bytes left over are refused.
	[Fact]
	[Trait("Case", "TC-MONITOR-014")]
	public void FileOperation_WithoutAMeaning_IsRefused()
	{
		byte[] written = new SshSftpAccountRequest().Encode();
		byte[][] refused =
		[
			new SshSftpAccountRequest { Operation = (SshSftpAccountOperation)99 }.Encode(),
			new SshSftpAccountRequest { Offset = -1 }.Encode(),
			new SshSftpAccountRequest { Operation = SshSftpAccountOperation.ReadFile, Length = SshSftpAccountRequest.BLOCK + 1 }.Encode(),
			written[..^1],
			[.. written, 0],
			// A path said to be far longer than the message.
			[1, 0, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF, 0x07],
		];

		foreach (byte[] message in refused)
		{
			_ = Assert.Throws<SshSftpException>(() => SshSftpAccountRequest.Decode(message));
		}
	}
}
