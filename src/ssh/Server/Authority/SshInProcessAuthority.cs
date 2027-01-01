// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Transport;
using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Hosting;

#pragma warning disable GBSSH007 // The proof of host keys serves the experimental rotation hook.

namespace GoldBull.Ssh.Server.Authority;

/// <summary>The authority of one connection in the server's own process.</summary>
/// <remarks>
/// <para>
/// It keeps what the first key exchange left for an authentication method, so the protocol side never holds it.
/// </para>
/// <para>
/// Specification: RFC 4252 sections 4 to 9; RFC 4253 sections 7 and 8.
/// </para>
/// </remarks>
internal sealed partial class SshInProcessAuthority : ISshServerAuthority, ISshAuthorityRelease
{
	private readonly Lock _gate = new();
	private readonly SshServerAuthentication _authentication;
	private readonly SshAuthorityStreams _streams;
	private readonly SshServerKeyExchangeAuthority _exchange;
	private readonly ISshAuditRecorder? _audit;
	private readonly ISshRegistry _registry;
	private readonly IReadOnlyList<ISshSigner> _hostKeys;

	private IDisposable? _keyExchangeState;
	private ISshAccountLogin? _accountLogin;
	private SshAuthorityState _state;
	private SshAuthenticatedUser? _user;
	private bool _authenticating;

	/// <summary>Initializes a new instance of the <see cref="SshInProcessAuthority"/> class.</summary>
	/// <param name="authentication">What judges the requests of the client.</param>
	/// <param name="keys">The host keys and what the KEXINIT offers.</param>
	/// <param name="reportedRemoteEndPoint">The client's address, or <see langword="null"/> when there is none.</param>
	/// <param name="audit">What takes the audit events of the connection, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentException">Thrown when the options cannot be used.</exception>
	public SshInProcessAuthority(
		SshServerAuthentication authentication,
		SshServerTransportOptions keys,
		EndPoint? reportedRemoteEndPoint,
		ISshAuditRecorder? audit)
	{
		ArgumentNullException.ThrowIfNull(authentication);
		ArgumentNullException.ThrowIfNull(keys);
		_authentication = authentication;
		_streams = new SshAuthorityStreams(Violate);
		_exchange = new SshServerKeyExchangeAuthority(keys);
		_hostKeys = keys.HostKeys;
		_registry = keys.Registry;
		HostPublicKeys = [.. keys.HostKeys.Select(static signer => signer.PublicKey)];
		ReportedRemoteEndPoint = reportedRemoteEndPoint;
		_audit = audit;
	}

