// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.ThirdPartyExtension;

/// <summary>
/// A subsystem that sends back what it receives.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SampleEchoSubsystem : ISshSubsystem
{
	/// <inheritdoc/>
	public string Name => SampleNames.SUBSYSTEM;

	/// <inheritdoc/>
	public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		ISshChannel channel = await request.AcceptAsync(cancellationToken).ConfigureAwait(false);
		await using (channel.ConfigureAwait(false))
		{
			await channel.Stream.CopyToAsync(channel.Stream, cancellationToken).ConfigureAwait(false);
			await channel.CompleteWritesAsync(cancellationToken).ConfigureAwait(false);
		}
	}
}
