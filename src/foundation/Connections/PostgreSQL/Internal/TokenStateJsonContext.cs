// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Serialization;

using GoldBull.Http;

namespace GoldBull.Connections.PostgreSQL.Internal;

/// <summary>The serialized form of a token state, before encryption.</summary>
[JsonSerializable(typeof(OAuth2TokenState))]
internal sealed partial class TokenStateJsonContext : JsonSerializerContext;
