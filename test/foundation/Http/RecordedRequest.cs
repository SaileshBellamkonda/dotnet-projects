// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Http;

/// <summary>
/// One request as the primary handler saw it.
/// </summary>
/// <param name="Method">The HTTP method.</param>
/// <param name="Uri">The request URI.</param>
/// <param name="Authorization">The <c>Authorization</c> header as sent, or <see langword="null"/>.</param>
/// <param name="Body">The request body text, or <see langword="null"/> when there was none.</param>
/// <param name="ContentType">The <c>Content-Type</c> of the body as sent, or <see langword="null"/>.</param>
/// <param name="Accept">The <c>Accept</c> header as sent; empty when there was none.</param>
/// <param name="ContentLength">The <c>Content-Length</c> of the content, or <see langword="null"/> when there was no content or its length was not known.</param>
internal sealed record RecordedRequest(HttpMethod Method, Uri? Uri, string? Authorization, string? Body, string? ContentType, string Accept, long? ContentLength);
