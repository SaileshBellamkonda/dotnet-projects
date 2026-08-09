// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// The addresses and header that the server half of a host and its browser half agree on.
/// </summary>
/// <remarks>
/// <para>
/// All paths are relative to the application base, so that a host behind a path base needs nothing of its own. A shell
/// that signs users out with a form of its own posts it to <see cref="SIGN_OUT_PATH"/> with an anti-forgery token.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Matches this repo's UPPER_SNAKE_CASE convention for const fields.")]
public static class UiHostEndpoints
{
	/// <summary>The path that starts a sign-in.</summary>
	public const string SIGN_IN_PATH = "authentication/login";

	/// <summary>The path of signing out: a GET asks the user to confirm, a POST with an anti-forgery token signs out.</summary>
	public const string SIGN_OUT_PATH = "authentication/logout";

	/// <summary>The query field that carries the local address to return to after signing in.</summary>
	public const string RETURN_URL_PARAMETER = "returnUrl";

	/// <summary>The path below which a host forwards a browser's calls to its registered APIs.</summary>
	public const string FORWARDER_PATH = "_api";

	/// <summary>The header that a call to the forwarder has to carry.</summary>
	public const string ANTI_FORGERY_HEADER_NAME = "X-UI-CSRF";

	/// <summary>
	/// The value of <see cref="ANTI_FORGERY_HEADER_NAME"/>. It is not a secret: a page of another site cannot add the header
	/// without the host agreeing to it through CORS.
	/// </summary>
	public const string ANTI_FORGERY_HEADER_VALUE = "1";

	/// <summary>
	/// Gets the address of the forwarder for one API.
	/// </summary>
	/// <param name="apiName">The name of the API, as <see cref="UiDownstreamApi.Name"/> holds it.</param>
	/// <returns>A path relative to the application base that ends with a slash.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="apiName"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="apiName"/> is empty or white space.</exception>
	public static string GetForwarderPath(string apiName)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(apiName);

		return $"{FORWARDER_PATH}/{apiName}/";
	}
}
