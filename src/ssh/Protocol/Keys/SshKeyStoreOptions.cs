// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>
/// What a key store file is read with.
/// </summary>
/// <remarks>
/// <para>
/// A store reads the options when it is made, so a later change does not reach it.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshKeyStoreOptions
{
	/// <summary>Gets or sets the largest file that is read or written.</summary>
	/// <value>In bytes; 16 MiB by default.</value>
	public int MaximumFileSize { get; set; } = 16 * 1024 * 1024;

	/// <summary>Gets or sets a value indicating whether a file that others can write is refused.</summary>
	/// <value>
	/// <see langword="true"/> by default. Set it to <see langword="false"/> for a mounted file system that cannot
	/// express the modes. It has no effect on Windows, where no access list is checked.
	/// </value>
	public bool CheckPermissions { get; set; } = true;

	/// <summary>Gets or sets the key types whose keys are checked.</summary>
	/// <value>
	/// The RSA and ECDSA key types by default; the <c>KeyTypes</c> list of a registry can be given. A key of a type that
	/// is in the list must be a valid key of it. A key of any other type is kept and returned as it is.
	/// </value>
	public IReadOnlyList<ISshKeyType> KeyTypes { get; set; } =
		[new SshRsaKeyType(), SshEcdsaKeyType.NistP256, SshEcdsaKeyType.NistP384, SshEcdsaKeyType.NistP521];

	/// <summary>Gets or sets the clock that decides whether a key has expired.</summary>
	/// <value><see cref="TimeProvider.System"/> by default.</value>
	public TimeProvider TimeProvider { get; set; } = TimeProvider.System;
}
