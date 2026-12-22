// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Algorithms.Legacy.Doubles;

/// <summary>
/// A server that sends no <c>server-sig-algs</c> and takes a public key signed with <c>ssh-rsa</c> only. It does not
/// check the signature.
/// </summary>
internal sealed class RsaOnlyServer : IAsyncDisposable
{
	private SshTransport? _transport;
	private SshConnection? _connection;

	/// <summary>The algorithm of every public key request, in order.</summary>
	public ConcurrentQueue<string> Asked { get; } = new();

	public async Task ServeAsync(ISshCarrier carrier, ISshRegistry registry, ISshSigner hostKey, CancellationToken cancellationToken)
	{
		// Without extension negotiation the server sends no SSH_MSG_EXT_INFO at all.
		SshServerTransportOptions options = new() { Registry = registry, HostKeys = [hostKey], ExtensionNegotiation = false };
		_transport = await SshTransport.AcceptAsync(carrier, options, cancellationToken).ConfigureAwait(false);
		await _transport.AcceptServiceAsync(cancellationToken).ConfigureAwait(false);
		bool accepted = false;

		while (!accepted)
		{
			SshAuthenticationRequest request = SshAuthenticationMessages.ParseRequest(await _transport.ReceiveAsync(cancellationToken).ConfigureAwait(false));
			SshMessage answer = SshAuthenticationMessages.Failure(["publickey"], partialSuccess: false);

			if (request.MethodName == "publickey")
			{
				PeerDataReader fields = new(request.MethodFields);
				bool signed = fields.ReadBoolean();
				string algorithm = fields.ReadText();
				Asked.Enqueue(algorithm);

				if (algorithm == "ssh-rsa")
				{
					accepted = signed;
					answer = signed ? SshAuthenticationMessages.Success() : SshAuthenticationMessages.PublicKeyAccepted(algorithm, fields.ReadString());
				}
			}

			await _transport.SendAsync(answer, cancellationToken).ConfigureAwait(false);
		}

		_connection = SshConnection.Start(_transport, new SshConnectionOptions { UserName = "alice", Limits = new SshLimits() });
	}

	public async ValueTask DisposeAsync()
	{
		if (_connection is not null)
		{
			await _connection.DisposeAsync().ConfigureAwait(false);
		}

		if (_transport is not null)
		{
			await _transport.DisposeAsync().ConfigureAwait(false);
		}
	}
}

/// <summary>A signer over an RSA key that can also sign with SHA-1.</summary>
internal sealed class RsaTestSigner : ISshSigner, IDisposable
{
	private readonly RSA _key = RSA.Create(3072);

	public RsaTestSigner()
	{
		RSAParameters values = _key.ExportParameters(includePrivateParameters: false);
		byte[] blob = new PeerDataWriter()
			.WriteString("ssh-rsa")
			.WriteMpint(new System.Numerics.BigInteger(values.Exponent!, isUnsigned: true, isBigEndian: true))
			.WriteMpint(new System.Numerics.BigInteger(values.Modulus!, isUnsigned: true, isBigEndian: true))
			.ToArray();
		PublicKey = new SshPublicKey { KeyType = "ssh-rsa", Blob = blob };
	}

	public SshPublicKey PublicKey { get; }

	public IReadOnlyList<string> Algorithms { get; } = ["rsa-sha2-512", "rsa-sha2-256", "ssh-rsa"];

	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		HashAlgorithmName hash = algorithm switch
		{
			"rsa-sha2-512" => HashAlgorithmName.SHA512,
			"rsa-sha2-256" => HashAlgorithmName.SHA256,
			_ => HashAlgorithmName.SHA1,
		};
		byte[] signature = _key.SignData(data.ToArray(), hash, RSASignaturePadding.Pkcs1);

		return ValueTask.FromResult<ReadOnlyMemory<byte>>(new PeerDataWriter().WriteString(algorithm).WriteString(signature).ToArray());
	}

	public void Dispose() => _key.Dispose();
}
