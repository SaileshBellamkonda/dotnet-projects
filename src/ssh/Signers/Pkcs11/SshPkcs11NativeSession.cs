// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Formats.Asn1;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Ssh.Signers.Pkcs11;

/// <summary>
/// A session on a token of a native module. A key is found by the label of its public key, which can be read without a
/// login, and its private key by the identifier the two share.
/// </summary>
/// <remarks>
/// <para>
/// Specification: <see href="https://docs.oasis-open.org/pkcs11/pkcs11-curr/v2.40/pkcs11-curr-v2.40.html">OASIS PKCS#11
/// Mechanisms v2.40</see>, sections 2.1 and 2.3; RFC 4253 section 6.6; RFC 5656 section 3.1.
/// </para>
/// </remarks>
internal sealed class SshPkcs11NativeSession(SshPkcs11Library library, ulong session) : ISshPkcs11Session
{
	private const uint PUBLIC_KEY = 2;
	private const uint PRIVATE_KEY = 3;
	private const uint CLASS = 0x0;
	private const uint LABEL = 0x3;
	private const uint KEY_TYPE = 0x100;
	private const uint ID = 0x102;
	private const uint MODULUS = 0x120;
	private const uint PUBLIC_EXPONENT = 0x122;
	private const uint EC_PARAMS = 0x180;
	private const uint EC_POINT = 0x181;
	private const ulong RSA = 0x0;
	private const ulong ELLIPTIC_CURVE = 0x3;
	private const uint SHA256_RSA_PKCS = 0x40;
	private const uint SHA512_RSA_PKCS = 0x42;
	private const uint ECDSA = 0x1041;

	// What the private key of each public key is found by.
	private readonly Dictionary<ulong, (uint Type, byte[] Value)> _partners = [];
	private bool _disposed;

	public SshPkcs11Key? FindKey(string keyLabel)
	{
		ArgumentNullException.ThrowIfNull(keyLabel);
		ObjectDisposedException.ThrowIf(_disposed, this);
		byte[] label = Encoding.UTF8.GetBytes(keyLabel);

		if (Only(PUBLIC_KEY, (LABEL, label), "public") is not ulong handle)
		{
			return null;
		}

		SshPublicKey key = Read(handle);
		byte[]? identifier = library.Attribute(session, handle, ID);
		_partners[handle] = identifier is { Length: > 0 } ? (ID, identifier) : (LABEL, label);

		return new SshPkcs11Key { PublicKey = key, Handle = handle };
	}

	public void Login(ReadOnlySpan<byte> pin)
	{
		ObjectDisposedException.ThrowIf(_disposed, this);
		library.Login(session, pin);
	}

	public byte[] Sign(SshPkcs11Key key, string algorithm, ReadOnlySpan<byte> data)
	{
		ArgumentNullException.ThrowIfNull(key);
		ObjectDisposedException.ThrowIf(_disposed, this);

		if (!_partners.TryGetValue(key.Handle, out (uint Type, byte[] Value) partner))
		{
			throw new ArgumentException("The key was not found by this session.", nameof(key));
		}

		ulong handle = Only(PRIVATE_KEY, partner, "private")
			?? throw new SshKeyException("The token has no private key for the public key.") { Failure = SshKeyFailure.KeyNotFound };

		// RSA hashes on the token; for ECDSA the token signs a hash, which every module with the key can do.
		return algorithm switch
		{
			"rsa-sha2-256" => library.Sign(session, handle, SHA256_RSA_PKCS, data),
			"rsa-sha2-512" => library.Sign(session, handle, SHA512_RSA_PKCS, data),
			"ecdsa-sha2-nistp256" => library.Sign(session, handle, ECDSA, SHA256.HashData(data)),
			"ecdsa-sha2-nistp384" => library.Sign(session, handle, ECDSA, SHA384.HashData(data)),
			"ecdsa-sha2-nistp521" => library.Sign(session, handle, ECDSA, SHA512.HashData(data)),
			_ => throw new SshKeyException($"The module does not sign '{algorithm}'.") { Failure = SshKeyFailure.AlgorithmNotSupported },
		};
	}

	public void Dispose()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;
		library.CloseSession(session);
		library.Release();
	}

	private static SshKeyException Malformed(string what, Exception? cause = null) =>
		new($"The token's {what} cannot be read.", cause) { Failure = SshKeyFailure.Malformed };

	private static SshKeyException Unsupported() =>
		new("The key is neither RSA nor ECDSA on nistp256, nistp384 or nistp521.") { Failure = SshKeyFailure.Unsupported };

	// Two keys under one label would leave the choice to the token.
	private ulong? Only(uint objectClass, (uint Type, byte[] Value) by, string kind)
	{
		byte[] wanted = new byte[Unsafe.SizeOf<CULong>()];

		if (wanted.Length == sizeof(uint))
		{
			BitConverter.TryWriteBytes(wanted, objectClass);
		}
		else
		{
			BitConverter.TryWriteBytes(wanted, (ulong)objectClass);
		}

		ulong[] found = library.Find(session, 2, (CLASS, wanted), by);

		return found.Length switch
		{
			0 => null,
			1 => found[0],
			_ => throw new SshKeyException($"The token has more than one {kind} key that matches.") { Failure = SshKeyFailure.KeyNotFound },
		};
	}

	private SshPublicKey Read(ulong handle)
	{
		byte[] type = library.Attribute(session, handle, KEY_TYPE) ?? throw Malformed("key type");
		ulong kind = type.Length == Unsafe.SizeOf<CULong>()
			? (type.Length == sizeof(uint) ? BitConverter.ToUInt32(type) : BitConverter.ToUInt64(type))
			: throw Malformed("key type");

		return kind switch
		{
			RSA => SshPkcs11Blobs.Rsa(Needed(handle, PUBLIC_EXPONENT, "public exponent"), Needed(handle, MODULUS, "modulus")),
			ELLIPTIC_CURVE => Curve(Needed(handle, EC_PARAMS, "curve"), Needed(handle, EC_POINT, "point")),
			_ => throw Unsupported(),
		};
	}

	private byte[] Needed(ulong handle, uint type, string what) => library.Attribute(session, handle, type) ?? throw Malformed(what);

	private static SshPublicKey Curve(byte[] parameters, byte[] point)
	{
		try
		{
			// The parameters are the object identifier of a named curve, the point an octet string.
			(string identifier, int width) = AsnDecoder.ReadObjectIdentifier(parameters, AsnEncodingRules.DER, out _) switch
			{
				"1.2.840.10045.3.1.7" => ("nistp256", 32),
				"1.3.132.0.34" => ("nistp384", 48),
				"1.3.132.0.35" => ("nistp521", 66),
				_ => throw Unsupported(),
			};
			byte[] uncompressed = AsnDecoder.ReadOctetString(point, AsnEncodingRules.DER, out _);

			return uncompressed.Length == (2 * width) + 1 && uncompressed[0] == 4
				? SshPkcs11Blobs.Ecdsa(identifier, uncompressed)
				: throw Malformed("point");
		}
		catch (AsnContentException exception)
		{
			throw Malformed("curve or point", exception);
		}
	}
}
