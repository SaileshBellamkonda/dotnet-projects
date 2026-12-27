// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.PublicKeys;

/// <summary>
/// A request of a client, read in full.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4819 section 4; RFC 7076 sections 4 and 5.
/// </para>
/// </remarks>
internal sealed class SshPublicKeyRequest
{
	private SshPublicKeyRequest(string name) => Name = name;

	public string Name { get; }

	/// <summary>Gets the algorithm of a key or the format of a certificate.</summary>
	public string Format { get; private set; } = string.Empty;

	public byte[] Blob { get; private set; } = [];

	public bool Overwrite { get; private set; }

	public List<SshAuthorizedKeyOption> Attributes { get; } = [];

	/// <summary>Makes a request that another process already read.</summary>
	public static SshPublicKeyRequest Create(string name, string format, byte[] blob, bool overwrite, IEnumerable<SshAuthorizedKeyOption> attributes)
	{
		SshPublicKeyRequest request = new(name) { Format = format, Blob = blob, Overwrite = overwrite };
		request.Attributes.AddRange(attributes);

		return request;
	}

	/// <summary>Reads a request. An unknown one, or one the version does not have, is read as far as its name.</summary>
	/// <param name="packet">The packet without its length.</param>
	/// <param name="version">The version both sides use.</param>
	/// <param name="maximumAttributes">The most attributes a request may carry.</param>
	/// <returns>The request.</returns>
	/// <exception cref="SshException">Thrown when the packet is not the request its name says.</exception>
	public static SshPublicKeyRequest Parse(ReadOnlySpan<byte> packet, int version, int maximumAttributes)
	{
		SshDataReader reader = new(packet);
		SshPublicKeyRequest request = new(reader.ReadName());
		bool extended = version >= 3;

		switch (request.Name)
		{
			case SshPublicKeyWireNames.ADD:
			case SshPublicKeyWireNames.ADD_CERTIFICATE when extended:
				request.ReadKey(ref reader);
				request.Overwrite = reader.ReadBoolean();
				request.ReadAttributes(ref reader, maximumAttributes, critical: true);
				break;

			case SshPublicKeyWireNames.REMOVE:
				request.ReadKey(ref reader);

				if (extended && reader.Remaining > 0)
				{
					request.ReadAttributes(ref reader, maximumAttributes, critical: true);
				}

				break;

			case SshPublicKeyWireNames.LIST:
				if (extended && reader.Remaining > 0)
				{
					request.ReadAttributes(ref reader, maximumAttributes, critical: true);
				}

				break;

			case SshPublicKeyWireNames.REMOVE_CERTIFICATE when extended:
				request.ReadKey(ref reader);
				request.ReadAttributes(ref reader, maximumAttributes, critical: false);
				break;

			case SshPublicKeyWireNames.LIST_ATTRIBUTES:
			case SshPublicKeyWireNames.LIST_CERTIFICATES when extended:
			case SshPublicKeyWireNames.LIST_NAMESPACES when extended:
				break;

			default:
				return request;
		}

		return reader.Remaining == 0 ? request : throw new SshException("A request of the public key subsystem has more data than it takes.");
	}

	private void ReadKey(ref SshDataReader reader)
	{
		Format = reader.ReadName();
		Blob = reader.ReadString().ToArray();
	}

	private void ReadAttributes(ref SshDataReader reader, int maximum, bool critical)
	{
		uint count = reader.ReadUInt32();

		if (count > (uint)maximum)
		{
			throw new SshException("A request of the public key subsystem has too many attributes.");
		}

		for (uint index = 0; index < count; index++)
		{
			string name = reader.ReadName();
			string value = reader.ReadText();
			Attributes.Add(new SshAuthorizedKeyOption(name, value, critical && reader.ReadBoolean()));
		}
	}
}
