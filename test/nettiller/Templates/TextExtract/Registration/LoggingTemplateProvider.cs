// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Providers;

namespace GoldBull.NetTiller.Templates.TextExtract.Registration;

/// <summary>
/// A provider double that has no entry and knows no template, and writes its label into a shared log whenever it is asked, so that a test can tell which providers a composition holds and in which order it asks them.
/// </summary>
/// <param name="label">The text that the provider writes into the log.</param>
/// <param name="log">The shared log.</param>
internal abstract class LoggingTemplateProvider(string label, ConcurrentQueue<string> log) : ITextExtractTemplateProvider
{
	private readonly EmptyTemplateProvider _empty = new();

	/// <inheritdoc/>
	public LibraryLookup? Find(string platform, string command)
	{
		log.Enqueue(label);
		return _empty.Find(platform, command);
	}

	/// <inheritdoc/>
	public TemplateParseResult GetTemplate(string name)
	{
		log.Enqueue(label);
		return _empty.GetTemplate(name);
	}
}
