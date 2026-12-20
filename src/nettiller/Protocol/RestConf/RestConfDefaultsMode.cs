// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.RestConf;

/// <summary>
/// How a read reports default values: the <c>with-defaults</c> query parameter.
/// </summary>
/// <remarks>
/// <para>Specification: RFC 8040 section 4.8.9.</para>
/// </remarks>
public enum RestConfDefaultsMode
{
	/// <summary>Every value: <c>report-all</c>.</summary>
	ReportAll = 0,

	/// <summary>Values that equal their default are left out: <c>trim</c>.</summary>
	Trim = 1,

	/// <summary>Values that were set: <c>explicit</c>.</summary>
	Explicit = 2,

	/// <summary>Every value, with the defaults marked: <c>report-all-tagged</c>.</summary>
	ReportAllTagged = 3,
}
