// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Transport;

/// <summary>
/// What one run of a key exchange method sends, receives, hashes and signs, limited to the messages it declared.
/// </summary>
/// <remarks>Specification: RFC 4253 sections 7 and 8.</remarks>
internal sealed class SshExchangeContext : ISshClientKeyExchangeContext, ISshServerKeyExchangeContext
{
	private readonly ISshKeyExchangeChannel _channel;
	private readonly bool _isServer;
	private readonly ISshKeyExchangeAlgorithm _method;
	private readonly Dictionary<byte, int> _received = [];
	private readonly TaskCompletionSource _waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);

	// Set while the run is a guess: what it sends is held, and it receives nothing until the guess is judged.
	private TaskCompletionSource? _guess;

	public SshExchangeContext(ISshKeyExchangeChannel channel, bool isServer, ISshKeyExchangeAlgorithm method)
	{
		_channel = channel;
		_isServer = isServer;
		_method = method;
	}

	public required string HostKeyAlgorithm { get; init; }

	public required ISshRandom Random { get; init; }

	public string HostName { get; init; } = string.Empty;

	public ISshSigner? Signer { get; init; }

	public ReadOnlyMemory<byte> HostKeyBlob { get; init; }

	public required ReadOnlyMemory<byte> ClientIdentification { get; init; }

	public required ReadOnlyMemory<byte> ServerIdentification { get; init; }

	public ReadOnlyMemory<byte> ClientInit { get; set; }

	public ReadOnlyMemory<byte> ServerInit { get; set; }

	/// <summary>Gets what a guessed run has sent and the transport holds.</summary>
	public List<byte[]> Held { get; } = [];

	/// <summary>Gets a task that completes when a guessed run waits for the peer.</summary>
	public Task Waiting => _waiting.Task;

	public void BeginGuess() => _guess = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

	public void AcceptGuess() => _guess?.TrySetResult();

	public void AbandonGuess() => _guess?.TrySetCanceled();

	public ValueTask SendAsync(SshMessage message, CancellationToken cancellationToken = default)
	{
		if (Declaration(message.Number, sentByServer: _isServer) is null)
		{
			throw new ArgumentException("The method did not declare this message for this side.", nameof(message));
		}

		cancellationToken.ThrowIfCancellationRequested();
		byte[] payload = [message.Number, .. message.Body.Span];

		if (_guess is { Task.IsCompletedSuccessfully: false })
		{
			ObjectDisposedException.ThrowIf(_guess.Task.IsCanceled, _guess);
			Held.Add(payload);

			return ValueTask.CompletedTask;
		}

		return _channel.SendAsync(payload, cancellationToken);
	}

	public async ValueTask<SshMessage> ReceiveAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		if (_guess is not null)
		{
			_waiting.TrySetResult();
			await _guess.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
		}

		ReadOnlyMemory<byte> payload = await _channel.ReceiveAsync(cancellationToken).ConfigureAwait(false);
		byte number = payload.Span[0];
		_received.TryGetValue(number, out int count);

		if (Declaration(number, sentByServer: !_isServer) is not SshMessageDeclaration declared || count >= declared.MaximumCount)
		{
			throw SshTransport.Violation($"Message {number} is not expected in this key exchange.");
		}

		_received[number] = count + 1;

		return new SshMessage(number, payload[1..]);
	}

	public void ComputeExchangeHash(ReadOnlySpan<byte> methodFields, ReadOnlySpan<byte> sharedSecret, Span<byte> destination)
	{
		byte[] encoded = SshExchangeKeys.EncodeSecret(sharedSecret, _method.SharedSecretEncoding);

		try
		{
			SshExchangeKeys.ComputeHash(
				_method.Hash,
				ClientIdentification.Span,
				ServerIdentification.Span,
				ClientInit.Span,
				ServerInit.Span,
				methodFields,
				encoded,
				destination);
		}
		finally
		{
			System.Security.Cryptography.CryptographicOperations.ZeroMemory(encoded);
		}
	}

	public async ValueTask<ReadOnlyMemory<byte>> SignExchangeHashAsync(ReadOnlyMemory<byte> exchangeHash, CancellationToken cancellationToken = default)
	{
		if (Signer is null)
		{
			throw new InvalidOperationException("This side of the connection has no host key.");
		}

		return await Signer.SignAsync(HostKeyAlgorithm, exchangeHash, cancellationToken).ConfigureAwait(false);
	}

	private SshMessageDeclaration? Declaration(byte number, bool sentByServer)
	{
		foreach (SshMessageDeclaration declaration in _method.Messages)
		{
			if (declaration.Number == number && declaration.SentByServer == sentByServer)
			{
				return declaration;
			}
		}

		return null;
	}
}
