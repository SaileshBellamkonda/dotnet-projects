// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Logs the catalog of the features once when a host starts: one Information line that says how many features are in force and how many seams they belong to.
/// </summary>
/// <remarks>
/// <para>
/// <b>The hook.</b> The line is logged when <see cref="FeatureStartupOptions"/> are validated, and they are validated on start (<c>ValidateOnStart</c>), which a Generic Host runs before it starts its services. Core references
/// no hosting package, and this needs none. The hook is registered together with the feature log, by the first record, finding or requirement that is written to a service collection, so a collection in which nothing
/// was written has no hook and logs nothing. The first <c>AddNetTiller</c> of a collection writes the records of its default groups, so a host that calls it has the hook, and the line counts those groups. A container that is built and used without being started as a host logs no line.
/// </para>
/// <para>
/// <b>Once.</b> The options are created once for each container, but a host can read them through more than one path, each with its own cache, so the validator keeps a flag of its own and logs the first time only.
/// </para>
/// <para>
/// <b>The line.</b> It is one source-generated event of the features block of <see cref="NetTillerLogEvents"/>, with bounded numbers as arguments: no seam, key, owner or credential domain, so nothing that a package or a
/// device wrote reaches the log through it. The counts are those of the report of the feature health check of the health package. The line is the one place for the catalog at start: what the host should be told beyond these counts is
/// added to this event as further arguments.
/// </para>
/// <para>
/// The validation never fails and changes nothing; it is a hook and not a check. A container without logging has no logger and logs nothing.
/// </para>
/// </remarks>
/// <param name="catalog">The catalog of the features.</param>
/// <param name="logger">The logger, or <see langword="null"/> when the container has no logging.</param>
internal sealed partial class FeatureStartupReport(FeatureCatalog catalog, ILogger? logger) : IValidateOptions<FeatureStartupOptions>
{
	private int _reported;

	/// <summary>Registers the hook in a service collection.</summary>
	/// <param name="services">The service collection that a feature log was just created for.</param>
	/// <remarks>The validator is registered with a factory because the logger is optional: the container is not required to have logging, and a constructor that asks for <see cref="ILogger{TCategoryName}"/> would fail the container that has none.</remarks>
	internal static void Register(IServiceCollection services)
	{
		services.AddSingleton<IValidateOptions<FeatureStartupOptions>>(static provider => new FeatureStartupReport(provider.GetRequiredService<FeatureCatalog>(), provider.GetService<ILogger<FeatureStartupReport>>()));
		_ = services.AddOptions<FeatureStartupOptions>().ValidateOnStart();
	}

	/// <inheritdoc/>
	public ValidateOptionsResult Validate(string? name, FeatureStartupOptions options)
	{
		if (logger is not null && Interlocked.Exchange(ref _reported, 1) == 0)
		{
			(int features, int seams) = CountInForce(catalog);
			int information = catalog.Findings.Count(static finding => finding.Severity == FeatureSeverity.Information);
			int problems = catalog.OpenProblems.Count;
			FeaturesInForce(logger, features, seams, information, problems);
		}

		return ValidateOptionsResult.Success;
	}

	/// <summary>Counts the features in force and the seams they belong to.</summary>
	/// <param name="catalog">The catalog of the features.</param>
	/// <returns>The number of keys in force, counted once for each seam across the credential domains and compared without regard to case, and the number of seams that have a key in force.</returns>
	private static (int Features, int Seams) CountInForce(FeatureCatalog catalog)
	{
		Dictionary<string, HashSet<string>> keysBySeam = new(StringComparer.OrdinalIgnoreCase);
		foreach (FeatureRecord record in catalog.Effective)
		{
			if (!keysBySeam.TryGetValue(record.Seam, out HashSet<string>? keys))
			{
				keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
				keysBySeam[record.Seam] = keys;
			}

			_ = keys.Add(record.Key);
		}

		return (keysBySeam.Values.Sum(static keys => keys.Count), keysBySeam.Count);
	}

	/// <summary>Logs that the host started with the features that the verbs registered.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="featureCount">The number of features in force: the keys, counted once across the credential domains.</param>
	/// <param name="seamCount">The number of seams that have a feature in force.</param>
	/// <param name="informationCount">The number of information findings: choices that replaced or applied across domains, none of which stops the start.</param>
	/// <param name="problemCount">The number of problem findings: conflicts that make the validation of the options fail.</param>
	[LoggerMessage(NetTillerLogEvents.Features.FEATURES_IN_FORCE, LogLevel.Information, "NetTiller started with its features in force. FeatureCount={FeatureCount}, SeamCount={SeamCount}, InformationCount={InformationCount}, ProblemCount={ProblemCount}.", EventName = "FeaturesInForce")]
	internal static partial void FeaturesInForce(ILogger logger, int featureCount, int seamCount, int informationCount, int problemCount);
}
