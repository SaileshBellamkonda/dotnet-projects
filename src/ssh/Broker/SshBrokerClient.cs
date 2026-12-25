// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;
using System.Text;

using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Broker;

/// <summary>
/// Gives connections whose channels the broker carries, or connections of its own when sharing does not apply.
/// </summary>
/// <remarks>
/// <para>
/// With sharing off, and for a target that forwards, it connects itself and never touches the endpoint. Otherwise it
/// checks the endpoint and the user of the broker before it sends a byte, and it never connects on its own instead. It
/// does not start a broker. When the broker goes away, the calls of its connections fail with a lost connection;
/// nothing is sent a second time.
/// </para>
/// <para>
/// A shared connection gives no session identifier and no peer extensions, sends no global request and exchanges no
/// keys. Disconnecting or disposing it closes its own channels and leaves the connection to others. Its channels are of
/// the types <c>session</c> and <c>direct-tcpip</c>.
/// </para>
/// <para>
/// Specification: RFC 4254 section 5.
/// </para>
/// </remarks>
public sealed class SshBrokerClient
{
	private const uint REQUEST = 1;

	private readonly SshBrokerOptions _options;
	private readonly ISshClient _direct;
	private readonly ISshBrokerTargetResolver _targets;
	private readonly ISshBrokerIdentityCheck _check;

	/// <summary>Creates a client.</summary>
	/// <param name="options">Its settings.</param>
	/// <param name="direct">What makes a connection that is not shared.</param>
	/// <param name="targets">What gives the credentials of a connection that is not shared.</param>
	/// <param name="identityCheck">What checks the endpoint, or <see langword="null"/> for the built-in check.</param>
	/// <exception cref="ArgumentNullException">
	/// Thrown when <paramref name="options"/>, <paramref name="direct"/> or <paramref name="targets"/> is
	/// <see langword="null"/>.
	/// </exception>
	public SshBrokerClient(SshBrokerOptions options, ISshClient direct, ISshBrokerTargetResolver targets, ISshBrokerIdentityCheck? identityCheck = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(direct);
		ArgumentNullException.ThrowIfNull(targets);

		_options = options;
		_direct = direct;
		_targets = targets;
		_check = identityCheck ?? new SshBrokerSystemIdentityCheck();
	}

