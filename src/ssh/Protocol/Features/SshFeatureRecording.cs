// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// Writes and reads the feature log directly, for what <see cref="SshFeatureOperations"/> does not cover.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class SshFeatureRecording
{
	/// <summary>Writes a record.</summary>
	/// <typeparam name="TBuilder">The kind of builder.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="seam">The seam.</param>
	/// <param name="key">The key.</param>
	/// <param name="action">What was done.</param>
	/// <param name="scope">What the feature belongs to.</param>
	/// <param name="owner">The package.</param>
	/// <returns><paramref name="builder"/>.</returns>
	public static TBuilder RecordFeature<TBuilder>(this TBuilder builder, string seam, string key, SshFeatureAction action, SshFeatureScope scope, string owner)
		where TBuilder : ISshFeatureBuilder
	{
		Check(builder, seam, key, owner);

		if (!Enum.IsDefined(action))
		{
			throw new ArgumentOutOfRangeException(nameof(action), action, "Unknown action.");
		}

		if (!Enum.IsDefined(scope))
		{
			throw new ArgumentOutOfRangeException(nameof(scope), scope, "Unknown scope.");
		}

		SshFeatureSetup.ForWriting(builder.Services).Log.Add(new SshFeatureRecord(seam, key, action, scope, builder.Name, owner), SshFeatureRoles.Of(builder, seam));

		return builder;
	}

	/// <summary>Writes a finding.</summary>
	/// <typeparam name="TBuilder">The kind of builder.</typeparam>
	/// <param name="builder">The builder.</param>
	/// <param name="seam">The seam.</param>
	/// <param name="key">The key.</param>
	/// <param name="severity">Whether it stops the host.</param>
	/// <param name="text">What to say, with no secret and nothing from a peer or a user.</param>
	/// <param name="owner">The package.</param>
	/// <returns><paramref name="builder"/>.</returns>
	public static TBuilder RecordFinding<TBuilder>(this TBuilder builder, string seam, string key, SshFeatureSeverity severity, string text, string owner)
		where TBuilder : ISshFeatureBuilder
	{
		Check(builder, seam, key, owner);
		ArgumentException.ThrowIfNullOrWhiteSpace(text);

		if (!Enum.IsDefined(severity))
		{
			throw new ArgumentOutOfRangeException(nameof(severity), severity, "Unknown severity.");
		}

		SshFeatureSetup.ForWriting(builder.Services).Log.Add(new SshFeatureFinding(seam, key, builder.Name, severity, text, owner));

		return builder;
	}

	/// <summary>Lists the features in force while the set-up is still running.</summary>
	/// <param name="builder">The builder.</param>
	/// <returns>The features of the container.</returns>
	public static IReadOnlyList<SshFeatureRecord> Effective(ISshFeatureBuilder builder)
	{
		ArgumentNullException.ThrowIfNull(builder);

		return SshFeatureSetup.Find(builder.Services)?.Log.Effective() ?? [];
	}

	private static void Check(ISshFeatureBuilder builder, string seam, string key, string owner)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentException.ThrowIfNullOrWhiteSpace(seam);
		ArgumentException.ThrowIfNullOrWhiteSpace(key);
		ArgumentException.ThrowIfNullOrWhiteSpace(owner);
	}
}
