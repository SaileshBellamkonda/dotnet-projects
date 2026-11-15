// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Sample;

/// <summary>
/// Adds the sample to a builder with the parts a test holds on to, so a test chain reads like the chain of a host.
/// </summary>
internal static class SamplePartsExtensions
{
	/// <summary>Adds the whole sample, built from the given parts.</summary>
	/// <param name="builder">The builder of the credential domain.</param>
	/// <param name="parts">The parts the sample registers.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	internal static INetTillerBuilder AddSampleParts(this INetTillerBuilder builder, SampleParts parts) =>
		builder.AddSample(parts.Device, parts.Transcripts, parts.Audit, parts.Approvals, parts.EnvironmentSecrets, parts.FileSecrets);
}
