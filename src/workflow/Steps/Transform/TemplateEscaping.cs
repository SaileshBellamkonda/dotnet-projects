// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Transform;

/// <summary>How <c>Transform/Template</c> escapes the values it puts into a template.</summary>
/// <remarks>Only the values are escaped; the text of the template is kept as written.</remarks>
public enum TemplateEscaping
{
	/// <summary>Values are inserted as they are.</summary>
	None = 0,

	/// <summary>Values are encoded for HTML text and quoted attribute values.</summary>
	Html = 1,

	/// <summary>Values are escaped for the inside of a JSON string; the template supplies the quotes.</summary>
	Json = 2,

	/// <summary>Values are percent encoded as one component of a URL.</summary>
	Url = 3,
}
