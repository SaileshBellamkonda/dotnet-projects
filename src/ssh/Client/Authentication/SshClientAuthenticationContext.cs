// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Authentication;
using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>What one run of a method sees of its connection, and what the server has answered it.</summary>
/// <remarks>
/// <para>
/// A request is open from when it is sent until the server answers it with success or failure; the messages of the method
/// belong to an open request and are counted for each one. A request that got a message of the method can be left for
/// another one, which the server then answers instead.
/// </para>
/// <para>
/// Specification: RFC 4252 sections 5.1 and 6.
/// </para>
/// </remarks>
internal sealed class SshClientAuthenticationContext(
	SshTransport transport,
	SshClientAuthenticationSettings settings,
	SshClientBanners banners,
	string methodName,
	IReadOnlyList<SshMessageDeclaration> declared) : ISshClientAuthenticationContext
{
	private const string CONNECTION_SERVICE = "ssh-connection";

	private readonly Dictionary<(byte Number, bool SentByServer), int> _counts = [];
	private bool _open;
	private bool _unanswered;
	private bool _closed;
	private SshException? _violation;

	/// <inheritdoc />
	public string UserName => settings.UserName;

	/// <inheritdoc />
	public string ServiceName => CONNECTION_SERVICE;

	/// <inheritdoc />
	public ReadOnlyMemory<byte> SessionId => transport.SessionId;

	/// <inheritdoc />
	public SshTransportProtections Protection => transport.Protection;

	/// <inheritdoc />
	public IDisposable? KeyExchangeState => transport.KeyExchangeState;

	/// <inheritdoc />
	public string HostName => settings.HostName;

	/// <inheritdoc />
	public int Port => settings.Port;

	/// <inheritdoc />
	public IReadOnlyDictionary<string, ReadOnlyMemory<byte>> PeerExtensions => transport.PeerExtensions;

	/// <inheritdoc />
	public IReadOnlyList<string> PublicKeyAlgorithms => transport.Registry.PublicKeyAlgorithms.Names;

	/// <inheritdoc />
	public SshClientAuthenticationOptions Options => settings.Options;

	/// <inheritdoc/>
	public bool AllowsKey(string algorithm, ReadOnlyMemory<byte> publicKey)
	{
		ISshRegistry registry = transport.Registry;

		return registry.Restriction is null
			|| (registry.PublicKeyAlgorithms.TryGet(algorithm, out ISshPublicKeyAlgorithm? known)
				&& registry.KeyTypes.TryGet(known.KeyType, out ISshKeyType? type)
				&& type.IsValidPublicKey(publicKey.Span));
	}

	/// <summary>Gets the last success or failure the server answered with.</summary>
	public SshAuthenticationReply? Outcome { get; private set; }

	/// <inheritdoc />
	public async ValueTask SendRequestAsync(ReadOnlyMemory<byte> methodFields, CancellationToken cancellationToken = default)
	{
		ThrowIfOver();

		if (_unanswered)
		{
			throw new InvalidOperationException("The last request has not been answered.");
		}

		SshMessage request = SshAuthenticationMessages.Request(new SshAuthenticationRequest
		{
			UserName = settings.UserName,
			ServiceName = CONNECTION_SERVICE,
			MethodName = methodName,
			MethodFields = methodFields,
		});
		_counts.Clear();
		_open = true;
		_unanswered = true;

		try
		{
			await transport.SendAsync(request, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			// The request can hold a password.
			if (MemoryMarshal.TryGetArray(request.Body, out ArraySegment<byte> body))
			{
				CryptographicOperations.ZeroMemory(body);
			}
		}
	}

	/// <inheritdoc />
	public ValueTask SendAsync(SshMessage message, CancellationToken cancellationToken = default)
	{
		ThrowIfOver();

		if (!_open)
		{
			throw new InvalidOperationException("No request is open.");
		}

		return !Take(message.Number, sentByServer: false)
			? throw new ArgumentException($"The method does not declare message {message.Number} for the client, or not this often.", nameof(message))
			: transport.SendAsync(message, cancellationToken);
	}

	/// <inheritdoc />
	public async ValueTask<SshAuthenticationReply> ReceiveAsync(CancellationToken cancellationToken = default)
	{
		ThrowIfOver();

		if (!_open)
		{
			throw new InvalidOperationException("No request is open.");
		}

		try
		{
			return await ReadAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (SshException exception) when (exception is not SshDisconnectedException && exception.DisconnectReason is not null)
		{
			_violation = exception;

			throw;
		}
	}

	/// <summary>
	/// Ends the run of the method: throws what the server did wrong, and reads the answer to a request the method left
	/// without one.
	/// </summary>
	public async ValueTask SettleAsync(CancellationToken cancellationToken)
	{
		if (_violation is null && _unanswered)
		{
			await ReceiveAsync(cancellationToken).ConfigureAwait(false);
		}

		_closed = true;

		if (_violation is not null)
		{
			throw _violation;
		}
	}

	private async ValueTask<SshAuthenticationReply> ReadAsync(CancellationToken cancellationToken)
	{
		while (true)
		{
			SshMessage message = await transport.ReceiveAsync(cancellationToken).ConfigureAwait(false);

			if (message.Number == SshMessageNumbers.USERAUTH_BANNER)
			{
				await banners.TakeAsync(message, cancellationToken).ConfigureAwait(false);

				continue;
			}

			_unanswered = false;

			if (message.Number == SshMessageNumbers.USERAUTH_SUCCESS)
			{
				SshAuthenticationMessages.ParseSuccess(message);

				return End(new SshAuthenticationReply { Status = SshAuthenticationStatus.Success });
			}

			if (message.Number == SshMessageNumbers.USERAUTH_FAILURE)
			{
				SshAuthenticationFailure failure = SshAuthenticationMessages.ParseFailure(message);

				return End(new SshAuthenticationReply
				{
					Status = failure.PartialSuccess ? SshAuthenticationStatus.PartialSuccess : SshAuthenticationStatus.Failure,
					RemainingMethods = failure.Methods,
				});
			}

			return Take(message.Number, sentByServer: true)
				? new SshAuthenticationReply { Status = SshAuthenticationStatus.MethodMessage, Message = message }
				: throw new SshException($"Message {message.Number} does not belong to the request.")
				{
					DisconnectReason = SshDisconnectReason.ProtocolError,
				};
		}
	}

	private SshAuthenticationReply End(SshAuthenticationReply outcome)
	{
		_open = false;
		Outcome = outcome;

		return outcome;
	}

	private bool Take(byte number, bool sentByServer)
	{
		_counts.TryGetValue((number, sentByServer), out int count);

		if (!declared.Any(declaration => declaration.Number == number && declaration.SentByServer == sentByServer && count < declaration.MaximumCount))
		{
			return false;
		}

		_counts[(number, sentByServer)] = count + 1;

		return true;
	}

	private void ThrowIfOver()
	{
		if (_closed || _violation is not null || Outcome?.Status == SshAuthenticationStatus.Success)
		{
			throw new InvalidOperationException("The authentication request is over.");
		}
	}
}
