// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>What the server's answer to <c>INIT</c> says it can do.</summary>
/// <remarks>
/// <para>
/// Version 6 lists the open flags and lock combinations a server has in <c>supported2</c>; a server that sends none has
/// no optional one. Version 5 can list its open flags, lock flags among them, in <c>supported</c>; without it, and in
/// version 4, the server says what it cannot do when it is asked.
/// </para>
/// <para>
/// Where the drafts leave a question open: a version 6 server without <c>supported2</c> is taken to have no open flag at
/// all, appending and text among them. A line end of no or of more than 16 bytes is not converted, and a file is then not
/// opened as text.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-04 section 4; draft-ietf-secsh-filexfer-05 section 4.4;
/// draft-ietf-secsh-filexfer-13 sections 5 and 8.
/// </para>
/// </remarks>
internal sealed class SshSftpServerFeatures
{
	private const string SUPPORTED_VERSION_5 = "supported";
	private const string SUPPORTED = "supported2";
	private const string NEWLINE = "newline";
	private const int LONGEST_NEWLINE = 16;

	// The flags of an open that lock: read, write, delete and advisory, which a vector lists by their combination.
	private const uint LOCK_FLAGS = 0x3C0;
	private const int LOCK_SHIFT = 6;

	private readonly int _version;
	private readonly (uint OpenFlags, int OpenLocks, int Locks)? _supported;
	private readonly uint? _openFlagsOfVersion5;

	// The extensions announced to INIT, and the extended requests versions 5 and 6 list among what they support.
	private readonly HashSet<string> _offered = new(StringComparer.Ordinal);

	public SshSftpServerFeatures(int version, IReadOnlyList<SshSftpExtension> extensions)
	{
		_version = version;
		Newline = "\r\n"u8.ToArray();

		foreach (SshSftpExtension extension in extensions)
		{
			_ = _offered.Add(extension.Name);

			if (version >= 4 && extension.Name == NEWLINE)
			{
				Newline = extension.Data.Length is > 0 and <= LONGEST_NEWLINE ? extension.Data.ToArray() : default;
			}
			else if (version == 5 && extension.Name == SUPPORTED_VERSION_5)
			{
				_openFlagsOfVersion5 = ReadList(extension.Data.Span, ReadSupportedByVersion5);
			}
			else if (version >= 6 && extension.Name == SUPPORTED)
			{
				_supported = ReadList(extension.Data.Span, ReadSupported);
			}
		}
	}

	private delegate T ListReader<T>(ref SshDataReader reader);

	/// <summary>Gets a value that says whether the server offered an extension.</summary>
	public bool Offers(string name) => _offered.Contains(name);

	/// <summary>Fails a request for an extension the server did not offer, before it is sent.</summary>
	/// <param name="name">The name of the extension.</param>
	public void Require(string name)
	{
		if (!_offered.Contains(name))
		{
			throw Unsupported($"The server does not offer the {name} extension.");
		}
	}

	/// <summary>Gets what ends a line in the text the server sends and takes.</summary>
	/// <value>Empty when the server names one that cannot be converted.</value>
	public ReadOnlyMemory<byte> Newline { get; }

	/// <summary>Fails an open on terms the server does not have, before it is sent.</summary>
	public void CheckOpen(SshSftpOpenRequest request)
	{
		uint options = (uint)request.Options;

		if ((request.Options & SshSftpOpenOptions.Text) != 0 && _version >= 4 && Newline.IsEmpty)
		{
			throw Unsupported("The server names a line end that cannot be converted.");
		}

		if (_openFlagsOfVersion5 is uint listed && (options & ~listed) != 0)
		{
			throw Unsupported("The server does not open on these terms.");
		}

		if (_version < 6 || options == 0)
		{
			return;
		}

		if (_supported is not { } supported
			|| (options & ~LOCK_FLAGS & ~supported.OpenFlags) != 0
			|| !Has(supported.OpenLocks, options & LOCK_FLAGS))
		{
			throw Unsupported("The server does not open on these terms.");
		}
	}

	/// <summary>Fails a lock or unlock the server does not have, before it is sent.</summary>
	/// <param name="modes">What is to be locked; <see cref="SshSftpLockModes.None"/> for an unlock.</param>
	public void CheckLock(SshSftpLockModes modes)
	{
		if (_version < 6 || _supported is not { } supported || !Has(supported.Locks, (uint)modes))
		{
			throw Unsupported("The server has no such lock.");
		}
	}

	// Bit n of a vector stands for the combination whose four flags read as n. No lock at all is always there.
	private static bool Has(int vector, uint flags) => flags == 0 || (vector & (1 << (int)(flags >> LOCK_SHIFT))) != 0;

	private static SshSftpException Unsupported(string message) => new(message) { Status = SshSftpStatusCode.OperationUnsupported };

	private static T ReadList<T>(ReadOnlySpan<byte> data, ListReader<T> read)
	{
		try
		{
			SshDataReader reader = new(data);

			return read(ref reader);
		}
		catch (SshException failure)
		{
			throw new SshSftpException("The server's list of what it supports is cut short.", failure) { Status = SshSftpStatusCode.BadMessage };
		}
	}

	// Only the open flags are used; the attribute mask and bits before them are passed over.
	private static uint ReadOpenFlags(ref SshDataReader reader)
	{
		_ = reader.ReadUInt32();
		_ = reader.ReadUInt32();

		return reader.ReadUInt32();
	}

	// Version 5 ends in the names of extensions, without a count.
	private uint ReadSupportedByVersion5(ref SshDataReader reader)
	{
		uint openFlags = ReadOpenFlags(ref reader);
		_ = reader.ReadUInt32();
		_ = reader.ReadUInt32();

		while (reader.Remaining > 0)
		{
			_ = _offered.Add(reader.ReadText());
		}

		return openFlags;
	}

	// The attribute mask, attribute bits, access mask, read size and attribute extensions are passed over.
	private (uint OpenFlags, int OpenLocks, int Locks) ReadSupported(ref SshDataReader reader)
	{
		uint openFlags = ReadOpenFlags(ref reader);
		_ = reader.ReadUInt32();
		_ = reader.ReadUInt32();
		int openLocks = (reader.ReadByte() << 8) | reader.ReadByte();
		int locks = (reader.ReadByte() << 8) | reader.ReadByte();

		for (uint left = reader.ReadUInt32(); left > 0; left--)
		{
			_ = reader.ReadString();
		}

		for (uint left = reader.ReadUInt32(); left > 0; left--)
		{
			_ = _offered.Add(reader.ReadText());
		}

		return (openFlags, openLocks, locks);
	}
}
