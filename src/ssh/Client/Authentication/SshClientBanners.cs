// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Authentication;
using GoldBull.Ssh.Protocol.Transport;

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>The banners of one connection: counted, bounded, escaped and handed to the caller.</summary>
/// <remarks>Specification: RFC 4252 section 5.4.</remarks>
internal sealed class SshClientBanners(SshClientAuthenticationSettings settings)
{
	private int _count;

	public async ValueTask TakeAsync(SshMessage message, CancellationToken cancellationToken)
	{
		SshClientAuthenticationOptions options = settings.Options;

		// The two lengths of the message are not text. The limits hold also for banners that are not delivered.
		// Gap AUT-G6.
		if (++_count > options.MaximumBanners || message.Body.Length - (2 * sizeof(uint)) > options.MaximumBannerLength)
		{
			throw new SshException("The server sends more banner text than is taken.") { DisconnectReason = SshDisconnectReason.ProtocolError };
		}

		SshAuthenticationBanner banner = SshAuthenticationMessages.ParseBanner(message);

		if (options.DeliverBanners && settings.BannerHandler is ISshBannerHandler handler)
		{
			SshBanner shown = new()
			{
				HostName = settings.HostName,
				Port = settings.Port,
				Message = SshPeerText.ForTerminal(banner.Message),
				LanguageTag = SshPeerText.ForLog(banner.LanguageTag),
			};
			await handler.HandleAsync(shown, cancellationToken).ConfigureAwait(false);
		}
	}
}
