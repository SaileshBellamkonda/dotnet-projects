// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text;

using static GoldBull.Ssh.Sftp.Server.SshSftpExtensionNames;

namespace GoldBull.Ssh.Sftp.Server;

// Specification: draft-ietf-secsh-filexfer-04 section 4.3 (newline); draft-ietf-secsh-filexfer-05 section 4.4
// (supported); draft-ietf-secsh-filexfer-13 sections 5.3 to 5.5 (newline, supported2, versions and version-select);
// draft-ietf-secsh-filexfer-extensions-00 section 2 (vendor-id).
internal sealed partial class SshSftpServerSession
{
	// The disposition has the three low bits of the flags of an open.
	private const uint DISPOSITION = 0x7;

	// Reading, writing and appending data, and reading and writing attributes.
	private const uint ACCESS_MASK = 0x187;

	// Version 5 has no attribute flag above the bits, no attribute bit above "sync", and no open flag above the locks.
	private const uint ATTRIBUTES_OF_VERSION_5 = 0x3FD;
	private const uint ATTRIBUTE_BITS_OF_VERSION_5 = 0x7FF;
	private const uint OPEN_FLAGS_OF_VERSION_5 = 0x1FF;

	private const SshSftpOpenOptions BLOCKS_OF_VERSION_5 = SshSftpOpenOptions.BlockRead | SshSftpOpenOptions.BlockWrite
		| SshSftpOpenOptions.BlockDelete;

	// A request was answered, after which the version stays.
	private bool _answered;
	private bool _closing;

	// What a consumer's file system does is not known, so nothing is ruled out and it answers for itself.
	private static SshSftpSupport Undeclared => new(
		0xFFFD,
		0xFFF,
		SshSftpOpenOptions.Append | SshSftpOpenOptions.AtomicAppend | SshSftpOpenOptions.Text | SshSftpOpenOptions.NoFollow
			| SshSftpOpenOptions.DeleteOnClose,
		0xFFFF,
		0xFFFF);

	private SshSftpSupport Support => (files is SshSftpQuotaFileSystem counted ? counted.Inner : files) is ISshSftpDeclaredSupport declared
		? declared.Support
		: Undeclared with { OpenOptions = Undeclared.OpenOptions | limits.AllowedPrivilegedOpenOptions };

	// A temporary folder is made where the file system says, when it says anywhere.
	private bool Serves(string extension) => extensions.BuiltIn.Contains(extension)
		&& (extension != MAKE_TEMPORARY_FOLDER || files.TemporaryDirectory is ['/', ..]);

	// The names of the extended requests that are served, which versions 5 and 6 list.
	private IEnumerable<string> ServedRequests()
	{
		foreach (string name in (string[])[VENDOR_ID, CHECK_FILE, SPACE_AVAILABLE, HOME_DIRECTORY, COPY_FILE, COPY_DATA, MAKE_TEMPORARY_FOLDER])
		{
			if (Serves(name))
			{
				yield return name;
			}
		}

		foreach ((string name, _) in extensions.Added)
		{
			yield return name;
		}
	}

	private IEnumerable<string> ServedVersions() => Enumerable
		.Range(limits.MinimumVersion, limits.MaximumVersion - limits.MinimumVersion + 1)
		.Select(static version => version.ToString(CultureInfo.InvariantCulture));

	// Gap SFT-G8.
	private bool ListsVersions() => limits.MaximumVersion > limits.MinimumVersion && Serves(VERSION_SELECT) && Serves(VERSIONS);

