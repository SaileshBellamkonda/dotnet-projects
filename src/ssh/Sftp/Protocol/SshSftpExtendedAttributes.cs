// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Protocol;

/// <summary>The extended pairs that end an <c>ATTRS</c> structure in every version.</summary>
/// <remarks>
/// <para>
/// The pairs are kept as they are. What to do with one that is not known is for whoever sets the attributes to decide.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 5; draft-ietf-secsh-filexfer-13 section 7.
/// </para>
/// </remarks>
internal static class SshSftpExtendedAttributes
{
	public static List<SshSftpExtendedAttribute> Read(ref SshDataReader reader, ReadOnlyMemory<byte> packet)
	{
		uint count = reader.ReadUInt32();

		// Each pair has at least the two lengths.
		if (count > reader.Remaining / (2 * sizeof(uint)))
		{
			throw SshSftpCodec.Bad("A packet cannot hold as many attributes as it says.");
		}

		List<SshSftpExtendedAttribute> pairs = new((int)count);

		for (uint i = 0; i < count; i++)
		{
			string name = reader.ReadText();
			pairs.Add(new SshSftpExtendedAttribute(name, SshSftpCodec.ReadBytes(ref reader, packet)));
		}

		return pairs;
	}

	public static void Write(ref SshDataWriter writer, IReadOnlyList<SshSftpExtendedAttribute> pairs)
	{
		writer.WriteUInt32((uint)pairs.Count);

		foreach (SshSftpExtendedAttribute pair in pairs)
		{
			SshSftpText.Write(ref writer, pair.Name);
			writer.WriteString(pair.Value.Span);
		}
	}
}
