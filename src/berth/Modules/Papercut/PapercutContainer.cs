// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Papercut;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="PapercutContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class PapercutContainer(PapercutConfiguration configuration) : DockerContainer(configuration)
{
	/// <summary>
	/// Gets the SMTP port.
	/// </summary>
	public ushort SmtpPort => GetMappedPublicPort(PapercutBuilder.SMTP_PORT);

	/// <summary>
	/// Gets the Papercut base address.
	/// </summary>
	/// <returns>The Papercut base address.</returns>
	public string GetBaseAddress() => new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(PapercutBuilder.HTTP_PORT)).ToString();
}
