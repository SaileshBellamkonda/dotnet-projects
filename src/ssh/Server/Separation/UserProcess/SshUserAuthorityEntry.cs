// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Text;

namespace GoldBull.Ssh.Server.Separation.UserProcess;

/// <summary>One entry of an X authority file, written where the system has no <c>xauth</c> to write it.</summary>
/// <remarks>
/// <para>
/// A file is its entries one after another. An entry is the family, then the address, the display number, the name of the
/// authorization protocol and its data, each behind its length; the family and the lengths are two octets, the most
/// significant first. The family for any address matches whatever a client looks for, so no name of the loopback host is
/// guessed.
/// </para>
/// <para>
/// No document defines the format. It is taken from the X.Org library libXau, <c>XauWriteAuth</c>,
/// <c>XauGetBestAuthByAddr</c> and <c>FamilyWild</c> of <c>X11/Xauth.h</c>; no code of it is copied.
/// </para>
/// <para>Specification: none (GoldBull design); <c>docs/dev/ssh/README.md</c>.</para>
/// </remarks>
internal static class SshUserAuthorityEntry
{
	private const ushort FAMILY_WILD = 65535;

	/// <summary>Writes an entry for any address of a display.</summary>
	/// <param name="display">The display number, in digits.</param>
	/// <param name="protocol">The name of the authorization protocol.</param>
	/// <param name="cookie">The data of the authorization.</param>
	/// <returns>The entry, or <see langword="null"/> when one of them cannot be written.</returns>
	public static byte[]? Encode(string display, string protocol, ReadOnlySpan<byte> cookie)
	{
		if (display.Length is 0 or > 10 || !display.All(char.IsAsciiDigit)
			|| protocol.Length is 0 or > ushort.MaxValue || !Ascii.IsValid(protocol)
			|| cookie.Length is 0 or > ushort.MaxValue)
		{
			return null;
		}

		byte[] entry = new byte[(5 * sizeof(ushort)) + display.Length + protocol.Length + cookie.Length];
		BinaryPrimitives.WriteUInt16BigEndian(entry, FAMILY_WILD);
		// The address is empty.
		Span<byte> rest = Counted(entry.AsSpan(sizeof(ushort)), []);
		rest = Counted(rest, Encoding.ASCII.GetBytes(display));
		rest = Counted(rest, Encoding.ASCII.GetBytes(protocol));
		_ = Counted(rest, cookie);

		return entry;
	}

	private static Span<byte> Counted(Span<byte> to, ReadOnlySpan<byte> value)
	{
		BinaryPrimitives.WriteUInt16BigEndian(to, (ushort)value.Length);
		value.CopyTo(to[sizeof(ushort)..]);

		return to[(sizeof(ushort) + value.Length)..];
	}
}
