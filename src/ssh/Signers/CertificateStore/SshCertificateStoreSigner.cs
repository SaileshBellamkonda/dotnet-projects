// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Signers.CertificateStore;

/// <summary>
/// Signs with the private key of a certificate in the platform's certificate store, selected by thumbprint.
/// </summary>
/// <remarks>
/// <para>
/// The public key is the certificate's key as a plain SSH key, not an X.509 certificate key, so the certificate's
/// names, dates and issuer are not checked: the server decides whether it trusts the key. The private key is used where
/// the store keeps it and is never exported, so a key marked as not exportable works. No key but that of the
/// configured thumbprint is used; the other certificates the store hands over are released at once.
/// </para>
/// <para>
/// An RSA key signs <c>rsa-sha2-512</c> and <c>rsa-sha2-256</c>, never <c>ssh-rsa</c>; an ECDSA key signs the name of
/// its curve.
/// </para>
/// <para>
/// One signature is made at a time, on a pool thread. On Windows a key with strong protection or on a smart card can
/// show a prompt when it signs. A process without a desktop, such as a service, cannot show one, and signing fails or
/// waits. Cancellation ends the call but cannot close a prompt: the next call waits until it is answered. A key of
/// the machine's store also needs permission for the account to read it.
/// </para>
/// <para>
/// On Linux only <see cref="StoreLocation.CurrentUser"/> holds private keys: .NET keeps that store in files of the
/// user, and the machine's personal store cannot be opened. No prompt is shown and a key cannot be marked as not
/// exportable, so whoever can read the user's files can take it. The key is held by the signer from the start, so it
/// keeps signing after the certificate is removed from the store.
/// </para>
/// <para>
/// Specification: RFC 8332 section 3; RFC 5656 sections 3.1.2 and 6.2.
/// </para>
/// </remarks>
public sealed class SshCertificateStoreSigner : ISshSigner, IDisposable
{
	private const string RSA_SHA2_256 = "rsa-sha2-256";
	private const string RSA_SHA2_512 = "rsa-sha2-512";

	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The semaphore has nothing to release without a wait handle, and disposing it would strand a waiting call.")]
	private readonly SemaphoreSlim _turn = new(1, 1);
	private readonly Lock _state = new();
	private readonly string _thumbprint;
	private readonly AsymmetricAlgorithm _key;
	private readonly HashAlgorithmName _curveHash;
	private bool _signing;
	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="SshCertificateStoreSigner"/> class.</summary>
	/// <param name="thumbprint">
	/// The thumbprint of the certificate, as <see cref="X509Certificate2.Thumbprint"/> gives it. Case, spaces and the
	/// invisible marks a certificate viewer adds do not matter.
	/// </param>
	/// <param name="storeName">The store.</param>
	/// <param name="storeLocation">Whose store.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="thumbprint"/> is <see langword="null"/> or blank.</exception>
	/// <exception cref="SshKeyException">
	/// Thrown with <see cref="SshKeyFailure.KeyNotFound"/>, naming the thumbprint, when the store has no such certificate
	/// or the certificate has no private key that can be opened; with <see cref="SshKeyFailure.Unsupported"/> when its
	/// key is neither RSA nor ECDSA on nistp256, nistp384 or nistp521; and with
	/// <see cref="SshKeyFailure.DeviceUnavailable"/> when the store cannot be opened.
	/// </exception>
	public SshCertificateStoreSigner(string thumbprint, StoreName storeName = StoreName.My, StoreLocation storeLocation = StoreLocation.CurrentUser)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(thumbprint);
		_thumbprint = string.Concat(thumbprint.Where(static one => !char.IsWhiteSpace(one) && char.GetUnicodeCategory(one) != UnicodeCategory.Format))
			.ToUpperInvariant();

		using X509Certificate2 certificate = Find(_thumbprint, storeName, storeLocation);

