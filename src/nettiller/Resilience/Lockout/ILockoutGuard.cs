// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience.Lockout;

/// <summary>
/// The control surface of the lockout guard: how a host makes the guard forget a device, for example after the password of the device was rotated.
/// </summary>
/// <remarks>
/// <para>
/// The container serves it as a singleton once <see cref="LockoutGuardBuilderExtensions.AddLockoutGuard"/> has run, and it is the same object as the guard that the client asks before every connect, so a reset takes effect for the next attempt.
/// A host resolves it with <c>provider.GetRequiredService&lt;ILockoutGuard&gt;()</c>.
/// </para>
/// <para>
/// The guard counts the refusals of one device for one set of credentials (see <see cref="LockoutGuardOptions"/>). A changed credential starts a new count: a set of credentials with another hash is another pair, which starts at zero by itself, and
/// the pair of the old credentials keeps its own count and cooldown (it is not reset). So the new password of a rotation needs no reset on the device it was set on. A reset is for the cases in which the hash is unchanged but the device now accepts
/// the credentials: after the password of the account was set on the device to the value the application already holds, after a key was replaced in place under the same path, and after the password of a jump host (bastion) was rotated. The credentials of a
/// jump host come from the SSH options and are not part of the fingerprint, and a refusal by the jump host counts against the pair of the target, so after such a rotation each target needs a reset.
/// </para>
/// </remarks>
public interface ILockoutGuard
{
	/// <summary>Makes the guard forget every count and every cooldown it holds for a device, in every credential domain and for every set of credentials.</summary>
	/// <param name="device">The identity of the device as the guard sees it: the device key of the target when it has one, otherwise <c>host:port</c> (<see cref="PolicyContext.Identity"/>). The comparison ignores case and the white space around the value, because the identity is built trimmed.</param>
	/// <returns><see langword="true"/> when the guard held a count or a cooldown for the device; <see langword="false"/> when it held nothing for it.</returns>
	/// <remarks>
	/// <para>
	/// The next attempt for the device is allowed. The guard keeps its state in memory and only for this process, so a reset on one instance of an application does not reach the guard of another instance.
	/// </para>
	/// </remarks>
	bool Reset(string device);
}
