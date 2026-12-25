// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Text;

namespace GoldBull.Ssh.Server.Doubles;

/// <summary>Reads what a server sent in clear before it closed a connection.</summary>
/// <remarks>
/// <para>
/// Specification: RFC 4253 sections 4.2, 6 and 11.1.
/// </para>
/// </remarks>
internal static class Refusal
{
	// Key exchange names travel in the clear and each names its hash, so none may appear.
	public static void AssertNoKeyExchange(string received) => Assert.DoesNotContain("-sha", received, StringComparison.Ordinal);

	/// <summary>Checks that the server turned the client away with a reason and did no key exchange work.</summary>
	public static void AssertRefused(string received, SshDisconnectReason reason)
	{
		AssertNoKeyExchange(received);
		Assert.Equal(reason, ReasonIn(received));
	}

	// The identification line, then unencrypted packets: four bytes of length, one of padding length and the payload.
	public static SshDisconnectReason ReasonIn(string received)
	{
		Assert.StartsWith("SSH-2.0-", received, StringComparison.Ordinal);
		ReadOnlySpan<byte> packets = Encoding.Latin1.GetBytes(received[(received.IndexOf('\n', StringComparison.Ordinal) + 1)..]);

		while (packets.Length >= 10)
		{
			if (packets[5] == SshMessageNumbers.DISCONNECT)
			{
				return (SshDisconnectReason)BinaryPrimitives.ReadUInt32BigEndian(packets[6..]);
			}

			packets = packets[(4 + (int)BinaryPrimitives.ReadUInt32BigEndian(packets))..];
		}

		Assert.Fail("No disconnect message followed the identification line.");

		return default;
	}
}
