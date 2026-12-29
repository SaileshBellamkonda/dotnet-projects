// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Ssh.Protocol.Authentication;
using GoldBull.Ssh.Server.Accounts;
using GoldBull.Ssh.Server.Authority;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>What one run of a method sees of its connection and request.</summary>
/// <remarks>
/// <para>
/// A method reads the transport only through <see cref="ReceiveAsync"/>, which is where a new request of the client is
/// seen: it abandons the run, the token of the method is cancelled and the method gets an
/// <see cref="OperationCanceledException"/>.
/// </para>
/// <para>
/// Specification: RFC 4252 sections 5.1 and 6.
/// </para>
/// </remarks>
internal sealed class SshServerAuthenticationContext(
	ISshAuthorityConversation conversation,
	SshAuthenticationBinding binding,
	IReadOnlyList<SshMessageDeclaration> declared,
	SshAuthenticationRequest request,
	ISshPublicKeyVerifier? keys,
	CancellationTokenSource abandoned) : ISshServerAuthenticationContext
{
	private readonly Dictionary<byte, int> _received = [];
	private volatile bool _closed;

	/// <summary>Gets what makes the time of a refusal count from now.</summary>
	/// <remarks>Done at each message of the client that the method reads, and when a check starts.</remarks>
	public Action? CountFromNow { get; init; }

	/// <inheritdoc />
	public string UserName => request.UserName ?? string.Empty;

	/// <inheritdoc />
	public string ServiceName => request.ServiceName;

	/// <inheritdoc />
	public ReadOnlyMemory<byte> SessionId => binding.SessionId;

	/// <inheritdoc />
	public SshTransportProtections Protection => binding.Protection();

	/// <inheritdoc />
	public IDisposable? KeyExchangeState => binding.KeyExchangeState;

	/// <inheritdoc />
	public ReadOnlyMemory<byte> RequestFields => request.MethodFields;

	/// <inheritdoc />
	public EndPoint? RemoteEndPoint => binding.ReportedRemoteEndPoint;

	/// <summary>Gets the login of the connection to an account.</summary>
	public ISshAccountLogin? AccountLogin => binding.AccountLogin;

	/// <summary>Gets how the client broke the protocol while the method was reading.</summary>
	public SshException? Violation { get; private set; }

	/// <summary>Gets the request that abandoned this one.</summary>
	public SshMessage? Abandoning { get; private set; }

	/// <summary>Ends the run; nothing is sent or read for it afterwards.</summary>
	public void Close() => _closed = true;

	/// <inheritdoc />
	public ValueTask SendAsync(SshMessage message, CancellationToken cancellationToken = default)
	{
		ThrowIfOver();

		if (!declared.Any(declaration => declaration.Number == message.Number && declaration.SentByServer))
		{
			throw new ArgumentException($"The method does not declare message {message.Number} for the server.", nameof(message));
		}

		return conversation.SendAsync(message, cancellationToken);
	}

	/// <inheritdoc />
	public async ValueTask<SshMessage> ReceiveAsync(CancellationToken cancellationToken = default)
	{
		ThrowIfOver();
		SshMessage message = await conversation.ReceiveAsync(cancellationToken).ConfigureAwait(false);

		if (message.Number == SshMessageNumbers.USERAUTH_REQUEST)
		{
			Abandoning = message;
			await abandoned.CancelAsync().ConfigureAwait(false);

			throw new OperationCanceledException("The client went on to another request.", abandoned.Token);
		}

		_received.TryGetValue(message.Number, out int count);

		if (declared.Any(declaration => declaration.Number == message.Number && !declaration.SentByServer && count < declaration.MaximumCount))
		{
			_received[message.Number] = count + 1;

			return message;
		}

		Violation = new SshDisconnectedException($"Message {message.Number} is not one the method takes.")
		{
			DisconnectReason = SshDisconnectReason.ProtocolError,
		};

		throw Violation;
	}

	/// <inheritdoc/>
	public ValueTask<SshPublicKeyVerification> VerifyPublicKeyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(attempt);
		ThrowIfOver();

		return keys?.VerifyAsync(attempt, cancellationToken) ?? ValueTask.FromResult(new SshPublicKeyVerification());
	}

	private void ThrowIfOver()
	{
		if (_closed || Abandoning is not null || Violation is not null)
		{
			throw new InvalidOperationException("The authentication request is over.");
		}
	}
}
