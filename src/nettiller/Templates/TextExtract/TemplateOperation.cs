// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// One call of an <see cref="ITemplatesBuilder"/> operation, as <see cref="TextExtractTemplateBuilder"/> records it: the arguments of the call and nothing that was derived from them.
/// </summary>
/// <param name="Kind">Which operation was called.</param>
/// <param name="Owner">The package that supplied the verb, as the call passed it.</param>
/// <param name="Pack">The pack of an <see cref="TemplateOperationKind.AddPack"/> call; <see langword="null"/> for every other kind.</param>
/// <param name="PackId">The id of the pack of a <see cref="TemplateOperationKind.RemovePack"/> call; <see langword="null"/> for every other kind.</param>
/// <param name="Platform">The platform of an <see cref="TemplateOperationKind.UpdateTemplate"/> or <see cref="TemplateOperationKind.RemoveTemplate"/> call; <see langword="null"/> for every other kind.</param>
/// <param name="TemplateName">The template name of an <see cref="TemplateOperationKind.UpdateTemplate"/> or <see cref="TemplateOperationKind.RemoveTemplate"/> call; <see langword="null"/> for every other kind.</param>
/// <param name="Content">The content of an <see cref="TemplateOperationKind.UpdateTemplate"/> call; <see langword="null"/> for every other kind. It is kept for the record only and is never written to a finding or printed by <see cref="object.ToString"/>.</param>
internal sealed record TemplateOperation(TemplateOperationKind Kind, string Owner, TemplatePack? Pack, string? PackId, string? Platform, string? TemplateName, string? Content)
{
	/// <summary>Prints the members that are safe to print: never the content of an update, which is opaque and can carry anything.</summary>
	/// <param name="builder">The builder the members are appended to.</param>
	/// <returns><see langword="true"/> when a member was printed.</returns>
	private bool PrintMembers(StringBuilder builder)
	{
		_ = builder.Append(CultureInfo.InvariantCulture, $"{nameof(Kind)} = {Kind}, {nameof(Owner)} = {Owner}, {nameof(Pack)} = {Pack}, {nameof(PackId)} = {PackId}, {nameof(Platform)} = {Platform}, {nameof(TemplateName)} = {TemplateName}, {nameof(Content)} = {(Content is null ? "null" : "<not printed>")}");
		return true;
	}
}
