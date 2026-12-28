// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using FluentFTP;

namespace GoldBull.Workflow.Steps.Ftp.Internal;

/// <summary>A FluentFTP client whose control connection is a <see cref="BoundedControlStream"/>.</summary>
/// <param name="settings">The server and the sign-in.</param>
/// <param name="config">How the client behaves.</param>
/// <remarks>It connects once: the client is configured never to connect again by itself.</remarks>
internal sealed class BoundedFtpClient(FtpConnectionSettings settings, FtpConfig config)
	: AsyncFtpClient(settings.Host, settings.UserName, settings.Password, settings.Port, config)
{
	// Replies to the sign-in and to the commands of a step; thousands of commands stay well below it
	private const long CONTROL_BYTES = 4 * 1024 * 1024;

	/// <inheritdoc/>
	public override Task Connect(bool reConnect, CancellationToken token = default)
	{
		if (m_stream is null)
		{
			BoundedControlStream stream = new(this, CONTROL_BYTES);

			// The base client attaches this only to a stream it makes itself. Without it the pin and the data connections would not work
			stream.ValidateCertificate += FireValidateCertficate;
			m_stream = stream;
		}

		return base.Connect(reConnect, token);
	}
}
