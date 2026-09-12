// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract;

/// <summary>
/// The four operations of <see cref="ITemplatesBuilder"/>, as <see cref="TextExtractTemplateBuilder"/> records them.
/// </summary>
internal enum TemplateOperationKind
{
	/// <summary>A pack was added with <see cref="ITemplatesBuilder.AddPack"/>.</summary>
	AddPack = 0,

	/// <summary>A pack was removed with <see cref="ITemplatesBuilder.RemovePack"/>.</summary>
	RemovePack = 1,

	/// <summary>A single template was updated with <see cref="ITemplatesBuilder.UpdateTemplate"/>.</summary>
	UpdateTemplate = 2,

	/// <summary>A single template was removed with <see cref="ITemplatesBuilder.RemoveTemplate"/>.</summary>
	RemoveTemplate = 3,
}
