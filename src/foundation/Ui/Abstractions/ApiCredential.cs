// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// A header that proves to a downstream API who is calling.
/// </summary>
/// <remarks>
/// <para>
/// The header is named instead of assumed to be <c>Authorization</c>, so that a host can also send the header its
/// forwarding endpoint asks for. The text form of this type leaves the value out, because the value is a secret.
/// </para>
/// </remarks>
public sealed record ApiCredential
{
	/// <summary>
	/// Describes a credential header.
	/// </summary>
	/// <param name="headerName">The header to set, such as <c>Authorization</c>.</param>
	/// <param name="headerValue">The full value of the header, including a scheme where the header has one.</param>
	/// <exception cref="ArgumentNullException"><paramref name="headerName"/> or <paramref name="headerValue"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="headerName"/> or <paramref name="headerValue"/> is empty or white space.</exception>
	public ApiCredential(string headerName, string headerValue)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(headerName);
		ArgumentException.ThrowIfNullOrWhiteSpace(headerValue);

		HeaderName = headerName;
		HeaderValue = headerValue;
	}

	/// <summary>
	/// Gets the name of the header.
	/// </summary>
	/// <value>A non-empty <see langword="string"/>.</value>
	public string HeaderName { get; }

	/// <summary>
	/// Gets the value of the header.
	/// </summary>
	/// <value>A non-empty <see langword="string"/> that must be treated as a secret.</value>
	public string HeaderValue { get; }

	/// <summary>
	/// Returns a description that is safe to log.
	/// </summary>
	/// <returns>The type and the header name, never the value.</returns>
	public override string ToString() => $"{nameof(ApiCredential)} {{ {nameof(HeaderName)} = {HeaderName} }}";
}
