// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Clients;

/// <summary>
/// The service key of the scoped <see cref="HttpClient"/> of one API.
/// </summary>
/// <param name="Name">The name of the API.</param>
/// <remarks>
/// A type of its own, so that the key cannot meet a host's keyed <see cref="HttpClient"/> that is keyed by the name.
/// </remarks>
internal sealed record UiApiClientKey(string Name);
