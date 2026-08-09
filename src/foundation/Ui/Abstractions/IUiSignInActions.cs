// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Starts signing the user in or out, in whatever way the host does it.
/// </summary>
/// <remarks>
/// <para>
/// Lets a component offer "sign in again" or "sign out" without knowing the host's endpoints. Both operations usually
/// leave the current page, so code does not rely on running after them.
/// </para>
/// </remarks>
public interface IUiSignInActions
{
	/// <summary>
	/// Starts a sign-in that returns the user to a page of this application.
	/// </summary>
	/// <param name="returnUrl">The local path to return to, as <see cref="LocalReturnUrl"/> accepts it, or <see langword="null"/> for the home page.</param>
	/// <param name="cancellationToken">A token to observe while the sign-in is started.</param>
	/// <returns>A task that completes once the sign-in has been started.</returns>
	/// <remarks>
	/// An implementation does not send the user anywhere outside the application: a path that is not local counts as
	/// <see langword="null"/>.
	/// </remarks>
	[SuppressMessage("Design", "CA1054:URI-like parameters should not be strings", Justification = "A local path that arrives as text and is checked by LocalReturnUrl; System.Uri adds no safety to it.")]
	Task SignInAsync(string? returnUrl, CancellationToken cancellationToken = default);

	/// <summary>
	/// Starts signing the current user out.
	/// </summary>
	/// <param name="cancellationToken">A token to observe while the sign-out is started.</param>
	/// <returns>A task that completes once the sign-out has been started.</returns>
	Task SignOutAsync(CancellationToken cancellationToken = default);
}
