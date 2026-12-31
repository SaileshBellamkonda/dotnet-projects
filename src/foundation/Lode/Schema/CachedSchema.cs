// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Http.Headers;

namespace GoldBull.Lode.Schema;

/// <summary>
/// A response that is kept.
/// </summary>
/// <param name="Content">The bytes.</param>
/// <param name="ETag">What revalidates it, or <see langword="null"/>.</param>
/// <param name="FreshUntil">Until when it is used without asking.</param>
internal sealed record CachedSchema(byte[] Content, EntityTagHeaderValue? ETag, DateTimeOffset FreshUntil);
