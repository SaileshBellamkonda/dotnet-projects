// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Api.Client.TestFixtures;

/// <summary>
/// A request as seen by <see cref="ScriptedHttpMessageHandler"/>.
/// </summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Uri">The absolute request URI.</param>
/// <param name="Body">The request body read as text, or <see langword="null"/> when the request had no content.</param>
internal sealed record RecordedRequest(HttpMethod Method, Uri? Uri, string? Body);
