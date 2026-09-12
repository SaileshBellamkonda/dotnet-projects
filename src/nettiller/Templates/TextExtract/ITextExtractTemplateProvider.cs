// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// Supplies the TextExtract templates that <see cref="TextExtractCliOutputParser"/> runs: it selects a template set for a platform and a command, and returns a template by name.
/// </summary>
/// <remarks>
/// <para>
/// Both members return engine types, so a consumer wraps its own <see cref="TemplateLibrary"/> (see <see cref="LibraryTemplateProvider"/>) rather than implementing the lookup
/// from scratch. The parser of the engine that <c>UseTextExtractTemplates</c> registers consults one provider; several sources (a directory, consumer providers, template packs) are combined
/// by <see cref="CompositeTemplateProvider"/>, which asks them in order.
/// </para>
/// <para>
/// An implementation must be safe for concurrent calls, because the provider is a singleton shared by every session. A source that is unusable (an unreadable file, a catalog with errors)
/// is reported by throwing an <see cref="IOException"/>, an <see cref="UnauthorizedAccessException"/> or an <see cref="InvalidOperationException"/>; the parser turns that into a failed
/// parse instead of letting it reach the session. Nothing else is caught.
/// </para>
/// </remarks>
public interface ITextExtractTemplateProvider
{
	/// <summary>Finds the template set for a platform and a command.</summary>
	/// <param name="platform">The template platform name, for example <c>cisco_ios</c>; the whole text must match the platform pattern of an entry.</param>
	/// <param name="command">The command, trimmed by the caller; its text must match the command pattern of an entry from the start.</param>
	/// <returns>
	/// <see langword="null"/> when the provider has no entry for the pair; otherwise the lookup of the engine, which can be a failed one (<see cref="LibraryLookup.Succeeded"/> is
	/// <see langword="false"/>) when a template of the entry is missing or has errors.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="platform"/> or <paramref name="command"/> is <see langword="null"/>.</exception>
	/// <exception cref="RegexMatchTimeoutException">Matching the entries exceeded the timeout of the catalog.</exception>
	LibraryLookup? Find(string platform, string command);

	/// <summary>Reads one template by name.</summary>
	/// <param name="name">The template name, as the catalog of the provider knows it, without an extension.</param>
	/// <returns>
	/// The parse result of the template. A name the provider does not know gives the failed result of <see cref="TemplateLibrary.GetTemplate"/>: no template and the single diagnostic
	/// <see cref="DiagnosticCodes.TX2014"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
	TemplateParseResult GetTemplate(string name);
}
