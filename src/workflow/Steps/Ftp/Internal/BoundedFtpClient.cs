// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using FluentFTP;

namespace GoldBull.Workflow.Steps.Ftp.Internal;

/// <summary>A FluentFTP client whose control connection is a <see cref="BoundedControlStream"/>.</summary>
/// <param name="settings">The sign-in and the port.</param>
/// <param name="host">The name of the server, as this session writes it.</param>
/// <param name="config">How the client behaves.</param>
/// <remarks>It connects once: the client is configured never to connect again by itself.</remarks>
internal sealed class BoundedFtpClient(FtpConnectionSettings settings, string host, FtpConfig config)
	: AsyncFtpClient(host, settings.UserName, settings.Password, settings.Port, config)
{
	// What the server may send before the next command: a greeting or one reply
	private const long REPLY_BYTES = 1024 * 1024;

	/// <summary>Sends a command that answers with a listing on a data connection, which the caller reads.</summary>
	/// <param name="command">The command.</param>
	/// <param name="cancellationToken">The token of the step.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the data connection.</returns>
	public Task<FtpDataStream> OpenListingAsync(string command, CancellationToken cancellationToken)
		=> OpenDataStreamAsync(command, restart: 0, cancellationToken);

	/// <inheritdoc/>
	public override Task Connect(bool reConnect, CancellationToken token = default)
	{
		if (m_stream is null)
		{
			BoundedControlStream stream = new(this, REPLY_BYTES);

			// The base client attaches this only to a stream it makes itself. Without it the pin and the data connections would not work
			stream.ValidateCertificate += FireValidateCertficate;
			m_stream = stream;
		}

		return base.Connect(reConnect, token);
	}
}
