// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Integration.AotSmoke;

/// <summary>
/// The output of the smoke host: deterministic lines on standard output that CI compares with <c>expected-output.txt</c>, and the count of checks that failed.
/// </summary>
/// <remarks>
/// A line never carries a port, a path, a time, a duration, a generated identifier or a secret, because the same text must come out of every run and every build mode. Lines end in
/// a line feed on every platform.
/// </remarks>
internal static class SmokeOutput
{
	private static int _failures;

	/// <summary>Gets the number of checks that failed.</summary>
	internal static int Failures => Volatile.Read(ref _failures);

	/// <summary>Writes one line.</summary>
	/// <param name="text">The text of the line.</param>
	internal static void Line(string text)
	{
		Console.Out.Write(text);
		Console.Out.Write('\n');
	}

	/// <summary>Starts the output of a step.</summary>
	/// <param name="step">The name of the step.</param>
	internal static void Section(string step) => Line("== " + step);

	/// <summary>Writes a fact: a name and the value the run found.</summary>
	/// <param name="name">What the value is.</param>
	/// <param name="value">The value, already formatted.</param>
	internal static void Fact(string name, string value) => Line(name + ": " + value);

	/// <summary>Writes the result of a check, <c>ok</c> or <c>FAIL</c>, and counts a failure.</summary>
	/// <param name="what">What was checked.</param>
	/// <param name="condition">Whether the check held.</param>
	internal static void Check(string what, bool condition)
	{
		if (!condition)
		{
			_ = Interlocked.Increment(ref _failures);
		}

		Line((condition ? "ok " : "FAIL ") + what);
	}

	/// <summary>Counts a failure that was not a check (an exception, a timeout).</summary>
	/// <param name="what">What failed.</param>
	internal static void Fail(string what)
	{
		_ = Interlocked.Increment(ref _failures);
		Line("FAIL " + what);
	}

	/// <summary>
	/// Writes the features in force in a catalog and the count of its findings: one line per seam with its kind and the number of features, then one indented line per feature with its key, scope,
	/// credential domain and owner, and last the number of findings by severity.
	/// </summary>
	/// <param name="catalog">The catalog of the application.</param>
	/// <remarks>The order is the same on every run: seams, then keys, then scopes, then domains and owners. Seams, keys, domains and owners are compared in ordinal order; scopes follow the order of <see cref="FeatureScope"/>, the credential domain before the whole container. The domain is the service key of the builder that recorded the feature, or <c>-</c> for the unkeyed one; a feature of the whole container writes it too.</remarks>
	internal static void Catalog(FeatureCatalog catalog)
	{
		ArgumentNullException.ThrowIfNull(catalog);

		IReadOnlyList<FeatureRecord> effective = catalog.Effective;
		Fact("effective features", Number(effective.Count));

		foreach (IGrouping<string, FeatureRecord> seam in effective.GroupBy(static record => record.Seam, StringComparer.Ordinal).OrderBy(static group => group.Key, StringComparer.Ordinal))
		{
			SeamKind? kind = FeatureSeams.KindOf(seam.Key);
			Line("seam " + seam.Key + " [" + (kind?.ToString() ?? "unknown") + "]: " + Number(seam.Count()));

			foreach (FeatureRecord record in seam.OrderBy(static record => record.Key, StringComparer.Ordinal).ThenBy(static record => record.Scope).ThenBy(static record => record.Domain, StringComparer.Ordinal).ThenBy(static record => record.Owner, StringComparer.Ordinal))
			{
				Line("  " + record.Key + " | " + record.Scope + " | " + (record.Domain ?? "-") + " | " + record.Owner);
			}
		}

		Fact("information findings", Number(catalog.Findings.Count(static finding => finding.Severity == FeatureSeverity.Information)));
		Fact("problem findings", Number(catalog.Findings.Count(static finding => finding.Severity == FeatureSeverity.Problem)));
	}

	/// <summary>Formats a number the same way on every machine.</summary>
	/// <param name="value">The number.</param>
	/// <returns>The digits.</returns>
	internal static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

	/// <summary>Formats a boolean as <c>yes</c> or <c>no</c>.</summary>
	/// <param name="value">The value.</param>
	/// <returns><c>yes</c> or <c>no</c>.</returns>
	internal static string YesNo(bool value) => value ? "yes" : "no";
}
