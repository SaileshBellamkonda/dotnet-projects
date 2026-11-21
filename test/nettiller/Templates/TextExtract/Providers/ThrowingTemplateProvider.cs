// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Providers;

/// <summary>
/// A provider double whose source is unusable: every call throws the exception it was given, the way a provider reports an unreadable source.
/// </summary>
/// <param name="exception">The exception to throw.</param>
internal sealed class ThrowingTemplateProvider(Exception exception) : ITextExtractTemplateProvider
{
	private int _calls;

	/// <summary>Gets the number of calls so far.</summary>
	internal int Calls => Volatile.Read(ref _calls);

	/// <inheritdoc/>
	public LibraryLookup? Find(string platform, string command)
	{
		_ = Interlocked.Increment(ref _calls);
		throw exception;
	}

	/// <inheritdoc/>
	public TemplateParseResult GetTemplate(string name)
	{
		_ = Interlocked.Increment(ref _calls);
		throw exception;
	}
}
