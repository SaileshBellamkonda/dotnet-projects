// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Providers;

/// <summary>
/// A hand-written provider that has no entry and knows no template: the smallest implementation of <see cref="ITextExtractTemplateProvider"/> a consumer can write.
/// </summary>
internal sealed class EmptyTemplateProvider : ITextExtractTemplateProvider
{
	private readonly TemplateLibrary _library = SampleTemplates.Library(SampleTemplates.EMPTY_CATALOG, new Dictionary<string, string>());

	/// <inheritdoc/>
	public LibraryLookup? Find(string platform, string command)
	{
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(command);

		return null;
	}

	/// <inheritdoc/>
	public TemplateParseResult GetTemplate(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		// The engine builds the result of an unknown name; its constructor is not public.
		return _library.GetTemplate(name);
	}
}
