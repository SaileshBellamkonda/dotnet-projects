// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// A host that registered NetTiller and the default templates of the umbrella package, the packs of the vendors: its structured chain is the production path from a platform name to the templates, through the adapter of the output parser and the driver registry.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects the fixture into the constructor of public test classes, which forces it to be public.")]
public sealed class ChainHost : IDisposable
{
	private readonly ServiceProvider _provider;

	/// <summary>Initializes a new instance of the <see cref="ChainHost"/> class.</summary>
	public ChainHost()
	{
		ServiceCollection services = [];
		_ = services.AddNetTillerWithDefaultDrivers().UseTextExtractTemplates(static templates => templates.AddEveryTemplate());
		_provider = services.BuildServiceProvider();
		Chain = _provider.GetRequiredService<StructuredOutputParserChain>();
	}

	/// <summary>Gets the chain of the host.</summary>
	public StructuredOutputParserChain Chain { get; }

	/// <inheritdoc/>
	public void Dispose() => _provider.Dispose();
}
