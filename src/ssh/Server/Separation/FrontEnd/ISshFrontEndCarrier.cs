// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Separation.FrontEnd;

/// <summary>A connection that a front end passed over the feed.</summary>
/// <remarks>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal interface ISshFrontEndCarrier : ISshCarrier
{
	/// <summary>Gets the account of the front end.</summary>
	/// <value>The user id on Linux, the security identifier on Windows.</value>
	string FrontEndUser { get; }
}
