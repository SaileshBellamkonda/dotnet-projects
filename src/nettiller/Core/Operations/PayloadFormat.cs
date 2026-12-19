// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Operations;

/// <summary>
/// The format of a payload, which decides how it is redacted. New values are added at the end.
/// </summary>
[Experimental("GBNP0003", Message = "Payload redaction is experimental: it has no protocol package yet and may change in a minor release.")]
public enum PayloadFormat
{
	/// <summary>Free text. Only the registered secret values are masked.</summary>
	Text = 0,

	/// <summary>One JSON value.</summary>
	Json = 1,

	/// <summary>One XML document with a single root element and no document type declaration.</summary>
	Xml = 2,
}
