// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Parsing;

/// <summary>
/// A provider double that throws the exception a function creates, from both of its members.
/// </summary>
/// <param name="fault">Creates the exception to throw; it is called for every call of a member.</param>
internal sealed class FaultingTemplateProvider(Func<Exception> fault) : ITextExtractTemplateProvider
{
	/// <inheritdoc/>
	public LibraryLookup? Find(string platform, string command) => throw fault();

	/// <inheritdoc/>
	public TemplateParseResult GetTemplate(string name) => throw fault();
}
