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
	private readonly SshTransport _transport;
	private readonly ISshKeyExchangeAlgorithm _method;
	private readonly Dictionary<byte, int> _received = [];

	public SshExchangeContext(SshTransport transport, ISshKeyExchangeAlgorithm method)
	{
		_transport = transport;
		_method = method;
	}

	public required string HostKeyAlgorithm { get; init; }

	public required ISshRandom Random { get; init; }

	public string HostName { get; init; } = string.Empty;

	public ISshSigner? Signer { get; init; }

	public ReadOnlyMemory<byte> HostKeyBlob { get; init; }

	public required ReadOnlyMemory<byte> ClientIdentification { get; init; }

	public required ReadOnlyMemory<byte> ServerIdentification { get; init; }

	public required ReadOnlyMemory<byte> ClientInit { get; init; }

	public required ReadOnlyMemory<byte> ServerInit { get; init; }

	public ValueTask SendAsync(SshMessage message, CancellationToken cancellationToken = default)
	{
		if (Declaration(message.Number, sentByServer: _transport.IsServer) is null)
		{
			throw new ArgumentException("The method did not declare this message for this side.", nameof(message));
		}

		cancellationToken.ThrowIfCancellationRequested();

		return _transport.SendExchangeAsync((byte[])[message.Number, .. message.Body.Span]);
	}

	public async ValueTask<SshMessage> ReceiveAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();
		ReadOnlyMemory<byte> payload = (await _transport.ReadExchangeMessageAsync().ConfigureAwait(false)).Payload;
		byte number = payload.Span[0];
		_received.TryGetValue(number, out int count);

		if (Declaration(number, sentByServer: !_transport.IsServer) is not SshMessageDeclaration declared || count >= declared.MaximumCount)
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
