// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Gives the nonce of the current request to the document of a shell, so that the inline scripts it runs are allowed by a
/// content security policy that otherwise permits no inline script.
/// </summary>
/// <remarks>
/// <para>
/// The host that sends the policy implements this, so that a shell needs no access to the response. The nonce is new for
/// every request and is meant for the page of that request only; it is never stored or reused.
/// </para>
/// </remarks>
public interface IUiRequestNonce
{
	/// <summary>
	/// Gets the nonce of the current request.
	/// </summary>
	/// <value>The nonce, or <see langword="null"/> when the host sends no policy or there is no request.</value>
	string? Nonce { get; }
}
