// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Numerics;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Signers.Pkcs11.Doubles;

/// <summary>A module with one token in memory, which keeps what the signer does with it.</summary>
internal sealed class ModuleDouble : ISshPkcs11ModuleLoader, IDisposable
{
	public const string PATH = "/opt/test/pkcs11-double.so";
	public const string PIN = "739251";

	private readonly Dictionary<string, AsymmetricAlgorithm> _keys = [];
	private int _active;
	private int _signs;
	private int _open;

	public ConcurrentQueue<string> Loaded { get; } = new();

	public ConcurrentQueue<byte[]> Logins { get; } = new();

	public int Signs => _signs;

	/// <summary>The sessions and modules that are open.</summary>
	public int Open => _open;

	/// <summary>Whether the token is gone when a signature is asked for.</summary>
	public bool Removed { get; set; }

	/// <summary>Whether two calls ever overlapped on a session.</summary>
	public bool Overlapped { get; private set; }

	/// <summary>Replaces the signature of an ECDSA key with one of an odd length.</summary>
	public bool OddSignature { get; set; }

	/// <summary>Signs again until r or s shows each shape the conversion to mpint has to get right.</summary>
	public bool AwkwardSignature { get; set; }

	public ECDsa AddEcdsa(string label, ECCurve? curve = null)
	{
		ECDsa key = ECDsa.Create(curve ?? ECCurve.NamedCurves.nistP256);
		_keys.Add(label, key);

		return key;
	}

	public RSA AddRsa(string label)
	{
		RSA key = RSA.Create(3072);
		_keys.Add(label, key);

		return key;
	}

	/// <summary>Puts another key of the same kind under a label, as a token that was set up again has.</summary>
	public void ReplaceEcdsa(string label)
	{
		_keys[label].Dispose();
		_keys[label] = ECDsa.Create(ECCurve.NamedCurves.nistP256);
	}

	public ISshPkcs11Module Load(string modulePath)
	{
		Loaded.Enqueue(modulePath);
		Interlocked.Increment(ref _open);

		return new Module(this);
	}

	public void Dispose()
	{
		foreach (AsymmetricAlgorithm key in _keys.Values)
		{
			key.Dispose();
		}
	}

	public static SshPublicKey PublicKeyOf(AsymmetricAlgorithm key)
	{
		if (key is RSA rsa)
		{
			RSAParameters values = rsa.ExportParameters(includePrivateParameters: false);
			byte[] blob = new PeerDataWriter()
				.WriteString("ssh-rsa")
				.WriteMpint(new BigInteger(values.Exponent!, isUnsigned: true, isBigEndian: true))
				.WriteMpint(new BigInteger(values.Modulus!, isUnsigned: true, isBigEndian: true))
				.ToArray();

			return new SshPublicKey { KeyType = "ssh-rsa", Blob = blob };
		}

		ECDsa ecdsa = (ECDsa)key;
		ECPoint point = ecdsa.ExportParameters(includePrivateParameters: false).Q;
		string curve = $"nistp{ecdsa.KeySize}";
		byte[] encoded = new PeerDataWriter()
			.WriteString("ecdsa-sha2-" + curve)
			.WriteString(curve)
			.WriteString([4, .. point.X!, .. point.Y!])
			.ToArray();

		return new SshPublicKey { KeyType = "ecdsa-sha2-" + curve, Blob = encoded };
	}

	private static SshKeyException Failure(SshKeyFailure failure, string message) => new(message) { Failure = failure };

	private static HashAlgorithmName HashOf(ECDsa key) =>
		key.KeySize switch { 256 => HashAlgorithmName.SHA256, 384 => HashAlgorithmName.SHA384, _ => HashAlgorithmName.SHA512 };

