// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Authentication;

using FluentFTP;
using FluentFTP.Exceptions;

namespace GoldBull.Workflow.Steps.Ftp.Internal;

/// <summary>A signed-in session of FluentFTP.</summary>
internal sealed partial class FluentFtpConnection : IFtpConnection
{
	private const int CONNECT_TIMEOUT_MILLISECONDS = 30_000;

	private static readonly TimeSpan _quitTimeout = TimeSpan.FromSeconds(5);

	private readonly BoundedFtpClient _client;
	private readonly HostSpelling _host;

	private FluentFtpConnection(BoundedFtpClient client, HostSpelling host)
	{
		_client = client;
		_host = host;
	}

	/// <summary>Connects to the server, turns TLS on as the settings say, and signs in.</summary>
	/// <param name="settings">The server and the sign-in.</param>
	/// <param name="cancellationToken">A token that cancels the connect and the sign-in.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the session.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Returned in the session, or disposed when the connect fails.")]
	public static async Task<IFtpConnection> OpenAsync(FtpConnectionSettings settings, CancellationToken cancellationToken)
	{
		// Written in a way of its own, so that no other session takes the TLS session of this one; see HostSpelling
		HostSpelling host = HostSpelling.Take(settings.Host);
		BoundedFtpClient client = new(settings, host.Spelled, Configure(settings.Tls));
		FluentFtpConnection session = new(client, host);
		bool opened = false;
		try
		{
			// Also asked for the data connections, unless one presents the very certificate that was accepted here
			client.ValidateCertificate += (_, e) => e.Accept = FtpCertificatePolicy.Accepts(e.Certificate, e.PolicyErrors, settings.CertificateThumbprint);
			await client.Connect(cancellationToken).ConfigureAwait(false);

			// A server can name any address in the answer to PASV; this mode takes the port only and connects to the configured host
			client.Config.DataConnectionType = client.InternetProtocol == FtpIpVersion.IPv6 ? FtpDataConnectionType.EPSV : FtpDataConnectionType.PASVEX;
			session._home = await session.CurrentFolderAsync(cancellationToken).ConfigureAwait(false);
			opened = true;
			return session;
		}
		finally
		{
			if (!opened)
			{
				await session.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	/// <inheritdoc/>
	public async Task DownloadAsync(string path, Stream destination, CancellationToken cancellationToken)
	{
		Stream data = await _client.OpenRead(Absolute(path), FtpDataType.Binary, restart: 0, checkIfFileExists: false, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable dataScope = data.ConfigureAwait(false);
		await data.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
		await CompleteAsync(data, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task UploadAsync(Stream source, string path, CancellationToken cancellationToken)
	{
		Stream data = await _client.OpenWrite(Absolute(path), FtpDataType.Binary, checkIfFileExists: false, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable dataScope = data.ConfigureAwait(false);
		await source.CopyToAsync(data, cancellationToken).ConfigureAwait(false);
		await CompleteAsync(data, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<long?> SizeAsync(string path, CancellationToken cancellationToken)
	{
		// -1 stands for a server that does not offer SIZE and for one that refuses it
		long size = await _client.GetFileSize(Absolute(path), -1, cancellationToken).ConfigureAwait(false);
		return size >= 0 ? size : null;
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		using CancellationTokenSource quit = new(_quitTimeout);

		// What the step did stands whether or not the goodbye works, and the connection is dropped either way
		await _client.Disconnect(quit.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		await _client.DisposeAsync().ConfigureAwait(false);

		// Only now: a data connection of this session may have been open until here
		_host.Dispose();
	}

	// Nothing here may loosen what the library does by default with certificates, and nothing is logged: no logger is given
	[SuppressMessage("Security", "CA5398:Avoid hardcoded SslProtocols values", Justification = "TLS 1.3 data connections cut uploads short, see below.")]
	private static FtpConfig Configure(FtpTlsMode tls) => new()
	{
		EncryptionMode = tls switch
		{
			FtpTlsMode.Explicit => FtpEncryptionMode.Explicit,
			FtpTlsMode.Implicit => FtpEncryptionMode.Implicit,
			_ => FtpEncryptionMode.None,
		},
		DataConnectionEncryption = true,
		EncryptAuthenticationOnly = false,
		ValidateAnyCertificate = false,
		ValidateCertificateRevocation = true,
		// The library's default, kept on purpose. With TLS 1.3 the server sends session tickets on a data connection that an upload never
		// reads, so closing it resets the connection and the server can keep a cut file; some servers also miss the reused session
		SslProtocols = SslProtocols.Tls12,
		SelfConnectMode = FtpSelfConnectMode.Never,
		SslSessionLength = 0,
		Noop = false,
		LogHost = false,
		LogUserName = false,
		LogPassword = false,
		LogToConsole = false,
		ConnectTimeout = CONNECT_TIMEOUT_MILLISECONDS,
		SanitizeMode = FtpSanitize.Throw,
	};

	// Closing the data connection reads the reply that says whether the server has all of it. The library swallows a timeout there
	private async Task CompleteAsync(Stream data, CancellationToken cancellationToken)
	{
		await ((FtpDataStream)data).CloseAsync(cancellationToken).ConfigureAwait(false);
		FtpReply reply = _client.LastReply;
		if (reply.Type != FtpResponseType.PositiveCompletion)
		{
			throw new IOException($"The server did not confirm the transfer: {reply.Code} {reply.Message}");
		}
	}
}
