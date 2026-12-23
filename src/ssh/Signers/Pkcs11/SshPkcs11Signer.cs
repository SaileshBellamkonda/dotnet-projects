// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Ssh.Signers.Pkcs11;

/// <summary>
/// Signs with a key pair on a PKCS#11 token. The private key never leaves the token.
/// </summary>
/// <remarks>
/// <para>
/// The public key is read when the signer is opened. The first signature asks for the PIN and logs in. A signature
/// that fails ends the session, so the next one opens a new session, finds the key again and asks for the PIN again:
/// that is how a token that was taken out and put back is picked up. The key under the label then has to be the same
/// one. Calls on the token are made one at a time, on a pool thread.
/// </para>
/// <para>
/// A PIN the token refused is not sent to it again, since a few wrong tries lock a token. The provider is still asked
/// each time, so another PIN can be given.
/// </para>
/// <para>
/// An RSA key signs <c>rsa-sha2-512</c> and <c>rsa-sha2-256</c>, never <c>ssh-rsa</c>; an ECDSA key signs the name of
/// its curve, with the token's r and s written as two mpint values. A key that asks for the PIN at every signature is
/// not supported.
/// </para>
/// <para>
/// Specification: RFC 5656 section 3.1.2; RFC 4251 section 5;
/// <see href="https://docs.oasis-open.org/pkcs11/pkcs11-curr/v3.0/pkcs11-curr-v3.0.html">OASIS PKCS#11 Mechanisms
/// v3.0</see>, section 2.3.1.
/// </para>
/// </remarks>
public sealed class SshPkcs11Signer : ISshSigner, IDisposable
{
	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "The semaphore has nothing to release without a wait handle, and disposing it would strand a waiting call.")]
	private readonly SemaphoreSlim _turn = new(1, 1);
	private readonly ISshPkcs11Module _module;
	private readonly string _modulePath;
	private readonly string? _tokenLabel;
	private readonly string _keyLabel;
	private readonly ISshPkcs11PinProvider _pinProvider;
	private readonly int _signatureLength;

	// Keys the digest of a refused PIN, which is kept in place of the PIN.
	private readonly byte[] _digestKey = RandomNumberGenerator.GetBytes(32);
	private byte[]? _refused;
	private ISshPkcs11Session? _session;
	private SshPkcs11Key _key;
	private bool _loggedIn;

	// The last work handed to a pool thread. A cancelled call leaves it running.
	private Task _work = Task.CompletedTask;
	private int _disposed;

	private SshPkcs11Signer(Settings settings, Opened opened)
	{
		(_modulePath, _tokenLabel, _keyLabel, _pinProvider) = settings;
		(_module, _session, _key, _signatureLength, Algorithms) = opened;
		PublicKey = _key.PublicKey;
	}

	/// <inheritdoc />
	public SshPublicKey PublicKey { get; }

	/// <inheritdoc />
	public IReadOnlyList<string> Algorithms { get; }

	/// <summary>Loads the module, opens a session and reads the public key. No PIN is asked for.</summary>
	/// <param name="options">The module, token and key.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the signer, which the caller disposes.</returns>
	/// <exception cref="SshKeyException">
	/// Thrown with <see cref="SshKeyFailure.DeviceUnavailable"/>, naming the module path, when the module or the token
	/// cannot be had, with <see cref="SshKeyFailure.KeyNotFound"/>, naming the label, when the token has no such key, and
	/// with <see cref="SshKeyFailure.Unsupported"/> when the key is of another kind.
	/// </exception>
	public static async ValueTask<SshPkcs11Signer> OpenAsync(SshPkcs11SignerOptions options, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentException.ThrowIfNullOrWhiteSpace(options.ModulePath, nameof(options));
		ArgumentException.ThrowIfNullOrWhiteSpace(options.KeyLabel, nameof(options));
		ArgumentNullException.ThrowIfNull(options.PinProvider, nameof(options));
		cancellationToken.ThrowIfCancellationRequested();

		// The options can change afterwards, so what is used is taken now.
		Settings settings = new(options.ModulePath, options.TokenLabel, options.KeyLabel, options.PinProvider);
		ISshPkcs11ModuleLoader loader = options.ModuleLoader ?? new SshPkcs11NativeModuleLoader();
		Task<Opened> opening = Task.Run(() => Open(loader, settings), CancellationToken.None);

		try
		{
			return new SshPkcs11Signer(settings, await opening.WaitAsync(cancellationToken).ConfigureAwait(false));
		}
		catch (OperationCanceledException)
		{
			// What the abandoned call still opens is closed when it arrives.
			_ = opening.ContinueWith(
				static task =>
				{
					if (task.IsCompletedSuccessfully)
					{
						task.Result.Session.Dispose();
						task.Result.Module.Dispose();
					}
					else
					{
						_ = task.Exception;
					}
				},
				CancellationToken.None,
				TaskContinuationOptions.None,
				TaskScheduler.Default);

			throw;
		}
	}

	/// <inheritdoc />
	/// <exception cref="SshKeyException">
	/// Thrown, with a message that names the key label and the module path, with
	/// <see cref="SshKeyFailure.AlgorithmNotSupported"/> before the token is used, with
	/// <see cref="SshKeyFailure.Passphrase"/> when no PIN is given, with <see cref="SshKeyFailure.WrongPin"/> when the token
	/// refuses it, with <see cref="SshKeyFailure.DeviceRemoved"/> when the token is gone and with
	/// <see cref="SshKeyFailure.Malformed"/> when the token's signature does not have the size of its key's.
	/// </exception>
	/// <exception cref="ObjectDisposedException">Thrown when the signer has been disposed.</exception>
	public async ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(algorithm);

		if (!Algorithms.Contains(algorithm, StringComparer.Ordinal))
		{
			throw Named(new SshKeyException($"The key does not sign with '{algorithm}'.") { Failure = SshKeyFailure.AlgorithmNotSupported });
		}

		await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
			await SettledAsync(cancellationToken).ConfigureAwait(false);

			if (_session is null)
			{
				await OnTokenAsync(Reopen, cancellationToken).ConfigureAwait(false);
			}

			if (!_loggedIn)
			{
				(byte[] pin, byte[] digest) = await AskPinAsync(cancellationToken).ConfigureAwait(false);
				await OnTokenAsync(() => LogIn(pin, digest), cancellationToken).ConfigureAwait(false);
			}

			// The call can end before the token has read the data, so it gets a copy.
			byte[] copy = data.ToArray();
			byte[] value = await OnTokenAsync(() => _session!.Sign(_key, algorithm, copy), cancellationToken).ConfigureAwait(false);

			if (value.Length != _signatureLength)
			{
				throw new SshKeyException($"The token gave a signature of {value.Length} bytes where the key's has {_signatureLength}.")
				{
					Failure = SshKeyFailure.Malformed,
				};
			}

			return algorithm.StartsWith("ecdsa-", StringComparison.Ordinal)
				? SshPkcs11Blobs.EcdsaSignature(algorithm, value)
				: SshPkcs11Blobs.RsaSignature(algorithm, value);
		}
		catch (SshKeyException exception)
		{
			EndSession();

			throw Named(exception);
		}
		finally
		{
			_turn.Release();
		}
	}

	/// <summary>Closes the session and lets go of the module, once a signature that is being made has ended.</summary>
	public void Dispose()
	{
		if (Interlocked.Exchange(ref _disposed, 1) == 0)
		{
			// Runs here when nothing is using the token.
			_ = CloseAsync();
		}
	}

	private static Opened Open(ISshPkcs11ModuleLoader loader, Settings settings)
	{
		ISshPkcs11Module? module = null;
		ISshPkcs11Session? session = null;
		bool opened = false;

		try
		{
			module = loader.Load(settings.ModulePath);
			session = module.OpenSession(settings.TokenLabel);
			SshPkcs11Key key = Find(session, settings.KeyLabel);
			int length = SshPkcs11Blobs.SignatureLength(key.PublicKey)
				?? throw new SshKeyException("The key is neither RSA nor ECDSA on nistp256, nistp384 or nistp521.") { Failure = SshKeyFailure.Unsupported };
			IReadOnlyList<string> algorithms = key.PublicKey.KeyType == "ssh-rsa" ? ["rsa-sha2-512", "rsa-sha2-256"] : [key.PublicKey.KeyType];
			opened = true;

			return new Opened(module, session, key, length, algorithms);
		}
		catch (SshKeyException exception)
		{
			throw Named(exception, settings.KeyLabel, settings.ModulePath);
		}
		finally
		{
			if (!opened)
			{
				session?.Dispose();
				module?.Dispose();
			}
		}
	}

	private static SshPkcs11Key Find(ISshPkcs11Session session, string keyLabel) =>
		session.FindKey(keyLabel)
		?? throw new SshKeyException($"The token has no key with the label '{keyLabel}'.") { Failure = SshKeyFailure.KeyNotFound };

	private static SshKeyException Named(SshKeyException exception, string keyLabel, string modulePath) =>
		new($"{exception.Message} Key '{keyLabel}', module '{modulePath}'.", exception) { Failure = exception.Failure };

	private SshKeyException Named(SshKeyException exception) => Named(exception, _keyLabel, _modulePath);

	private void Reopen()
	{
		ISshPkcs11Session session = _module.OpenSession(_tokenLabel);

		try
		{
			SshPkcs11Key key = Find(session, _keyLabel);

			if (!key.PublicKey.Blob.Span.SequenceEqual(PublicKey.Blob.Span))
			{
				throw new SshKeyException("The token now has another key under the label.") { Failure = SshKeyFailure.KeyNotFound };
			}

			_key = key;
			_session = session;
		}
		catch
		{
			session.Dispose();

			throw;
		}
	}

	// The PIN is cleared in every array but the one returned, which the login clears.
	private async ValueTask<(byte[] Pin, byte[] Digest)> AskPinAsync(CancellationToken cancellationToken)
	{
		SshPkcs11PinRequest request = new() { ModulePath = _modulePath, TokenLabel = _tokenLabel, KeyLabel = _keyLabel };
		char[] given = await _pinProvider.GetPinAsync(request, cancellationToken).ConfigureAwait(false)
			?? throw new SshKeyException("No PIN was given.") { Failure = SshKeyFailure.Passphrase };

		try
		{
			// Pinned, so that the collector does not leave a copy behind.
			byte[] pin = GC.AllocateArray<byte>(Encoding.UTF8.GetByteCount(given), pinned: true);
			_ = Encoding.UTF8.GetBytes(given, pin);
			byte[] digest = HMACSHA256.HashData(_digestKey, pin);

			if (_refused is not null && CryptographicOperations.FixedTimeEquals(_refused, digest))
			{
				CryptographicOperations.ZeroMemory(pin);

				throw new SshKeyException("The token refused this PIN before, so it is not sent again.") { Failure = SshKeyFailure.WrongPin };
			}

			return (pin, digest);
		}
		finally
		{
			Array.Clear(given);
		}
	}

	private void LogIn(byte[] pin, byte[] digest)
	{
		try
		{
			_session!.Login(pin);
			_loggedIn = true;
			_refused = null;
		}
		catch (SshKeyException exception) when (exception.Failure == SshKeyFailure.WrongPin)
		{
			_refused = digest;

			throw;
		}
		finally
		{
			CryptographicOperations.ZeroMemory(pin);
		}
	}

	private void EndSession()
	{
		ISshPkcs11Session? session = _session;
		_session = null;
		_loggedIn = false;
		session?.Dispose();
	}

	// One call at a time: what a cancelled call left running ends before the next starts.
	// Nothing is waited for when it has ended already, so that disposing an idle signer closes it before it returns.
	private ValueTask SettledAsync(CancellationToken cancellationToken) => _work.IsCompleted
		? ValueTask.CompletedTask
		: new ValueTask(_work.ContinueWith(static _ => { }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default)
			.WaitAsync(cancellationToken));

	private Task OnTokenAsync(Action work, CancellationToken cancellationToken)
	{
		Task running = Task.Run(work, CancellationToken.None);
		_work = running;

		return running.WaitAsync(cancellationToken);
	}

	private Task<T> OnTokenAsync<T>(Func<T> work, CancellationToken cancellationToken)
	{
		Task<T> running = Task.Run(work, CancellationToken.None);
		_work = running;

		return running.WaitAsync(cancellationToken);
	}

	private async Task CloseAsync()
	{
		await _turn.WaitAsync().ConfigureAwait(false);

		try
		{
			await SettledAsync(CancellationToken.None).ConfigureAwait(false);
			EndSession();
			_module.Dispose();
		}
		finally
		{
			_turn.Release();
		}
	}

	private sealed record Settings(string ModulePath, string? TokenLabel, string KeyLabel, ISshPkcs11PinProvider PinProvider);

	private sealed record Opened(ISshPkcs11Module Module, ISshPkcs11Session Session, SshPkcs11Key Key, int SignatureLength, IReadOnlyList<string> Algorithms);
}
