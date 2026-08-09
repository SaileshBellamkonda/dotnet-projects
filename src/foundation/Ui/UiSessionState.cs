// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Whether the current user has to sign in again before the APIs accept calls, as the API clients of the scope learned it.
/// </summary>
/// <remarks>
/// <para>
/// Registered with a scoped lifetime, so one per circuit or browser tab. The clients added with <c>AddUiApiClient</c> report
/// to it when a call is answered <c>401 Unauthorized</c> or cannot be sent for want of a sign-in, and a layout shows it with
/// <c>UiSignInRequiredNotice</c>. It stays set: signing in again loads the application anew.
/// </para>
/// </remarks>
public sealed class UiSessionState
{
	private int _signInRequired;

	/// <summary>
	/// Raised once, when <see cref="SignInRequired"/> turns <see langword="true"/>. It can be raised on any thread.
	/// </summary>
	public event EventHandler? Changed;

	/// <summary>Gets whether a call was refused for want of a sign-in.</summary>
	/// <value><see langword="true"/> once <see cref="ReportSignInRequired"/> was called.</value>
	public bool SignInRequired => Volatile.Read(ref _signInRequired) != 0;

	/// <summary>Records that a call was refused for want of a sign-in.</summary>
	public void ReportSignInRequired()
	{
		if (Interlocked.Exchange(ref _signInRequired, 1) == 0)
		{
			Changed?.Invoke(this, EventArgs.Empty);
		}
	}
}
