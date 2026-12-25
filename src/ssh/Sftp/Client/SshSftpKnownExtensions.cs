// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text;

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>The extensions of the extensions draft the client has calls for: their names and fields.</summary>
/// <remarks>
/// <para>
/// The draft does not say under which name a server announces them; the name of the request is taken, and it is what
/// <c>supported</c> and <c>supported2</c> list too. None of the names has a domain, which is how the request of a consumer
/// is told apart.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-extensions-00 sections 3 to 6 and 8.
/// </para>
/// </remarks>
internal static class SshSftpKnownExtensions
{
	public const string HOME_DIRECTORY = "home-directory";
	public const string MAKE_TEMPORARY_FOLDER = "make-temp-folder";
	public const string SPACE_AVAILABLE = "space-available";
	public const string COPY_FILE = "copy-file";

	// Announced as one name, asked for under two.
	public const string CHECK_FILE = "check-file";
	public const string CHECK_FILE_HANDLE = "check-file-handle";
	public const string CHECK_FILE_NAME = "check-file-name";

	private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	/// <summary>Gets a value that says whether the name is one a consumer defines, <c>name@domain</c>.</summary>
	public static bool IsConsumers(string name) => name.Contains('@', StringComparison.Ordinal);

	/// <summary>Gets a value that says whether the request is one of a consumer, whose reply is not read here.</summary>
	public static bool IsConsumers(SshSftpIdentifiedMessage request) =>
		request is SshSftpExtendedMessage extended && IsConsumers(extended.Name);

	/// <summary>Gets text as the bytes a packet holds.</summary>
	public static byte[] Encoded(string text) => Strict.GetBytes(text);

	/// <summary>Writes strings as the fields of a request.</summary>
	public static ReadOnlyMemory<byte> Fields(params ReadOnlySpan<string> texts)
	{
		ArrayBufferWriter<byte> data = new();
		SshDataWriter writer = new(data);

		foreach (string text in texts)
		{
			writer.WriteString(Strict.GetBytes(text));
		}

		return data.WrittenMemory;
	}

	public static ReadOnlyMemory<byte> CopyFields(string source, string target, bool overwrite)
	{
		ArrayBufferWriter<byte> data = new();
		data.Write(Fields(source, target).Span);
		SshDataWriter writer = new(data);
		writer.WriteBoolean(overwrite);

		return data.WrittenMemory;
	}

	/// <summary>Reads the reply to <c>space-available</c>, where 0 stands for a value that is not known.</summary>
	/// <param name="data">What follows the identifier.</param>
	/// <param name="version">The version in use; from 6 data after the fields is passed over.</param>
	/// <exception cref="SshSftpException">Thrown when the reply does not have the fields.</exception>
	public static SshSftpSpace ReadSpace(ReadOnlyMemory<byte> data, int version)
	{
		try
		{
			SshDataReader reader = new(data.Span);
			SshSftpSpace space = new()
			{
				BytesOnDevice = Known(reader.ReadUInt64()),
				UnusedBytesOnDevice = Known(reader.ReadUInt64()),
				BytesAvailableToUser = Known(reader.ReadUInt64()),
				UnusedBytesAvailableToUser = Known(reader.ReadUInt64()),
				BytesPerAllocationUnit = (uint?)Known(reader.ReadUInt32()),
			};

			return reader.Remaining == 0 || version >= 6 ? space : throw Bad(null);
		}
		catch (SshException failure) when (failure is not SshSftpException)
		{
			throw Bad(failure);
		}

		static ulong? Known(ulong value) => value == 0 ? null : value;

		static SshSftpException Bad(Exception? cause) =>
			new("The server's answer about its room is not well formed.", cause) { Status = SshSftpStatusCode.BadMessage };
	}
}
