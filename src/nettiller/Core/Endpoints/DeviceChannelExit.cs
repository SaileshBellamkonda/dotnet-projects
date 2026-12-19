// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>How a channel ended.</summary>
/// <param name="Status">The exit status of a command, or <see langword="null"/> when the channel reported none.</param>
/// <param name="Signal">The name of the signal that ended a command, or <see langword="null"/>.</param>
[Experimental("GBNP0005", Message = "The neutral channel contract is experimental: it has no consumer yet and may change in a minor release.")]
public readonly record struct DeviceChannelExit(int? Status, string? Signal);
