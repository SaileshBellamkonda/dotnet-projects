// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Parsing;

/// <summary>
/// A provider double that forwards to another provider and counts the calls of each member, so that a test can show which member the parser asked.
/// </summary>
/// <param name="inner">The provider that answers.</param>
internal sealed class ProbeTemplateProvider(ITextExtractTemplateProvider inner) : ITextExtractTemplateProvider
{
	private int _findCalls;
	private int _getTemplateCalls;

	/// <summary>Gets the number of calls of <see cref="Find"/>.</summary>
	internal int FindCalls => Volatile.Read(ref _findCalls);

	/// <summary>Gets the number of calls of <see cref="GetTemplate"/>.</summary>
	internal int GetTemplateCalls => Volatile.Read(ref _getTemplateCalls);

	/// <inheritdoc/>
	public LibraryLookup? Find(string platform, string command)
	{
		Interlocked.Increment(ref _findCalls);
		return inner.Find(platform, command);
	}

	/// <inheritdoc/>
	public TemplateParseResult GetTemplate(string name)
	{
		Interlocked.Increment(ref _getTemplateCalls);
		return inner.GetTemplate(name);
	}
}
