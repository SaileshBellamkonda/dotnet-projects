// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// The parser under test, shared by the cases of a test class: the output parser of a container that uses TextExtract with the default templates of the umbrella package, so a fixture runs through the router, the engine and the pack of its vendor
/// as a host reaches them, and the library over each catalog is built once for all the fixtures and not once for each of them.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects the fixture into the constructor of public test classes, which forces it to be public.")]
public sealed class ConformanceParser : IDisposable
{
	private readonly ServiceProvider _provider;

	/// <summary>Initializes a new instance of the <see cref="ConformanceParser"/> class.</summary>
	public ConformanceParser()
	{
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static templates => templates.AddEveryTemplate());
		_provider = services.BuildServiceProvider();
		Provider = _provider.GetRequiredService<ITextExtractTemplateProvider>();
		Parser = _provider.GetRequiredService<ICliOutputParser>();
	}

	/// <summary>Gets the templates of the container: the packs of the vendors.</summary>
	public ITextExtractTemplateProvider Provider { get; }

	/// <summary>Gets the output parser of the container, which routes a platform to the engine that serves it.</summary>
	public ICliOutputParser Parser { get; }

	/// <inheritdoc/>
	public void Dispose() => _provider.Dispose();
}