	/// <summary>Makes the authority of one connection of a server, with the host keys it has now.</summary>
	/// <param name="settings">What the server runs with.</param>
	/// <param name="reportedRemoteEndPoint">The client's address, or <see langword="null"/> when there is none.</param>
	/// <param name="audit">What takes the audit events of the connection, or <see langword="null"/> for none.</param>
	/// <param name="unusableKeys">What to do when the host keys that were given cannot be used.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the authority.</returns>
	/// <exception cref="ArgumentException">Thrown when the host keys cannot be used.</exception>
	public static async ValueTask<SshInProcessAuthority> CreateAsync(
		SshServerSettings settings,
		EndPoint? reportedRemoteEndPoint,
		ISshAuditRecorder? audit,
		Func<ValueTask> unusableKeys,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(settings);
		ArgumentNullException.ThrowIfNull(unusableKeys);
		IReadOnlyList<ISshSigner> hostKeys = await settings.GetHostKeysAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			return new SshInProcessAuthority(settings.Authentication, settings.TransportOptions(hostKeys), reportedRemoteEndPoint, audit);
		}
		catch (ArgumentException)
		{
			await unusableKeys().ConfigureAwait(false);

			throw;
		}
	}

	/// <inheritdoc />
	public ReadOnlyMemory<byte> SessionId => _exchange.SessionId;

	/// <summary>Gets the algorithms of the latest key exchange.</summary>
	/// <value><see langword="null"/> before the first exchange.</value>
	public SshNegotiatedAlgorithms? Algorithms => _exchange.Algorithms;

	/// <inheritdoc />
	public IReadOnlyList<SshPublicKey> HostPublicKeys { get; }

	/// <inheritdoc />
	public EndPoint? ReportedRemoteEndPoint { get; }

	/// <inheritdoc />
	public SshAuthorityState State
	{
		get
		{
			lock (_gate)
			{
				return _state;
			}
		}
	}

	/// <inheritdoc />
	public SshAuthenticatedUser? User
	{
		get
		{
			lock (_gate)
			{
				return _user;
			}
		}
	}

	/// <inheritdoc />
	public ReadOnlyMemory<byte> CreateKexInit() => _exchange.CreateKexInit();

	/// <inheritdoc />
	public async ValueTask<SshKeyExchangeResult> RunAsync(
		SshServerKeyExchangeRequest request,
		ISshKeyExchangeChannel channel,
		CancellationToken cancellationToken = default)
	{
		if (State == SshAuthorityState.Closing)
		{
			throw Closing();
		}

		SshKeyExchangeResult result = await _exchange.RunAsync(request, channel, cancellationToken).ConfigureAwait(false);

		lock (_gate)
		{
			// Nobody would take or dispose what arrives for a connection that is closing.
			if (_state == SshAuthorityState.Closing)
			{
				CryptographicOperations.ZeroMemory(result.SharedSecret.Span);
				result.KeyExchangeState?.Dispose();

				throw Closing();
			}

			// Told from the result of this run: the session identifier is the hash of the first exchange and of no other.
			if (!result.ExchangeHash.Span.SequenceEqual(_exchange.SessionId.Span) || result.KeyExchangeState is null)
			{
				return result;
			}

			_keyExchangeState = result.KeyExchangeState;
		}

		return new SshKeyExchangeResult
		{
			SharedSecret = result.SharedSecret,
			ExchangeHash = result.ExchangeHash,
			HostKeyBlob = result.HostKeyBlob,
			HostKeySignature = result.HostKeySignature,
		};
	}

	/// <inheritdoc />
	public Task<SshAuthenticatedUser> AuthenticateAsync(
		ISshAuthorityConversation conversation,
		Action<SshAuthenticatedUser>? loggedIn,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(conversation);

		ISshAccountLogin? login;

		lock (_gate)
		{
			if (_state != SshAuthorityState.BeforeLogin || _authenticating || _exchange.SessionId.IsEmpty)
			{
				throw new InvalidOperationException("Authentication is not in order now.");
			}

			_authenticating = true;
			// Made under the gate, so that a connection that closes finds it to dispose of.
			login = _accountLogin = _authentication.BeginAccountLogin();
		}

		SshAuthenticationBinding binding = new(
			ReportedRemoteEndPoint,
			_registry,
			() => _exchange.Protection,
			_exchange.SessionId,
			_keyExchangeState,
			login)
		{
			PassLogin = _host is { } host ? (user, token) => SshServerRequestPipeline.PassLoginAsync(host, user, token) : null,
		};

		return _authentication.RunAsync(
			conversation,
			binding,
			user =>
			{
				lock (_gate)
				{
					// A connection that is closing gets no user any more.
					if (_state != SshAuthorityState.BeforeLogin)
					{
						throw new SshDisconnectedException("The connection is closing.") { DisconnectReason = SshDisconnectReason.ByApplication };
					}

					_state = SshAuthorityState.LoggedIn;
					_user = user;
				}

				loggedIn?.Invoke(user);
			},
			_audit,
			cancellationToken);
	}

	/// <inheritdoc />
	public void Close()
	{
		lock (_gate)
		{
			_state = SshAuthorityState.Closing;
		}

		_streams.StopIssuing();
	}

	/// <inheritdoc />
	public void Dispose() => _ = Shut()?.DisposeAsync().AsTask();

	/// <summary>Disposes of the authority and waits until the session of the account is closed.</summary>
	/// <returns>A <see cref="ValueTask"/> that represents the operation.</returns>
	public ValueTask ReleaseAsync() => Shut()?.DisposeAsync() ?? ValueTask.CompletedTask;

	/// <summary>Gets the login of the connection to an account.</summary>
	/// <value><see langword="null"/> for a server without accounts, and once the authority is shut.</value>
	public ISshAccountLogin? AccountLogin
	{
		get
		{
			lock (_gate)
			{
				return _accountLogin;
			}
		}
	}

	// Everything but the login, which closes the session of the system and can take long.
	private ISshAccountLogin? Shut()
	{
		IDisposable? state;
		ISshAccountLogin? login;

		lock (_gate)
		{
			_state = SshAuthorityState.Closing;
			state = _keyExchangeState;
			_keyExchangeState = null;
			login = _accountLogin;
			_accountLogin = null;
		}

		state?.Dispose();
		_streams.Shut();

		return login;
	}

	private static InvalidOperationException Closing() => new("The connection is closing.");
}
