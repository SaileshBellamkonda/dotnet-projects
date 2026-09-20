// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// The limits a transport contract scenario needs the transport to be opened with.
/// </summary>
public sealed record TransportContractOptions
{
	/// <summary>Gets the most characters the transport may hold for a reader that does not keep up.</summary>
	/// <value>A positive number of characters, or <see langword="null"/> for the default of the transport (<see cref="NetTillerOptions.MaxBufferedOutputLength"/> in the first-party transports).</value>
	public int? MaxBufferedChars { get; init; }
}
