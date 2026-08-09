// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// Answers whether the current user holds a permission of one module, so that a user interface can leave out what the
/// user cannot use.
/// </summary>
/// <remarks>
/// <para>
/// A module registers its provider with a scoped lifetime, because the answer belongs to one user. A shell picks the
/// provider whose <see cref="ModuleId"/> matches the <see cref="UiModule.Id"/> of a navigation entry and hides the
/// entry when there is none.
/// </para>
/// <para>
/// A provider is not an authorization boundary: whatever it guards has to be checked again where the work is done.
/// </para>
/// </remarks>
public interface IUiPermissionProvider
{
	/// <summary>
	/// Raised when the answers may have changed, for example after another user signed in.
	/// </summary>
	/// <remarks>
	/// The event can be raised on any thread, so a component that reacts to it has to return to its renderer first.
	/// </remarks>
	event EventHandler? Changed;

	/// <summary>
	/// Gets the identifier of the module whose permissions this provider answers for.
	/// </summary>
	/// <value>The <see cref="UiModule.Id"/> of the module.</value>
	string ModuleId { get; }

	/// <summary>
	/// Determines whether the current user holds a permission.
	/// </summary>
	/// <param name="permission">The name of the permission, in the vocabulary of the module.</param>
	/// <param name="cancellationToken">A token to stop waiting for the answer.</param>
	/// <returns>A task completing with <see langword="true"/> when the user holds the permission.</returns>
	/// <remarks>
	/// A lookup that fails completes the task with its error instead of answering <see langword="false"/>, so that a
	/// caller can offer to try again. A caller that cannot do that treats an error as not granted.
	/// </remarks>
	ValueTask<bool> IsGrantedAsync(string permission, CancellationToken cancellationToken = default);
}
