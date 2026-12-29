// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>Compares a part of a local stream with the hash the server makes of its file.</summary>
/// <remarks>
/// <para>
/// Only hashes of the SHA-2 family are asked for. An answer that is a status, names another algorithm or holds a hash of
/// another length is a comparison that could not be made, which counts as a difference.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-extensions-00 section 3.
/// </para>
/// </remarks>
internal static class SshSftpContentCheck
{
	// Gap SFT-G10.
	private const string ALGORITHMS = "sha256,sha384,sha512";

	private const int BLOCK = 65536;

	/// <summary>Gets the request for one hash over the first bytes of an open file.</summary>
	public static SshSftpExtendedMessage OfHandle(ReadOnlyMemory<byte> handle, long length) =>
		Request(SshSftpKnownExtensions.CHECK_FILE_HANDLE, handle.Span, length);

	/// <summary>Gets the request for one hash over the first bytes of the file at a path.</summary>
	public static SshSftpExtendedMessage OfPath(string path, long length) =>
		Request(SshSftpKnownExtensions.CHECK_FILE_NAME, SshSftpKnownExtensions.Encoded(path), length);

	public static async ValueTask<bool> MatchesAsync(
		SshSftpSession session,
		SshSftpExtendedMessage request,
		Stream local,
		long start,
		long length,
		CancellationToken cancellationToken)
	{
		SshSftpPendingRequest pending = await session.PostAsync(request, abandoned: null, admit: null, cancellationToken).ConfigureAwait(false);

		if (await pending.Reply.ConfigureAwait(false) is not SshSftpExtendedReplyMessage reply)
		{
			return false;
		}

		(HashAlgorithmName? algorithm, ReadOnlyMemory<byte> theirs) = Read(reply.Data);

		if (algorithm is not HashAlgorithmName name)
		{
			return false;
		}

		using IncrementalHash hash = IncrementalHash.CreateHash(name);

		if (theirs.Length != hash.HashLengthInBytes)
		{
			return false;
		}

		byte[] block = ArrayPool<byte>.Shared.Rent(BLOCK);

		try
		{
			local.Position = start;

			for (long left = length; left > 0;)
			{
				int read = await local.ReadAsync(block.AsMemory(0, (int)Math.Min(left, BLOCK)), cancellationToken).ConfigureAwait(false);

				if (read == 0)
				{
					return false;
				}

				hash.AppendData(block, 0, read);
				left -= read;
			}
		}
		finally
		{
			ArrayPool<byte>.Shared.Return(block, clearArray: true);
		}

		return hash.GetHashAndReset().AsSpan().SequenceEqual(theirs.Span);
	}

	// Block size 0 asks for one hash over the whole range.
	private static SshSftpExtendedMessage Request(string name, ReadOnlySpan<byte> target, long length)
	{
		ArrayBufferWriter<byte> data = new();
		SshDataWriter writer = new(data);
		writer.WriteString(target);
		writer.WriteString(SshSftpKnownExtensions.Encoded(ALGORITHMS));
		writer.WriteUInt64(0);
		writer.WriteUInt64((ulong)length);
		writer.WriteUInt32(0);

		return new SshSftpExtendedMessage(0, name, data.WrittenMemory);
	}

	// The algorithm and then the hash, without a length of its own.
	private static (HashAlgorithmName? Algorithm, ReadOnlyMemory<byte> Hash) Read(ReadOnlyMemory<byte> data)
	{
		try
		{
			SshDataReader reader = new(data.Span);
			string name = reader.ReadText();
			HashAlgorithmName? algorithm = name switch
			{
				"sha256" => HashAlgorithmName.SHA256,
				"sha384" => HashAlgorithmName.SHA384,
				"sha512" => HashAlgorithmName.SHA512,
				_ => null,
			};

			return (algorithm, data[^reader.Remaining..]);
		}
		catch (SshException failure)
		{
			throw new SshSftpException("The server's hash of a file is not well formed.", failure) { Status = SshSftpStatusCode.BadMessage };
		}
	}
}
