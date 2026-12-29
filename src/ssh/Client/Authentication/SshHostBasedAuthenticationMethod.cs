// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Protocol.Authentication;

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// The <c>hostbased</c> method of a client: the key of the client's host vouches for a local user.
/// </summary>
/// <remarks>
/// <para>
/// The signer holds the host key and no private key is read. A key file is loaded with
/// <see cref="LoadHostKeyAsync"/>, which refuses one that ordinary users can read.
/// </para>
/// <para>
/// Specification: RFC 4252 section 9.
/// </para>
/// </remarks>
public sealed class SshHostBasedAuthenticationMethod : ISshComparableAuthenticationMethod
{
	private const string SERVER_SIGNATURE_ALGORITHMS = "server-sig-algs";

	private readonly ISshSigner _hostKey;
	private readonly string _clientHostName;
	private readonly string _clientUserName;

	/// <summary>
	/// Initializes a new instance of the <see cref="SshHostBasedAuthenticationMethod"/> class.
	/// </summary>
	/// <param name="hostKey">The key of the client's host. The caller keeps owning it.</param>
	/// <param name="clientHostName">The fully qualified name of the client's host.</param>
	/// <param name="clientUserName">The user on the client's host.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="hostKey"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when a name is <see langword="null"/> or blank.</exception>
	public SshHostBasedAuthenticationMethod(ISshSigner hostKey, string clientHostName, string clientUserName)
	{
		ArgumentNullException.ThrowIfNull(hostKey);
		ArgumentException.ThrowIfNullOrWhiteSpace(clientHostName);
		ArgumentException.ThrowIfNullOrWhiteSpace(clientUserName);
		_hostKey = hostKey;
		_clientHostName = clientHostName;
		_clientUserName = clientUserName;
	}

	/// <inheritdoc/>
	public string Name => "hostbased";

	/// <inheritdoc/>
	/// <remarks>The public host key, the name of the client host and the user name on it.</remarks>
	public ReadOnlyMemory<byte> CredentialIdentity
	{
		get
		{
			ArrayBufferWriter<byte> identity = new();
			SshDataWriter writer = new(identity);
			writer.WriteString(_hostKey.PublicKey.Blob.Span);
			writer.WriteString(_clientHostName);
			writer.WriteString(_clientUserName);

			return identity.WrittenMemory;
		}
	}

	/// <inheritdoc/>
	/// <value>A server that proved a host key the client accepted: a signature is made for no other.</value>
	public SshTransportProtections RequiredProtection => SshTransportProtections.ServerAuthentication;

	/// <inheritdoc/>
	public IReadOnlyList<SshMessageDeclaration> Messages { get; } = [];

	/// <summary>Reads the private key of a host from a file that only its owner and administrators can read.</summary>
	/// <param name="path">The key file.</param>
	/// <param name="registry">The key types that can be read.</param>
	/// <param name="passphrase">The passphrase of an encrypted file; empty for none.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the key, which the caller owns and disposes.</returns>
	/// <exception cref="SshKeyException">
	/// Thrown when other users can read the file, or it cannot be read as a key. It names the file and no content.
	/// </exception>
	public static ValueTask<ISshPrivateKey> LoadHostKeyAsync(string path, ISshRegistry registry, ReadOnlyMemory<char> passphrase = default, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);
		ArgumentNullException.ThrowIfNull(registry);

		return SshHostKeyFile.ReadAsync(path, registry, passphrase, cancellationToken);
	}

	/// <inheritdoc/>
	/// <exception cref="SshAuthenticationException">Thrown when the host key cannot sign.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A signer is a plug-in; the next method is tried when it cannot sign.")]
	public async ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		if ((context.Protection & RequiredProtection) != RequiredProtection)
		{
			return;
		}

		string[]? accepted = context.PeerExtensions.TryGetValue(SERVER_SIGNATURE_ALGORITHMS, out ReadOnlyMemory<byte> value)
			? Encoding.ASCII.GetString(value.Span).Split(',')
			: null;

		if (SshSignatureAlgorithms.Choose(_hostKey.Algorithms, accepted) is not string algorithm)
		{
			return;
		}

		SshHostBasedFields fields = new()
		{
			Algorithm = algorithm,
			HostKey = _hostKey.PublicKey.Blob,
			ClientHostName = _clientHostName,
			ClientUserName = _clientUserName,
		};
		byte[] data = SshAuthenticationFields.HostBasedSignedData(context.SessionId.Span, context.UserName, context.ServiceName, fields);
		ReadOnlyMemory<byte> signature;

		try
		{
			signature = await _hostKey.SignAsync(algorithm, data, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
		{
			throw new SshAuthenticationException("The host key could not sign.", exception);
		}

		await context.SendRequestAsync(SshAuthenticationFields.HostBased(fields with { Signature = signature }), cancellationToken).ConfigureAwait(false);
		SshAuthenticationReply reply = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);

		if (reply.Status == SshAuthenticationStatus.MethodMessage)
		{
			throw new SshException("The server answered a host-based request with a message of a method.") { DisconnectReason = SshDisconnectReason.ProtocolError };
		}
	}
}
