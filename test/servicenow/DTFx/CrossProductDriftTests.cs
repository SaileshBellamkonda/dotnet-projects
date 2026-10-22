// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.DTFx;

/// <summary>
/// Guards the ticket-dedup sources that the DTFx product and the Workflow product each hold a copy of, because the two products must not reference each other.
/// </summary>
/// <remarks>
/// <para>
/// The copies are <c>Abstractions/Planning/*.cs</c>, <c>Abstractions/Ticket*.cs</c>, the constants file of each product and <c>Internal/ServiceNowTicketQueryBuilder.cs</c>.
/// Before they are compared, the product namespace and the name of the product's constants class are each replaced by one token.
/// </para>
/// <para>
/// A pair is either identical, or listed with the reason it differs: as differing in its documentation alone (its code is still compared), or as differing in its code. A pair that
/// differs and is not listed, a listed pair that no longer differs that way, and a file that one product alone holds without being listed, all fail.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class CrossProductDriftTests
{
	private const string QUERY_BUILDER = "Internal/ServiceNowTicketQueryBuilder.cs";

	private const string TERMS = "The documentation names the engine's terms: orchestration and activity, or workflow and step.";

	private static readonly Dictionary<string, string> _documentationDiffers = new(StringComparer.Ordinal)
	{
		["Abstractions/TicketDedupGroupSummaryV1.cs"] = TERMS,
		["Abstractions/TicketDedupResultV1.cs"] = TERMS,
		["Abstractions/TicketDedupScopes.cs"] = TERMS,
		["Abstractions/TicketDedupValidation.cs"] = TERMS,
		["Abstractions/TicketDuplicateFindResultV1.cs"] = TERMS,
		["Abstractions/TicketDuplicateResolveRequestV1.cs"] = TERMS,
		["Abstractions/TicketDuplicateResolveResultV1.cs"] = TERMS,
		["Abstractions/TicketId.cs"] = "The usage example in the documentation is written differently.",
		["Abstractions/TicketQuery.cs"] = TERMS,
		["Abstractions/TicketRecordV1.cs"] = TERMS,
		["Abstractions/TicketResolutionTemplate.cs"] = TERMS,
		["Abstractions/TicketResolutionV1.cs"] = TERMS,
		["Abstractions/TicketRetryPolicyV1.cs"] = TERMS,
	};

	private static readonly Dictionary<string, string> _codeDiffers = new(StringComparer.Ordinal)
	{
		["Abstractions/Planning/TicketComparisonRule.cs"] = "The rule type is JObject or JsonObject.",
		["Abstractions/Planning/TicketDuplicateMatcher.cs"] = "Only a workflow step receives a cancellation token, which the matcher checks before each evaluation.",
		["Abstractions/ServiceNowConstants.cs"] = "The name constants are called after orchestrations and activities, or after workflows and steps.",
		["Abstractions/TicketComparisonRules.cs"] = "The rule type is JObject, read with Newtonsoft.Json, or JsonObject, read with System.Text.Json.",
		["Abstractions/TicketDedupBase.cs"] = "Only a workflow step receives a cancellation token, so only that copy handles cancellation and a product's timeout apart.",
		["Abstractions/TicketDedupInputV1.cs"] = "The rule type is JObject or JsonObject.",
		["Abstractions/TicketDuplicateFindRequestV1.cs"] = "The rule type is JObject or JsonObject.",
	};

	private static readonly Dictionary<string, string> _oneProductOnly = new(StringComparer.Ordinal);

	[GeneratedRegex(@"GoldBull\.ServiceNow\.(DTFx|Workflow)\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 5000)]
	private static partial Regex ProductNamespace();

	[GeneratedRegex(@"\bServiceNow(DTFx|Workflow)Constants\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 5000)]
	private static partial Regex ProductConstants();

	private static string Normalize(string source) =>
		ProductConstants().Replace(ProductNamespace().Replace(source.ReplaceLineEndings("\n"), "GoldBull.ServiceNow.<Product>"), "ServiceNow<Product>Constants");

	private static IEnumerable<string> Code(string source) =>
		source.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Where(static line => !line.StartsWith("//", StringComparison.Ordinal));

	// The pairs that drifted, one message each; the sources are keyed by the path that both products' copies share.
	private static List<string> Compare(Dictionary<string, string> dtfx, Dictionary<string, string> workflow)
	{
		List<string> violations = [];
		foreach (string path in dtfx.Keys.Union(workflow.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
		{
			if (!dtfx.TryGetValue(path, out string? first) || !workflow.TryGetValue(path, out string? second))
			{
				if (!_oneProductOnly.ContainsKey(path))
				{
					violations.Add($"{path}: only one product has this file.");
				}

				continue;
			}

			first = Normalize(first);
			second = Normalize(second);
			bool identical = string.Equals(first, second, StringComparison.Ordinal);
			bool sameCode = identical || Code(first).SequenceEqual(Code(second), StringComparer.Ordinal);
			string? violation = (_oneProductOnly.ContainsKey(path), _documentationDiffers.ContainsKey(path), _codeDiffers.ContainsKey(path)) switch
			{
				(true, _, _) => "is listed as held by one product, but both have it.",
				(_, true, _) when identical => "is listed as differing, but the copies are identical.",
				(_, true, _) when !sameCode => "is listed as differing in documentation alone, but the code differs.",
				(_, _, true) when sameCode => "is listed as differing in code, but the code is the same.",
				(_, false, false) when !identical => "the copies differ.",
				_ => null,
			};
			if (violation is not null)
			{
				violations.Add($"{path}: {violation}");
			}
		}

		return violations;
	}

	private static Dictionary<string, string> Sources(string product)
	{
		DirectoryInfo? root = new(AppContext.BaseDirectory);
		while (root is not null && !File.Exists(Path.Combine(root.FullName, "dotnet-projects.slnx")))
		{
			root = root.Parent;
		}

		if (root is null)
		{
			throw new InvalidOperationException("The repository root (dotnet-projects.slnx) was not found above the test binaries.");
		}

		string folder = Path.Combine(root.FullName, "src", "servicenow", product);
		(string Folder, string Pattern)[] shared =
		[
			("Abstractions/Planning", "*.cs"),
			("Abstractions", "Ticket*.cs"),
			("Abstractions", "ServiceNow*Constants.cs"),
			("Internal", "ServiceNowTicketQueryBuilder.cs"),
		];
		Dictionary<string, string> sources = new(StringComparer.Ordinal);
		foreach ((string relative, string pattern) in shared)
		{
			string directory = Path.Combine(folder, relative);
			string[] files = Directory.Exists(directory) ? Directory.GetFiles(directory, pattern) : [];
			if (files.Length == 0)
			{
				throw new InvalidOperationException($"No '{pattern}' file was found in '{directory}'. Update the list of shared sources if the folder moved.");
			}

			foreach (string file in files)
			{
				// The files whose names carry the engine's term get one name for both products.
				string name = Path.GetFileName(file)
					.Replace($"ServiceNow{product}Constants", "ServiceNowConstants", StringComparison.Ordinal)
					.Replace("ActivitiesBase", "Base", StringComparison.Ordinal)
					.Replace("StepsBase", "Base", StringComparison.Ordinal);
				sources.Add($"{relative}/{name}", File.ReadAllText(file));
			}
		}

		return sources;
	}

	#region Sources

	/// <summary>
	/// Verifies that no copy of a shared source has drifted from the other product's copy without a listed reason, and that every list entry still names a file.
	/// </summary>
	[Fact]
	public void SharedSources_DifferOnlyAsListed()
	{
		// Arrange
		Dictionary<string, string> dtfx = Sources("DTFx");
		Dictionary<string, string> workflow = Sources("Workflow");

		// Act
		List<string> violations = Compare(dtfx, workflow);

		// Assert
		Assert.Empty(violations);
		string[] listed = [.. _documentationDiffers.Keys, .. _codeDiffers.Keys, .. _oneProductOnly.Keys];
		Assert.DoesNotContain(listed, path => !dtfx.ContainsKey(path) && !workflow.ContainsKey(path));
	}

	/// <summary>
	/// Verifies that the two query builders are identical, documentation included; they are not allowed an entry in any list.
	/// </summary>
	[Fact]
	public void QueryBuilders_AreIdentical()
	{
		// Act
		string dtfx = Normalize(Sources("DTFx")[QUERY_BUILDER]);
		string workflow = Normalize(Sources("Workflow")[QUERY_BUILDER]);

		// Assert
		Assert.Equal(dtfx, workflow);
		Assert.False(_documentationDiffers.ContainsKey(QUERY_BUILDER) || _codeDiffers.ContainsKey(QUERY_BUILDER) || _oneProductOnly.ContainsKey(QUERY_BUILDER));
	}

	#endregion

	#region The comparison

	/// <summary>
	/// Verifies each way a pair can drift: an unlisted difference, a listed difference that is gone or has grown, and a file that one product alone holds.
	/// </summary>
	/// <param name="path">The path of the pair.</param>
	/// <param name="dtfx">The DTFx copy, or <see langword="null"/> when there is none.</param>
	/// <param name="workflow">The Workflow copy, or <see langword="null"/> when there is none.</param>
	[Theory]
	[InlineData("Abstractions/TicketNew.cs", "class A;", "class B;")]
	[InlineData("Abstractions/TicketNew.cs", "/// one\nclass A;", "/// two\nclass A;")]
	[InlineData("Abstractions/TicketNew.cs", "class A;", null)]
	[InlineData("Abstractions/TicketNew.cs", null, "class A;")]
	[InlineData("Abstractions/TicketQuery.cs", "class A;", "class A;")]
	[InlineData("Abstractions/TicketQuery.cs", "/// one\nclass A;", "/// two\nclass B;")]
	[InlineData("Abstractions/TicketDedupBase.cs", "class A;", "class A;")]
	[InlineData("Abstractions/TicketDedupBase.cs", "/// one\nclass A;", "/// two\nclass A;")]
	public void Compare_WithADriftedPair_ReportsIt(string path, string? dtfx, string? workflow)
	{
		// Arrange
		Dictionary<string, string> first = dtfx is null ? [] : new() { [path] = dtfx };
		Dictionary<string, string> second = workflow is null ? [] : new() { [path] = workflow };

		// Act
		List<string> violations = Compare(first, second);

		// Assert
		Assert.StartsWith(path, Assert.Single(violations), StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a pair which differs only in the product namespace, the constants class and the line endings is identical.
	/// </summary>
	[Fact]
	public void Compare_WithTheProductNamesOnly_ReportsNothing()
	{
		// Arrange
		Dictionary<string, string> dtfx = new() { ["Abstractions/TicketNew.cs"] = "namespace GoldBull.ServiceNow.DTFx;\r\nint x = ServiceNowDTFxConstants.MAX;" };
		Dictionary<string, string> workflow = new() { ["Abstractions/TicketNew.cs"] = "namespace GoldBull.ServiceNow.Workflow;\nint x = ServiceNowWorkflowConstants.MAX;" };

		// Act
		List<string> violations = Compare(dtfx, workflow);

		// Assert
		Assert.Empty(violations);
	}

	#endregion
}
