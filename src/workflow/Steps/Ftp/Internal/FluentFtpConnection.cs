// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Authentication;

using FluentFTP;
using FluentFTP.Exceptions;

namespace GoldBull.Workflow.Steps.Ftp.Internal;

/// <summary>A signed-in session of FluentFTP.</summary>
internal sealed class FluentFtpConnection : IFtpConnection
{
	private const int CONNECT_TIMEOUT_MILLISECONDS = 30_000;

	private static readonly TimeSpan _quitTimeout = TimeSpan.FromSeconds(5);

	private readonly BoundedFtpClient _client;

	private FluentFtpConnection(BoundedFtpClient client) => _client = client;

	/// <summary>Connects to the server, turns TLS on as the settings say, and signs in.</summary>
	/// <param name="settings">The server and the sign-in.</param>
	/// <param name="cancellationToken">A token that cancels the connect and the sign-in.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the session.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Returned in the session, or disposed when the connect fails.")]
	public static async Task<IFtpConnection> OpenAsync(FtpConnectionSettings settings, CancellationToken cancellationToken)
	{
		BoundedFtpClient client = new(settings, Configure(settings.Tls));
		FluentFtpConnection session = new(client);
		bool opened = false;
		try
		{
			// Also asked for the data connections, unless one presents the very certificate that was accepted here
			client.ValidateCertificate += (_, e) => e.Accept = FtpCertificatePolicy.Accepts(e.Certificate, e.PolicyErrors, settings.CertificateThumbprint);
			await client.Connect(cancellationToken).ConfigureAwait(false);

			// A server can name any address in the answer to PASV; this mode takes the port only and connects to the configured host
			client.Config.DataConnectionType = client.InternetProtocol == FtpIpVersion.IPv6 ? FtpDataConnectionType.EPSV : FtpDataConnectionType.PASVEX;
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
	public async Task<FtpRemoteEntry?> FindAsync(string path, CancellationToken cancellationToken)
	{
		if (_client.HasFeature(FtpCapability.MLST))
		{
			FtpListItem? item = await _client.GetObjectInfo(path, dateModified: false, cancellationToken).ConfigureAwait(false);
			if (item is not null)
			{
				return Entry(path, item.Type == FtpObjectType.Directory, item.Type == FtpObjectType.Link, item.Size, item.Modified);
			}

			// 550 is the answer for a path that leads nowhere; anything else is no answer to the question
			FtpReply reply = _client.LastReply;
			return reply.Code == "550" ? null : throw new FtpCommandException(reply);
		}

		long size = await _client.GetFileSize(path, -1, cancellationToken).ConfigureAwait(false);
		if (size >= 0)
		{
			return Entry(path, isDirectory: false, isLink: false, size, default);
		}

		return await _client.DirectoryExists(path, cancellationToken).ConfigureAwait(false)
			? Entry(path, isDirectory: true, isLink: false, 0, default)
			: null;
	}

	/// <inheritdoc/>
	public async Task DownloadAsync(string path, Stream destination, CancellationToken cancellationToken)
	{
		Stream data = await _client.OpenRead(path, FtpDataType.Binary, restart: 0, checkIfFileExists: false, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable dataScope = data.ConfigureAwait(false);
		await data.CopyToAsync(destination, cancellationToken).ConfigureAwait(false);
		await CompleteAsync(data, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task UploadAsync(Stream source, string path, CancellationToken cancellationToken)
	{
		Stream data = await _client.OpenWrite(path, FtpDataType.Binary, checkIfFileExists: false, cancellationToken).ConfigureAwait(false);
		await using ConfiguredAsyncDisposable dataScope = data.ConfigureAwait(false);
		await source.CopyToAsync(data, cancellationToken).ConfigureAwait(false);
		await CompleteAsync(data, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<long?> SizeAsync(string path, CancellationToken cancellationToken)
	{
		// -1 stands for a server that does not offer SIZE and for one that refuses it
		long size = await _client.GetFileSize(path, -1, cancellationToken).ConfigureAwait(false);
		return size >= 0 ? size : null;
	}

	/// <inheritdoc/>
	public Task CreateDirectoryAsync(string path, CancellationToken cancellationToken)
		=> _client.CreateDirectory(path, force: false, cancellationToken);

	/// <inheritdoc/>
	public IAsyncEnumerable<FtpRemoteEntry> ListAsync(string path, CancellationToken cancellationToken) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task DeleteAsync(FtpRemoteEntry listed, CancellationToken cancellationToken) => throw new NotImplementedException();

	/// <inheritdoc/>
	public Task RenameAsync(FtpRemoteEntry listed, string destination, CancellationToken cancellationToken) => throw new NotImplementedException();

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		using CancellationTokenSource quit = new(_quitTimeout);

		// What the step did stands whether or not the goodbye works, and the connection is dropped either way
		await _client.Disconnect(quit.Token).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		await _client.DisposeAsync().ConfigureAwait(false);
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

	private static FtpRemoteEntry Entry(string path, bool isDirectory, bool isLink, long size, DateTime modified)
		=> new(path[(path.TrimEnd('/').LastIndexOf('/') + 1)..], path, isDirectory, isLink, size, DateTime.SpecifyKind(modified, DateTimeKind.Utc));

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
