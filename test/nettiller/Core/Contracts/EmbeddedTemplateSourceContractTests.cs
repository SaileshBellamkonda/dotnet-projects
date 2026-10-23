// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using GoldBull.NetTiller.Core.Parsing;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Contracts;

/// <summary>
/// The template source contract suite, run against <see cref="EmbeddedTemplateSource"/>: the source over the resources that an assembly embeds below a prefix. The assembly is the test assembly double of the tests of the core,
/// <see cref="ResourceAssembly"/>, behind a thin adapter that serializes its calls, because the double records every request in a list that is not safe for concurrent calls and the scenario of the concurrent calls would otherwise
/// test the double and not the source.
/// </summary>
/// <remarks>
/// A source over an assembly is read only and can be made empty (an assembly with nothing below the prefix), so every scenario of the suite applies and none is reported as not applicable. The suite tests of the doubles that break
/// one clause each are in <see cref="TemplateSourceContractSuiteTests"/>.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EmbeddedTemplateSourceContractTests
{
	/// <summary>Gets the scenarios of the template source suite.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> Scenarios => [.. TemplateSourceContractScenarios.All.Select(static scenario => scenario.Name)];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// Verifies that the embedded template source keeps the template source contract.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[MemberData(nameof(Scenarios))]
	public async Task TemplateSource_EmbeddedSource_KeepsTheContract(string scenario)
	{
		// Arrange
		await using EmbeddedHarness harness = new();

		// Act and Assert
		await TemplateSourceContractScenarios.Find(scenario).RunAsync(harness, Ct);
	}

	/// <summary>
	/// Verifies that the harness is what it claims to be: the source lists exactly the resources below the prefix (not the one outside it), and the scenario of the empty source has a source to run on, so that no scenario of the suite
	/// is left not applicable.
	/// </summary>
	/// <returns>A task that completes when the checks have run.</returns>
	[Fact]
	public async Task Harness_ListsTheResourcesBelowThePrefix_AndCanMakeAnEmptySource()
	{
		// Arrange
		await using EmbeddedHarness harness = new();

		// Act
		ITemplateSource empty = await harness.CreateEmptySourceAsync(Ct);

		// Assert
		Assert.Equal(["show-interfaces.template", "show-version.template", "sub/show-clock.template"], harness.Source.Names);
		Assert.Equal(harness.Source.Names.Order(StringComparer.Ordinal), harness.Contents.Keys.Order(StringComparer.Ordinal));
		Assert.True(harness.Capabilities.CanBeEmpty);
		Assert.Empty(empty.Names);
	}

	private sealed class EmbeddedHarness : ITemplateSourceContractHarness
	{
		private const string PREFIX = "templates/";

		private static readonly (string Name, string Content)[] _resources =
		[
			("show-version.template", "Value VERSION (\\S+)\n\nStart\n  ^Version ${VERSION} -> Record\n"),
			("show-interfaces.template", "Value NAME (\\S+)\n\nStart\n  ^${NAME} is up -> Record\n"),
			("sub/show-clock.template", "Start\n  ^Clock -> Record\n"),
		];

		public TemplateSourceContractCapabilities Capabilities { get; } = new() { CanBeEmpty = true };

		public ITemplateSource Source { get; } = new EmbeddedTemplateSource(new SerializedAssembly(new ResourceAssembly([.. _resources.Select(static resource => (PREFIX + resource.Name, (string?)resource.Content)), ("other/outside.template", "outside")])), PREFIX);

		public IReadOnlyDictionary<string, byte[]> Contents { get; } = _resources.ToDictionary(static resource => resource.Name, static resource => Encoding.UTF8.GetBytes(resource.Content), StringComparer.Ordinal);

		public ValueTask<ITemplateSource> CreateEmptySourceAsync(CancellationToken cancellationToken) =>
			ValueTask.FromResult<ITemplateSource>(new EmbeddedTemplateSource(new SerializedAssembly(new ResourceAssembly([("other/outside.template", "outside")])), PREFIX));

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	// Takes the calls of the assembly double one at a time: the double keeps a list of the requests that is not safe for concurrent calls.
	private sealed class SerializedAssembly(ResourceAssembly inner) : Assembly
	{
		private readonly Lock _gate = new();

		public override string[] GetManifestResourceNames()
		{
			lock (_gate)
			{
				return inner.GetManifestResourceNames();
			}
		}

		public override Stream? GetManifestResourceStream(string name)
		{
			lock (_gate)
			{
				return inner.GetManifestResourceStream(name);
			}
		}
	}
}