	private List<SshSftpExtension> Announced()
	{
		List<SshSftpExtension> announced = [];

		// Text passes as it is, so the line end of this system is the one on the wire.
		if (limits.MaximumVersion >= 4)
		{
			announced.Add(new SshSftpExtension("newline", Encoding.ASCII.GetBytes(Environment.NewLine)));
		}

		if (ListsVersions())
		{
			announced.Add(new SshSftpExtension(VERSIONS, Encoding.ASCII.GetBytes(string.Join(',', ServedVersions()))));
		}

		if (_version == 5)
		{
			announced.Add(new SshSftpExtension("supported", SupportedByVersion5()));
		}

		// A client that selects version 6 afterwards has no other answer to read it from.
		if (limits.MaximumVersion >= 6)
		{
			announced.Add(new SshSftpExtension("supported2", Supported2()));
		}

		if (limits.VendorId is { } vendor && Serves(VENDOR_ID))
		{
			announced.Add(new SshSftpExtension(VENDOR_ID, VendorData(vendor)));
		}

		// Versions 3 and 4 have no list of requests, so each is named as an extension of its own.
		foreach (string name in ServedRequests())
		{
			if (extensions.Named(name) is { } added)
			{
				announced.Add(added.Announcement);
			}
			else if (name != VENDOR_ID)
			{
				announced.Add(new SshSftpExtension(name, "1"u8.ToArray()));
			}
		}

		return announced;
	}

	private ReadOnlyMemory<byte> SupportedByVersion5()
	{
		SshSftpSupport support = Support;
		SshSftpOpenOptions options = support.OpenOptions | (support.OpenLocks > 1 ? BLOCKS_OF_VERSION_5 : SshSftpOpenOptions.None);
		ArrayBufferWriter<byte> data = new();
		SshDataWriter writer = new(data);
		writer.WriteUInt32(support.AttributeFlags & ATTRIBUTES_OF_VERSION_5);
		writer.WriteUInt32(support.AttributeBits & ATTRIBUTE_BITS_OF_VERSION_5);
		writer.WriteUInt32((DISPOSITION | (uint)options) & OPEN_FLAGS_OF_VERSION_5);
		writer.WriteUInt32(ACCESS_MASK);
		writer.WriteUInt32(LONGEST_READ);

		// The names end the list, without a count.
		foreach (string name in ServedRequests())
		{
			writer.WriteString(Encoding.UTF8.GetBytes(name));
		}

		return data.WrittenMemory;
	}

	private ReadOnlyMemory<byte> Supported2()
	{
		SshSftpSupport support = Support;
		ArrayBufferWriter<byte> data = new();
		SshDataWriter writer = new(data);
		writer.WriteUInt32(support.AttributeFlags);
		writer.WriteUInt32(support.AttributeBits);
		writer.WriteUInt32(DISPOSITION | (uint)support.OpenOptions);
		writer.WriteUInt32(ACCESS_MASK);
		writer.WriteUInt32(LONGEST_READ);

		foreach (ushort vector in (ReadOnlySpan<ushort>)[support.OpenLocks, support.Locks])
		{
			writer.WriteByte((byte)(vector >> 8));
			writer.WriteByte((byte)vector);
		}

		// No extension of an attribute is known.
		writer.WriteUInt32(0);
		string[] requests = [.. ServedRequests()];
		writer.WriteUInt32((uint)requests.Length);

		foreach (string name in requests)
		{
			writer.WriteString(Encoding.UTF8.GetBytes(name));
		}

		return data.WrittenMemory;
	}

	private static ReadOnlyMemory<byte> VendorData(SshSftpVendorId vendor)
	{
		ArrayBufferWriter<byte> data = new();
		SshDataWriter writer = new(data);
		writer.WriteString(Encoding.UTF8.GetBytes(vendor.VendorName));
		writer.WriteString(Encoding.UTF8.GetBytes(vendor.ProductName));
		writer.WriteString(Encoding.UTF8.GetBytes(vendor.ProductVersion));
		writer.WriteUInt64(vendor.BuildNumber);

		return data.WrittenMemory;
	}

	// The first request alone may change the version, to one that was listed. Anything else ends the session.
	private SshSftpStatusMessage SelectVersion(SshSftpExtendedMessage message)
	{
		_closing = true;

		if (_answered || !ListsVersions())
		{
			return Status(message.RequestId, SshSftpStatusCode.Failure);
		}

		SshDataReader reader = new(message.Data.Span);
		string asked = Encoding.UTF8.GetString(reader.ReadString());

		if (!ServedVersions().Contains(asked, StringComparer.Ordinal))
		{
			return Status(message.RequestId, SshSftpStatusCode.Failure);
		}

		_version = int.Parse(asked, CultureInfo.InvariantCulture);
		_closing = false;

		return Status(message.RequestId, SshSftpStatusCode.Ok);
	}
}
