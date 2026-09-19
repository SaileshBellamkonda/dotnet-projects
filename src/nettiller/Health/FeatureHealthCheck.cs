// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// The check that reports which features are in force, by seam and key, and whether the findings about them include a problem.
/// </summary>
/// <remarks>
/// <para>
/// The check reads the <see cref="FeatureCatalog"/> and nothing else: the catalog is configuration, so the check has no counters, no clock and no options. It is not one of the default checks and no registration adds it by
/// itself. A host adds it with <see cref="FeatureHealthCheckBuilderExtensions.AddFeatureHealthCheck{T}"/> (<c>AddFeatureHealthCheck&lt;FeatureHealthCheck&gt;(owner, name)</c> inside
/// <see cref="FeatureScopeExtensions.ConfigureObservability"/>), then adds the registrations of <see cref="FeatureHealthChecks.CreateRegistrations"/> to the host's health checks.
/// </para>
/// <para>
/// <b>The grade.</b> The check is healthy while the findings hold no open problem (a problem that an update of the host settled does not count), and degraded while they hold one. It is never unhealthy: a problem in the catalog is a mistake in the configuration that a host that validates on
/// start refuses to start with, and for a host that does not it is a reason to look, not a reason to take the process out of rotation. Information findings do not change the grade.
/// </para>
/// <para>
/// <b>The data.</b> <c>features</c> maps the id of each seam that has a feature in force to the keys of those features (a key that is in force in several credential domains is listed once, and no credential domain is
/// named); <c>featureCount</c> and <c>seamCount</c> count the keys and the seams listed; <c>informationCount</c> and <c>problemCount</c> count the findings of each severity. The ids and the keys follow the name grammar of the
/// feature model, and the description is fixed text, so nothing that a device or a user supplied reaches the result. The text of a finding is not part of it.
/// </para>
/// </remarks>
public sealed class FeatureHealthCheck : IHealthCheck
{
	/// <summary>The description when the findings hold no problem.</summary>
	internal const string HEALTHY = "The registered NetTiller features have no recorded problems.";

	/// <summary>The description when the findings hold a problem.</summary>
	internal const string DEGRADED = "The registered NetTiller features have recorded problems.";

	private readonly FeatureCatalog _catalog;

	/// <summary>Initializes a new instance of the <see cref="FeatureHealthCheck"/> class.</summary>
	/// <param name="catalog">The catalog of the features that the verbs registered; the container supplies it once a verb has recorded something.</param>
	/// <exception cref="ArgumentNullException"><paramref name="catalog"/> is <see langword="null"/>.</exception>
	public FeatureHealthCheck(FeatureCatalog catalog)
	{
		ArgumentNullException.ThrowIfNull(catalog);

		_catalog = catalog;
	}

	/// <inheritdoc/>
	public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		Dictionary<string, string[]> features = KeysBySeam(_catalog);
		IReadOnlyList<FeatureFinding> findings = _catalog.Findings;
		int problems = _catalog.OpenProblems.Count;
		Dictionary<string, object> data = new()
		{
			["features"] = features,
			["featureCount"] = features.Values.Sum(static keys => keys.Length),
			["seamCount"] = features.Count,
			["informationCount"] = findings.Count(static finding => finding.Severity == FeatureSeverity.Information),
			["problemCount"] = problems,
		};
		return Task.FromResult(problems > 0
			? NetTillerHealthResult.Of(context, HealthStatus.Degraded, DEGRADED, data)
			: NetTillerHealthResult.Of(context, HealthStatus.Healthy, HEALTHY, data));
	}

	/// <summary>Groups the features that are in force by seam.</summary>
	/// <param name="catalog">The catalog.</param>
	/// <returns>The keys of the features in force, for each seam that has one, in the order the seams and the keys were first put in force. A key that several credential domains put in force is listed once; seams and keys are compared ignoring case.</returns>
	internal static Dictionary<string, string[]> KeysBySeam(FeatureCatalog catalog)
	{
		Dictionary<string, List<string>> bySeam = new(StringComparer.OrdinalIgnoreCase);
		foreach (FeatureRecord record in catalog.Effective)
		{
			if (!bySeam.TryGetValue(record.Seam, out List<string>? keys))
			{
				keys = [];
				bySeam[record.Seam] = keys;
			}

			if (!keys.Contains(record.Key, StringComparer.OrdinalIgnoreCase))
			{
				keys.Add(record.Key);
			}
		}

		return bySeam.ToDictionary(static pair => pair.Key, static pair => pair.Value.ToArray(), StringComparer.OrdinalIgnoreCase);
	}
}
