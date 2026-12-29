// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// Receives the banners a server shows before authentication is complete.
/// </summary>
/// <remarks>
/// <para>
/// An instance is safe to use from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 4252 section 5.4.
/// </para>
/// </remarks>
public interface ISshBannerHandler
{
	/// <summary>Takes one banner.</summary>
	/// <param name="banner">The banner.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that completes when the banner is taken. Authentication waits for it.</returns>
	ValueTask HandleAsync(SshBanner banner, CancellationToken cancellationToken = default);
}
