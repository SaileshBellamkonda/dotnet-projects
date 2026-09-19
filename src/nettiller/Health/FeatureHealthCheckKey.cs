// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// The service key under which a feature health check is registered in the container.
/// </summary>
/// <remarks>
/// <para>
/// A type of its own rather than the bare name, so that a keyed health check that another library registers under the same text cannot be mistaken for one of these, and so that the name of a check is not a key in the
/// space of keyed services at large.
/// </para>
/// </remarks>
/// <param name="Name">The name the check was added under.</param>
internal readonly record struct FeatureHealthCheckKey(string Name);
