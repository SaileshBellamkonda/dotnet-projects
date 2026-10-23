// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Acme;

/// <summary>
/// What the scenarios read from a built provider and from a builder: the findings, the features in force and the history of one seam, as a host or a verb reads them with the public API.
/// </summary>
/// <remarks>
/// The default groups of NetTiller.Core are in the catalog of every <c>AddNetTiller</c> (the in-process coordinator, the detector and the file sink among them), so a scenario judges the part of the catalog that is on the seam it uses.
/// </remarks>
internal static class AcmeProbe
{
	/// <summary>The owner of the verbs of another package, so that a scenario has two owners.</summary>
	internal const string CONTOSO = "Contoso.NetTiller.Probe";

	/// <summary>Reads the findings that the log holds for a seam.</summary>
	/// <param name="provider">The provider built from the service collection.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <returns>The findings of the seam, in the order they were written.</returns>
	internal static List<FeatureFinding> FindingsOf(ServiceProvider provider, string seam) =>
		[.. provider.GetRequiredService<FeatureCatalog>().Findings.Where(finding => finding.Seam == seam)];

	/// <summary>Reads the features that are in force on a seam, in the order they were put in force.</summary>
	/// <param name="provider">The provider built from the service collection.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <returns>The records in force on the seam.</returns>
	internal static List<FeatureRecord> EffectiveOf(ServiceProvider provider, string seam) =>
		[.. provider.GetRequiredService<FeatureCatalog>().Effective.Where(record => record.Seam == seam)];

	/// <summary>Reads what was recorded on a seam, one record for each call that changed something.</summary>
	/// <param name="provider">The provider built from the service collection.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <returns>The records of the seam, in the order they were written.</returns>
	internal static List<FeatureRecord> HistoryOf(ServiceProvider provider, string seam) =>
		[.. provider.GetRequiredService<FeatureCatalog>().History.Where(record => record.Seam == seam)];

	/// <summary>Reads the features that are in force on a seam at registration time, before any provider exists.</summary>
	/// <param name="builder">The builder whose service collection is read.</param>
	/// <param name="seam">The id of the seam.</param>
	/// <returns>The records in force on the seam.</returns>
	internal static List<FeatureRecord> InForceAt(IFeatureBuilder builder, string seam) =>
		[.. FeatureRecording.Effective(builder).Where(record => record.Seam == seam)];

	/// <summary>Selects an actor provider as another package would: its own owner, its own key, the same seam.</summary>
	/// <param name="builder">The NetTiller builder.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	internal static INetTillerBuilder UseContosoActorProvider(this INetTillerBuilder builder)
	{
		builder.Services.RemoveAll<IActorProvider>();
		builder.Services.AddSingleton<IActorProvider, ContosoActorProvider>();
		FeatureOperations.Select(builder, CONTOSO, FeatureSeams.ACTOR_PROVIDER, FeatureNames.OfType(typeof(ContosoActorProvider)), FeatureScope.Container);
		return builder;
	}

	/// <summary>The actor provider of the other package; it knows nobody.</summary>
	[SuppressMessage("Performance", "CA1812", Justification = "Created by the container of the scenarios.")]
	internal sealed class ContosoActorProvider : IActorProvider
	{
		/// <inheritdoc/>
		public OperationActor? GetActor() => null;
	}

	/// <summary>A builder that a package implements itself, over a service collection of its own, so that nothing but the collection is shared with the core.</summary>
	/// <param name="services">The service collection.</param>
	/// <param name="name">The service key of the credential domain, or <see langword="null"/> for the default builder.</param>
	internal sealed class PlainBuilder(IServiceCollection services, string? name = null) : IFeatureBuilder
	{
		/// <inheritdoc/>
		public IServiceCollection Services { get; } = services;

		/// <inheritdoc/>
		public string? Name { get; } = name;
	}
}
