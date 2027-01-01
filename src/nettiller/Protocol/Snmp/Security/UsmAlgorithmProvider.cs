// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace GoldBull.NetTiller.Protocol.Snmp.Security;

/// <summary>Tries each legacy algorithm once in the process, through the calls that the package makes.</summary>
[SuppressMessage("Security", "CA5351:Do Not Use Broken Cryptographic Algorithms", Justification = "The point is to learn whether the platform runs them.")]
internal sealed class UsmAlgorithmProvider : IUsmAlgorithmProvider
{
	private static readonly Lazy<Exception?> _md5 = new(TryMd5);

	private static readonly Lazy<Exception?> _des = new(TryDes);

	/// <summary>Gets the provider of this platform.</summary>
	public static UsmAlgorithmProvider Instance { get; } = new();

	/// <inheritdoc/>
	public Exception? ProbeMd5() => _md5.Value;

	/// <inheritdoc/>
	public Exception? ProbeDes() => _des.Value;

	private static Exception? TryMd5() => Try(static () =>
	{
		// A platform may refuse the one and not the other.
		_ = HMACMD5.HashData(new byte[16], new byte[1]);
		using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
		_ = hash.GetHashAndReset();
	});

	private static Exception? TryDes() => Try(static () =>
	{
		using DES des = DES.Create();
		des.SetKey([1, 2, 3, 4, 5, 6, 7, 8]);
		_ = des.EncryptCbc(new byte[8], new byte[8], PaddingMode.None);
	});

	private static Exception? Try(Action use)
	{
		try
		{
			use();
			return null;
		}
		catch (Exception exception) when (exception is CryptographicException or PlatformNotSupportedException)
		{
			return exception;
		}
	}
}
