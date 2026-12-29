// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <content>What only the layers that apply a change themselves read; the orchestration package does not compile this file.</content>
internal static partial class NetConfData
{
	/// <summary>Determines whether an element of the configuration carries <c>operation="create"</c>.</summary>
	/// <param name="elements">The top-level elements.</param>
	/// <returns><see langword="true"/> when one does.</returns>
	internal static bool Creates(IReadOnlyList<XElement> elements) => Operations(elements).Any(static value => value == "create");
}
