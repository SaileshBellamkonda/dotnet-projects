// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Transport;
using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Hosting;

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
internal sealed class SshInProcessAuthority : ISshServerAuthority
{
	private readonly Lock _gate = new();
	private readonly SshServerAuthentication _authentication;
	private readonly SshServerKeyExchangeAuthority _exchange;
	private readonly ISshAuditRecorder? _audit;

	private IDisposable? _keyExchangeState;
	private SshAuthorityState _state;
	private SshAuthenticatedUser? _user;
	private bool _authenticating;

	/// <summary>Initializes a new instance of the <see cref="SshInProcessAuthority"/> class.</summary>
	/// <param name="authentication">What judges the requests of the client.</param>
	/// <param name="keys">The host keys and what the KEXINIT offers.</param>
	/// <param name="audit">What takes the audit events of the connection, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentException">Thrown when the options cannot be used.</exception>
	public SshInProcessAuthority(SshServerAuthentication authentication, SshServerTransportOptions keys, ISshAuditRecorder? audit)
	{
		ArgumentNullException.ThrowIfNull(authentication);
		ArgumentNullException.ThrowIfNull(keys);
		_authentication = authentication;
		_exchange = new SshServerKeyExchangeAuthority(keys);
		HostKeyProofSigners = keys.HostKeys;
		_audit = audit;
	}

	/// <summary>Makes the authority of one connection of a server, with the host keys it has now.</summary>
	/// <param name="settings">What the server runs with.</param>
	/// <param name="audit">What takes the audit events of the connection, or <see langword="null"/> for none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the authority.</returns>
	/// <exception cref="ArgumentException">Thrown when the host keys cannot be used.</exception>
	public static async ValueTask<SshInProcessAuthority> CreateAsync(
		SshServerSettings settings,
		ISshAuditRecorder? audit,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(settings);
		IReadOnlyList<ISshSigner> hostKeys = await settings.GetHostKeysAsync(cancellationToken).ConfigureAwait(false);

		return new SshInProcessAuthority(settings.Authentication, settings.TransportOptions(hostKeys), audit);
	}

	/// <inheritdoc />
	public ReadOnlyMemory<byte> SessionId => _exchange.SessionId;

	/// <inheritdoc />
	public IReadOnlyList<ISshSigner> HostKeyProofSigners { get; }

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
		bool first = _exchange.SessionId.IsEmpty;
		SshKeyExchangeResult result = await _exchange.RunAsync(request, channel, cancellationToken).ConfigureAwait(false);

		if (!first || result.KeyExchangeState is null)
		{
			return result;
		}

		_keyExchangeState = result.KeyExchangeState;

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

		lock (_gate)
		{
			if (_state != SshAuthorityState.BeforeLogin || _authenticating || _exchange.SessionId.IsEmpty)
			{
				throw new InvalidOperationException("Authentication is not in order now.");
			}

			_authenticating = true;
		}

		return _authentication.RunAsync(
			conversation,
			_exchange.SessionId,
			_keyExchangeState,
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
	}

	/// <inheritdoc />
	public void Dispose()
	{
		Close();
		Interlocked.Exchange(ref _keyExchangeState, null)?.Dispose();
	}
}
