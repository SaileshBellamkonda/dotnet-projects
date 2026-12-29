// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Transform;

/// <summary>The text formats the Transform steps read and write.</summary>
public enum TransformFormat
{
	/// <summary>Comma separated values as RFC 4180 describes them, with a configurable delimiter.</summary>
	Csv = 0,

	/// <summary>XML without a document type definition.</summary>
	Xml = 1,

	/// <summary>JSON.</summary>
	Json = 2,
}