		try
		{
			using RSA? rsa = certificate.GetRSAPublicKey();

			if (rsa is not null)
			{
				RSAParameters values = rsa.ExportParameters(includePrivateParameters: false);
				PublicKey = SshCertificateStoreBlobs.Rsa(values);
				Algorithms = [RSA_SHA2_512, RSA_SHA2_256];
				_key = certificate.GetRSAPrivateKey() ?? throw Unopened(null);

				return;
			}

			using ECDsa? ecdsa = certificate.GetECDsaPublicKey();

			if (ecdsa is null)
			{
				throw Unsupported();
			}

			ECParameters point = ecdsa.ExportParameters(includePrivateParameters: false);
			(string identifier, _curveHash) = Curve(point.Curve) ?? throw Unsupported();
			PublicKey = SshCertificateStoreBlobs.Ecdsa(identifier, point.Q);
			Algorithms = [PublicKey.KeyType];
			_key = certificate.GetECDsaPrivateKey() ?? throw Unopened(null);
		}
		catch (CryptographicException exception)
		{
			throw Unopened(exception);
		}
	}

	/// <inheritdoc />
	public SshPublicKey PublicKey { get; }

	/// <inheritdoc />
	public IReadOnlyList<string> Algorithms { get; }

	/// <inheritdoc />
	/// <exception cref="ObjectDisposedException">Thrown when the signer has been disposed.</exception>
	public async ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		if (!Algorithms.Contains(algorithm, StringComparer.Ordinal))
		{
			throw new SshKeyException($"The key of the certificate with thumbprint {_thumbprint} does not sign with '{algorithm}'.")
			{
				Failure = SshKeyFailure.AlgorithmNotSupported,
			};
		}

		await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);
		bool started = TryStart();

		if (!started)
		{
			_turn.Release();
		}

		ObjectDisposedException.ThrowIf(!started, this);

		// The call can end before the key has read the data, so it gets a copy.
		byte[] copy = data.ToArray();
		Task<byte[]> signing = Task.Run(() => Sign(algorithm, copy), CancellationToken.None);

		// Seen even when the caller has stopped waiting.
		_ = signing.ContinueWith(
			static task => task.Exception,
			CancellationToken.None,
			TaskContinuationOptions.OnlyOnFaulted,
			TaskScheduler.Default);

		return await signing.WaitAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Releases the key handle, once a signature that is being made has ended.</summary>
	public void Dispose()
	{
		lock (_state)
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;

			if (!_signing)
			{
				_key.Dispose();
			}
		}
	}

	// Windows may give a named curve by its name alone, so the object identifier is not the only mark.
	private static (string Identifier, HashAlgorithmName Hash)? Curve(ECCurve curve) =>
		!curve.IsNamed
			? null
			: (curve.Oid.Value, curve.Oid.FriendlyName?.ToUpperInvariant()) switch
			{
				("1.2.840.10045.3.1.7", _) or (_, "NISTP256" or "ECDSA_P256") => ("nistp256", HashAlgorithmName.SHA256),
				("1.3.132.0.34", _) or (_, "NISTP384" or "ECDSA_P384") => ("nistp384", HashAlgorithmName.SHA384),
				("1.3.132.0.35", _) or (_, "NISTP521" or "ECDSA_P521") => ("nistp521", HashAlgorithmName.SHA512),
				_ => null,
			};

	private static X509Certificate2 Find(string thumbprint, StoreName storeName, StoreLocation storeLocation)
	{
		X509Certificate2Collection certificates;
		using X509Store store = new(storeName, storeLocation);

		try
		{
			store.Open(OpenFlags.ReadOnly);
			certificates = store.Certificates;
		}
		catch (CryptographicException exception)
		{
			throw new SshKeyException($"The certificate store {storeLocation}/{storeName} cannot be opened, for the certificate with thumbprint {thumbprint}.", exception)
			{
				Failure = SshKeyFailure.DeviceUnavailable,
			};
		}

		X509Certificate2? found = null;
		bool withoutKey = false;

		foreach (X509Certificate2 certificate in certificates)
		{
			bool wanted = found is null && string.Equals(certificate.Thumbprint, thumbprint, StringComparison.OrdinalIgnoreCase);

			if (wanted && certificate.HasPrivateKey)
			{
				found = certificate;
			}
			else
			{
				withoutKey |= wanted;
				certificate.Dispose();
			}
		}

		return found ?? throw new SshKeyException(withoutKey
			? $"The certificate with thumbprint {thumbprint} has no private key."
			: $"The certificate store {storeLocation}/{storeName} has no certificate with thumbprint {thumbprint}.")
		{
			Failure = SshKeyFailure.KeyNotFound,
		};
	}

	private SshKeyException Unopened(Exception? cause) =>
		new($"The private key of the certificate with thumbprint {_thumbprint} cannot be opened.", cause) { Failure = SshKeyFailure.KeyNotFound };

	private SshKeyException Unsupported() =>
		new($"The key of the certificate with thumbprint {_thumbprint} is neither RSA nor ECDSA on nistp256, nistp384 or nistp521.")
		{
			Failure = SshKeyFailure.Unsupported,
		};

	private bool TryStart()
	{
		lock (_state)
		{
			if (_disposed)
			{
				return false;
			}

			_signing = true;

			return true;
		}
	}

	private byte[] Sign(string algorithm, byte[] data)
	{
		try
		{
			return _key switch
			{
				RSA rsa => SshCertificateStoreBlobs.RsaSignature(
					algorithm,
					rsa.SignData(data, algorithm == RSA_SHA2_256 ? HashAlgorithmName.SHA256 : HashAlgorithmName.SHA512, RSASignaturePadding.Pkcs1)),
				_ => SshCertificateStoreBlobs.EcdsaSignature(algorithm, ((ECDsa)_key).SignData(data, _curveHash)),
			};
		}
		catch (CryptographicException exception)
		{
			throw new SshKeyException($"The key of the certificate with thumbprint {_thumbprint} could not sign.", exception);
		}
		finally
		{
			lock (_state)
			{
				_signing = false;

				if (_disposed)
				{
					_key.Dispose();
				}
			}

			_turn.Release();
		}
	}
}
