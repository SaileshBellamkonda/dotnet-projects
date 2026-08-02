// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Http.Models;

namespace GoldBull.Http;

/// <summary>
/// Provides JSON serialization context for HTTP models using System.Text.Json source generation.
/// </summary>
/// <remarks>
/// Uses source-generated serialization for improved performance and reduced reflection overhead.
/// </remarks>
/// <seealso href="https://learn.microsoft.com/en-us/dotnet/standard/serialization/system-text-json/source-generation">System.Text.Json source generation</seealso>
[JsonSourceGenerationOptions(WriteIndented = false)]
[JsonSerializable(typeof(OAuth2TokenResponse))]
internal sealed partial class HttpJsonGenerationContext : JsonSerializerContext
{
	/// <summary>Gets the singleton instance of the HTTP JSON generation context.</summary>
	public static readonly HttpJsonGenerationContext Instance = new();
}