	// A value needs a zero byte before it when its first byte in use has the top bit set, and loses its leading zeros.
	private static bool IsAwkward(byte[] pair)
	{
		byte[] r = pair[..(pair.Length / 2)];
		byte[] s = pair[(pair.Length / 2)..];
		bool padded = Array.Exists([r, s], value => value.FirstOrDefault(part => part != 0) >= 0x80);
		bool shortened = r[0] == 0 || s[0] == 0;

		return padded && shortened;
	}

	private sealed class Module(ModuleDouble owner) : ISshPkcs11Module
	{
		private bool _closed;

		public ISshPkcs11Session OpenSession(string? tokenLabel)
		{
			Interlocked.Increment(ref owner._open);

			return new Session(owner);
		}

		public void Dispose()
		{
			if (!_closed)
			{
				_closed = true;
				Interlocked.Decrement(ref owner._open);
			}
		}
	}

	private sealed class Session(ModuleDouble owner) : ISshPkcs11Session
	{
		private bool _loggedIn;
		private bool _closed;

		public SshPkcs11Key? FindKey(string keyLabel) => owner._keys.TryGetValue(keyLabel, out AsymmetricAlgorithm? key)
			? new SshPkcs11Key { PublicKey = PublicKeyOf(key), Handle = (ulong)owner._keys.Keys.ToList().IndexOf(keyLabel) + 1 }
			: null;

		public void Login(ReadOnlySpan<byte> pin)
		{
			owner.Logins.Enqueue(pin.ToArray());

			if (!pin.SequenceEqual(System.Text.Encoding.UTF8.GetBytes(PIN)))
			{
				throw Failure(SshKeyFailure.WrongPin, "The token refused the PIN.");
			}

			_loggedIn = true;
		}

		public byte[] Sign(SshPkcs11Key key, string algorithm, ReadOnlySpan<byte> data)
		{
			if (Interlocked.Increment(ref owner._active) > 1)
			{
				owner.Overlapped = true;
			}

			try
			{
				Interlocked.Increment(ref owner._signs);
				Thread.Sleep(2);

				if (owner.Removed)
				{
					_loggedIn = false;

					throw Failure(SshKeyFailure.DeviceRemoved, "The token was removed.");
				}

				if (!_loggedIn)
				{
					throw Failure(SshKeyFailure.Unspecified, "No user is logged in.");
				}

				AsymmetricAlgorithm found = owner._keys.Values.ElementAt((int)key.Handle - 1);

				return found is RSA rsa
					? rsa.SignData(data.ToArray(), algorithm == "rsa-sha2-256" ? HashAlgorithmName.SHA256 : HashAlgorithmName.SHA512, RSASignaturePadding.Pkcs1)
					: SignEcdsa((ECDsa)found, data.ToArray());
			}
			finally
			{
				Interlocked.Decrement(ref owner._active);
			}
		}

		public void Dispose()
		{
			if (!_closed)
			{
				_closed = true;
				Interlocked.Decrement(ref owner._open);
			}
		}

		private byte[] SignEcdsa(ECDsa key, byte[] data)
		{
			for (int attempt = 0; attempt < 100_000; attempt++)
			{
				byte[] pair = key.SignData(data, HashOf(key), DSASignatureFormat.IeeeP1363FixedFieldConcatenation);

				if (owner.OddSignature)
				{
					return pair[1..];
				}

				if (!owner.AwkwardSignature || IsAwkward(pair))
				{
					return pair;
				}
			}

			throw new InvalidOperationException("No signature of the wanted shape came up.");
		}
	}
}

/// <summary>Gives a PIN in a fresh array each time and keeps the arrays it gave.</summary>
internal sealed class PinDouble(string pin = ModuleDouble.PIN) : ISshPkcs11PinProvider
{
	public ConcurrentQueue<char[]> Given { get; } = new();

	public ValueTask<char[]?> GetPinAsync(SshPkcs11PinRequest request, CancellationToken cancellationToken = default)
	{
		char[] copy = pin.ToCharArray();
		Given.Enqueue(copy);

		return ValueTask.FromResult<char[]?>(copy);
	}
}
