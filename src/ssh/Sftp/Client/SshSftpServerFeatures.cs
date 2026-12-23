// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>What the server's answer to <c>INIT</c> says it can do.</summary>
/// <remarks>
/// <para>
/// Version 6 lists the open flags and lock combinations a server has in <c>supported2</c>; a server that sends none has
/// no optional one. Versions 4 and 5 say what a server cannot do when it is asked.
/// </para>
/// <para>
/// Where the drafts leave a question open: a version 6 server without <c>supported2</c> is taken to have no open flag at
/// all, appending and text among them. A line end of no or of more than 16 bytes is not converted, and a file is then not
/// opened as text.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-04 section 4; draft-ietf-secsh-filexfer-13 sections 5 and 8.
/// </para>
/// </remarks>
internal sealed class SshSftpServerFeatures
{
	private const string SUPPORTED = "supported2";
	private const string NEWLINE = "newline";
	private const int LONGEST_NEWLINE = 16;

	// The flags of an open that lock: read, write, delete and advisory, which a vector lists by their combination.
	private const uint LOCK_FLAGS = 0x3C0;
	private const int LOCK_SHIFT = 6;

	private readonly int _version;
	private readonly (uint OpenFlags, int OpenLocks, int Locks)? _supported;

	public SshSftpServerFeatures(int version, IReadOnlyList<SshSftpExtension> extensions)
	{
		_version = version;
		Newline = "\r\n"u8.ToArray();

		foreach (SshSftpExtension extension in extensions)
		{
			if (version >= 4 && extension.Name == NEWLINE)
			{
				Newline = extension.Data.Length is > 0 and <= LONGEST_NEWLINE ? extension.Data.ToArray() : default;
			}
			else if (version >= 6 && extension.Name == SUPPORTED)
			{
				_supported = ReadSupported(extension.Data.Span);
			}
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

	// Only the fields that are used; attribute mask, attribute bits, access mask and read size are passed over.
	private static (uint OpenFlags, int OpenLocks, int Locks) ReadSupported(ReadOnlySpan<byte> data)
	{
		try
		{
			SshDataReader reader = new(data);
			_ = reader.ReadUInt32();
			_ = reader.ReadUInt32();
			uint openFlags = reader.ReadUInt32();
			_ = reader.ReadUInt32();
			_ = reader.ReadUInt32();
			int openLocks = (reader.ReadByte() << 8) | reader.ReadByte();
			int locks = (reader.ReadByte() << 8) | reader.ReadByte();

			return (openFlags, openLocks, locks);
		}
		catch (SshException failure)
		{
			throw new SshSftpException("The server's list of what it supports is cut short.", failure) { Status = SshSftpStatusCode.BadMessage };
		}
	}
}
