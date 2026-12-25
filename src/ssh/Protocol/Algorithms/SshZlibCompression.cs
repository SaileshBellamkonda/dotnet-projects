// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.IO.Compression;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Protocol.Algorithms;

/// <summary>zlib compression, from the start or once authentication has succeeded. Neither is offered by default.</summary>
/// <remarks>
/// <para>
/// The stream of one direction spans its packets, and every packet is flushed so that it can be decompressed when it
/// arrives. New keys start a new stream.
/// </para>
/// <para>
/// Specification: RFC 4253 section 6.2; draft-miller-secsh-compression-delayed-00 section 3.
/// </para>
/// </remarks>
public sealed class SshZlibCompression : ISshCompressionAlgorithm
{
	private SshZlibCompression(string name, bool startsAfterAuthentication)
	{
		Name = name;
		StartsAfterAuthentication = startsAfterAuthentication;
	}

	/// <summary>Gets <c>zlib</c>.</summary>
	/// <value>Compression from the first packet after the key exchange.</value>
	public static SshZlibCompression Zlib { get; } = new("zlib", false);

	/// <summary>Gets <c>zlib@openssh.com</c>.</summary>
	/// <value>Compression from the first packet after authentication has succeeded.</value>
	[Experimental("GBSSH003", UrlFormat = "https://saileshbellamkonda.github.io/dotnet-projects/ssh/delayed-compression.html")]
	public static SshZlibCompression Delayed { get; } = new("zlib@openssh.com", true);

	/// <inheritdoc />
	public string Name { get; }

	/// <inheritdoc />
	public bool StartsAfterAuthentication { get; }

	/// <inheritdoc />
	public ISshCompressor CreateCompressor() => new Compressor();

	/// <inheritdoc />
	public ISshDecompressor CreateDecompressor() => new Decompressor();

	private sealed class Compressor : ISshCompressor
	{
		private readonly MemoryStream _compressed = new();
		private readonly ZLibStream _deflater;

		public Compressor() => _deflater = new ZLibStream(_compressed, CompressionLevel.Optimal, leaveOpen: true);

		public void Compress(ReadOnlySpan<byte> payload, IBufferWriter<byte> output)
		{
			ArgumentNullException.ThrowIfNull(output);
			_deflater.Write(payload);

			// The .NET flush is zlib's sync flush, which ends the block and sends every byte of the packet.
			// Gap ALG-G8.
			_deflater.Flush();
			Span<byte> produced = _compressed.GetBuffer().AsSpan(0, (int)_compressed.Length);
			output.Write(produced);
			CryptographicOperations.ZeroMemory(produced);
			_compressed.SetLength(0);
		}

		public void Dispose()
		{
			_deflater.Dispose();
			_compressed.Dispose();
		}
	}

	private sealed class Decompressor : ISshDecompressor
	{
		private const int CHUNK = 4096;

		private readonly MemoryStream _input = new();
		private readonly ZLibStream _inflater;

		public Decompressor() => _inflater = new ZLibStream(_input, CompressionMode.Decompress, leaveOpen: true);

		public void Decompress(ReadOnlySpan<byte> data, IBufferWriter<byte> output, int maximumLength)
		{
			ArgumentNullException.ThrowIfNull(output);
			ArgumentOutOfRangeException.ThrowIfNegative(maximumLength);

			// The inflater reads the input to its end and keeps the stream state for the next packet.
			_input.SetLength(0);
			_input.Write(data);
			_input.Position = 0;
			int total = 0;

			try
			{
				while (total < maximumLength)
				{
					int remaining = maximumLength - total;
					Span<byte> room = output.GetSpan(Math.Min(CHUNK, remaining));
					int read = _inflater.Read(room[..Math.Min(room.Length, remaining)]);

					if (read == 0)
					{
						break;
					}

					output.Advance(read);
					total += read;
				}

				if (total == maximumLength && _inflater.ReadByte() >= 0)
				{
					throw Refused("The decompressed payload is longer than allowed.", null);
				}
			}
			catch (Exception exception) when (exception is InvalidDataException or IOException)
			{
				throw Refused("The compressed data is corrupt.", exception);
			}
			finally
			{
				// The compressed data of a packet is as secret as the packet; what the inflater keeps of it cannot be reached.
				CryptographicOperations.ZeroMemory(_input.GetBuffer().AsSpan(0, (int)_input.Length));
			}

			// Every payload has a message number, so no output means a cut or finished stream.
			if (total == 0)
			{
				throw Refused("The compressed data carries no payload.", null);
			}
		}

		public void Dispose()
		{
			_inflater.Dispose();
			_input.Dispose();
		}

		private static SshException Refused(string message, Exception? inner) =>
			new(message, inner) { DisconnectReason = SshDisconnectReason.CompressionError };
	}
}