	/// <summary>Gives a connection to a target.</summary>
	/// <param name="target">What the connection is to.</param>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the connection. Disposing it closes its channels and leaves a
	/// shared connection to others.
	/// </returns>
	/// <exception cref="SshBrokerException">
	/// Thrown when the endpoint is not the current user's, nothing answers there or the broker refuses the target.
	/// </exception>
	/// <exception cref="SshException">
	/// Thrown for a connection of its own as <see cref="ISshClient.ConnectAsync"/> throws.
	/// </exception>
	public async ValueTask<ISshConnection> ConnectAsync(SshBrokerTarget target, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(target);

		if (!_options.Enabled || target.Forwarding)
		{
			SshConnectionIdentity identity = await _targets.ResolveAsync(target, cancellationToken).ConfigureAwait(false)
				?? throw new SshBrokerException("The target is refused.");

			return await _direct.ConnectAsync(identity, cancellationToken).ConfigureAwait(false);
		}

		byte[] connect = Connect(target);
		Stream stream = await OpenAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			// Nothing is sent to a broker of another user, not even the name of the target.
			if (!await IsOwnBrokerAsync(stream, cancellationToken).ConfigureAwait(false))
			{
				throw new SshBrokerException("The broker at the endpoint does not run as the current user.");
			}

			await stream.WriteAsync(connect, cancellationToken).ConfigureAwait(false);
			SshBrokerReader reader = new(stream, TimeProvider.System, ReadOnlyMemory<byte>.Empty);
			SshBrokerMessage answer = await reader.ReadAsync(cancellationToken).ConfigureAwait(false)
				?? throw new SshBrokerException("The broker closed the endpoint.");
			(uint number, SshNegotiatedAlgorithms algorithms) = Connected(answer);

			return new SshBrokerConnection(stream, reader, number, target.UserName, algorithms);
		}
		catch (Exception exception)
		{
			await stream.DisposeAsync().ConfigureAwait(false);

			if (exception is IOException or InvalidDataException || exception is SshException and not SshBrokerException)
			{
				throw new SshBrokerException("The broker cannot be talked to.", exception);
			}

			throw;
		}
	}

	// The fields are checked here too, so that no message of a length the broker refuses is made.
	private static byte[] Connect(SshBrokerTarget target)
	{
		ArgumentNullException.ThrowIfNull(target.HostName, nameof(target));
		ArgumentNullException.ThrowIfNull(target.UserName, nameof(target));
		ArgumentNullException.ThrowIfNull(target.CredentialProfile, nameof(target));
		ArgumentNullException.ThrowIfNull(target.HostKeyPolicy, nameof(target));

		if (Encoding.UTF8.GetByteCount(target.HostName) > SshBrokerProtocol.MAXIMUM_HOST
			|| Encoding.UTF8.GetByteCount(target.UserName) > SshBrokerProtocol.MAXIMUM_USER
			|| Encoding.UTF8.GetByteCount(target.CredentialProfile) > SshBrokerProtocol.MAXIMUM_NAME
			|| Encoding.UTF8.GetByteCount(target.HostKeyPolicy) > SshBrokerProtocol.MAXIMUM_NAME
			|| target.Port is < 1 or > ushort.MaxValue)
		{
			throw new SshBrokerException("A field of the target is out of range.");
		}

		return SshBrokerProtocol.Frame(SshBrokerProtocol.CONNECT, (ref SshDataWriter writer) =>
		{
			writer.WriteUInt32(REQUEST);
			writer.WriteString(target.HostName);
			writer.WriteUInt32((uint)target.Port);
			writer.WriteString(target.UserName);
			writer.WriteString(target.CredentialProfile);
			writer.WriteString(target.HostKeyPolicy);
		});
	}

	private static (uint Number, SshNegotiatedAlgorithms Algorithms) Connected(SshBrokerMessage answer)
	{
		SshDataReader reader = new(answer.Fields.Span);

		if (answer.Type is not (SshBrokerProtocol.CONNECTED or SshBrokerProtocol.FAILED) || reader.ReadUInt32() != REQUEST)
		{
			throw new InvalidDataException("The broker answered with something else.");
		}

		if (answer.Type == SshBrokerProtocol.FAILED)
		{
			uint code = reader.ReadUInt32();

			// The broker's text is not shown: the code says it.
			throw new SshBrokerException(code switch
			{
				SshBrokerProtocol.TARGET_REFUSED => "The broker refused the target.",
				SshBrokerProtocol.NOT_REACHED => "The broker did not reach the server.",
				SshBrokerProtocol.HOST_KEY_REFUSED => "The broker refused the host key of the server.",
				SshBrokerProtocol.AUTHENTICATION_FAILED => "The broker's authentication failed.",
				SshBrokerProtocol.TOO_MANY_CONNECTIONS => "The broker holds no more connections.",
				SshBrokerProtocol.OUT_OF_RANGE => "A field of the target is out of range.",
				_ => "The broker could not give the connection.",
			});
		}

		uint number = reader.ReadUInt32();
		SshNegotiatedAlgorithms algorithms = new()
		{
			KeyExchange = reader.ReadText(),
			HostKey = reader.ReadText(),
			CipherClientToServer = reader.ReadText(),
			CipherServerToClient = reader.ReadText(),
			MacClientToServer = Optional(reader.ReadText()),
			MacServerToClient = Optional(reader.ReadText()),
			CompressionClientToServer = reader.ReadText(),
			CompressionServerToClient = reader.ReadText(),
		};
		SshBrokerProtocol.End(ref reader);

		return (number, algorithms);

		static string? Optional(string name) => name.Length == 0 ? null : name;
	}

	private async ValueTask<Stream> OpenAsync(CancellationToken cancellationToken)
	{
		if (OperatingSystem.IsLinux())
		{
			return await SshBrokerUnixEndpoint.ConnectAsync(_options.Endpoint ?? SshBrokerUnixEndpoint.DefaultPath(), _check, cancellationToken)
				.ConfigureAwait(false);
		}

		return OperatingSystem.IsWindows()
			? await OpenPipeAsync(cancellationToken).ConfigureAwait(false)
			: throw new SshBrokerException("The broker runs on Linux and Windows only.");
	}

	[SupportedOSPlatform("windows")]
	private ValueTask<Stream> OpenPipeAsync(CancellationToken cancellationToken) => SshBrokerPipeEndpoint.ConnectAsync(
		_options.Endpoint is null ? SshBrokerPipeEndpoint.DefaultName() : SshBrokerPipeEndpoint.Name(_options.Endpoint),
		cancellationToken);

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A check that fails is a refusal.")]
	private async ValueTask<bool> IsOwnBrokerAsync(Stream stream, CancellationToken cancellationToken)
	{
		try
		{
			return await _check.CheckBrokerAsync(stream, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception) when (!cancellationToken.IsCancellationRequested)
		{
			return false;
		}
	}
}
