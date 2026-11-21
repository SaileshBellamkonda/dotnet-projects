// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>A provider that the container cannot create, because it has no public constructor.</summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container is asked to create it and refuses.")]
internal sealed class UnconstructableTemplateProvider : ITextExtractTemplateProvider
{
	/// <summary>Initializes a new instance of the <see cref="UnconstructableTemplateProvider"/> class; the constructor is internal on purpose.</summary>
	internal UnconstructableTemplateProvider()
	{
	}

	/// <inheritdoc/>
	public LibraryLookup? Find(string platform, string command) => null;

	/// <inheritdoc/>
	public TemplateParseResult GetTemplate(string name) => throw new NotSupportedException("The provider is never created.");
}
