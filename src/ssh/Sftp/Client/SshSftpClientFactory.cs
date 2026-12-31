// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Middleware;

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>
/// Opens SFTP clients on connections.
/// </summary>
/// <remarks>
/// <para>
/// Each client runs the <c>sftp</c> subsystem on a session channel of its own. The newest version the settings allow is
/// asked for, and the version the server answers with is used; no <c>version-select</c> is sent.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 sections 2 and 4; draft-ietf-secsh-filexfer-13 section 5.
/// </para>
/// </remarks>
public sealed class SshSftpClientFactory : ISshSftpClientFactory
{
	private const string SUBSYSTEM_NAME = "sftp";
	private const int OLDEST_VERSION = 3;
	private const int NEWEST_VERSION = 6;
	private const int LONGEST_REQUEST = 1 << 24;

	// What a reply holds besides the data: its type, identifier and length, with room to spare.
	private const int REPLY_OVERHEAD = 1024;

	private readonly SshSftpClientOptions _options;
	private readonly TimeProvider _timeProvider;

	/// <summary>Initializes a new instance of the <see cref="SshSftpClientFactory"/> class.</summary>
	/// <param name="options">The settings, which are copied for each client. File transfer is off by default.</param>
	/// <param name="timeProvider">The clock; <see langword="null"/> uses the system clock.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="options"/> is <see langword="null"/>.</exception>
	public SshSftpClientFactory(SshSftpClientOptions options, TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		_options = options;
		_timeProvider = timeProvider ?? TimeProvider.System;
	}

	/// <inheritdoc/>
	/// <exception cref="InvalidOperationException">
	/// Thrown, before anything is sent, when file transfer is not enabled or a setting is out of its range.
	/// </exception>
	/// <exception cref="SshSftpException">
	/// Thrown when the server refuses the subsystem, breaks the protocol or has no version that is accepted.
	/// </exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client that is returned owns the session.")]
	public async ValueTask<ISshSftpClient> OpenAsync(ISshConnection connection, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(connection);
		SshSftpClientOptions settings = Settings();
		ISshChannel channel = await connection.OpenChannelAsync(SshChannelTypes.SESSION, options: null, cancellationToken).ConfigureAwait(false);

		try
		{
			if (!await channel.SendRequestAsync(SshSessionRequests.Subsystem(SUBSYSTEM_NAME), cancellationToken).ConfigureAwait(false))
			{
				throw new SshSftpException("The server refused the sftp subsystem.") { Status = SshSftpStatusCode.OperationUnsupported };
			}

			SshSftpPacketTransport transport = new(
				channel.Stream,
				Math.Max(SshSftpPacketTransport.DEFAULT_MAXIMUM_PACKET_LENGTH, settings.RequestLength + REPLY_OVERHEAD));
			SshSftpVersionMessage answer = await ExchangeVersionsAsync(transport, settings, cancellationToken).ConfigureAwait(false);
			SshSftpServerFeatures features = new(answer.Version, answer.Extensions);
			SshSftpSession session = new(channel, transport, answer.Version, settings.MaximumOutstandingRequests, _timeProvider);
			session.Start();

			return new SshSftpClient(session, settings, features, [.. answer.Extensions], channel as ISshClientMiddlewareSlot);
		}
		catch
		{
			await channel.DisposeAsync().ConfigureAwait(false);
			throw;
		}
	}

	private static async ValueTask<SshSftpVersionMessage> ExchangeVersionsAsync(
		SshSftpPacketTransport transport,
		SshSftpClientOptions settings,
		CancellationToken cancellationToken)
	{
		int offered = settings.MaximumVersion;
		await transport.WriteAsync(SshSftpCodec.Encode(new SshSftpInitMessage(offered, []), offered), cancellationToken).ConfigureAwait(false);

		ReadOnlyMemory<byte> packet = await transport.ReadAsync(cancellationToken).ConfigureAwait(false)
			?? throw new SshSftpException("The server ended the session before it named its version.") { Status = SshSftpStatusCode.ConnectionLost };

		if (SshSftpCodec.Decode(packet, offered) is not SshSftpVersionMessage answer || answer.Version > offered)
		{
			throw new SshSftpException("The server did not answer with a version that was offered.") { Status = SshSftpStatusCode.BadMessage };
		}

		return answer.Version >= settings.MinimumVersion
			? answer
			: throw new SshSftpException($"The server offers version {answer.Version}, which is older than is accepted.") { Status = SshSftpStatusCode.OperationUnsupported };
	}

	private SshSftpClientOptions Settings()
	{
		SshSftpClientOptions settings = new()
		{
			Enabled = _options.Enabled,
			MinimumVersion = _options.MinimumVersion,
			MaximumVersion = _options.MaximumVersion,
			MaximumOutstandingRequests = _options.MaximumOutstandingRequests,
			RequestLength = _options.RequestLength,
			EmptyReplyLimit = _options.EmptyReplyLimit,
			SwapSymbolicLinkPaths = _options.SwapSymbolicLinkPaths,
		};

		if (!settings.Enabled)
		{
			throw new InvalidOperationException("File transfer is not enabled; set SshSftpClientOptions.Enabled.");
		}

		if (settings.MinimumVersion < OLDEST_VERSION || settings.MaximumVersion > NEWEST_VERSION || settings.MinimumVersion > settings.MaximumVersion)
		{
			throw new InvalidOperationException("The accepted versions lie from 3 to 6, the minimum not above the maximum.");
		}

		if (settings.MaximumOutstandingRequests < 1 || settings.EmptyReplyLimit < 1 || settings.RequestLength is < 1 or > LONGEST_REQUEST)
		{
			throw new InvalidOperationException("The limits of requests and replies are at least 1, and a request at most 16 MiB.");
		}

		return settings;
	}
}
